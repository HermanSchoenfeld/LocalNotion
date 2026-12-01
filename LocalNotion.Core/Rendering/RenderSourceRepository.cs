// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using Notion.Client;

namespace LocalNotion.Core;

/// <summary>Caches raw source reads for one render batch while destination metadata remains live.</summary>
internal sealed class RenderSourceRepository : LocalNotionRepositoryDecorator {

	private SourceObjectRepository _objects;

	private SourceGraphRepository _graphs;

	private SourceResourceRepository _resources;

	/// <summary>Wraps the repository whose sources one render batch reads.</summary>
	public RenderSourceRepository(ILocalNotionRepository repository)
		: base(repository) {
	}

	/// <summary>The Notion objects, each read from the repository once.</summary>
	public override IObjectRepository Objects => _objects ??= new SourceObjectRepository(InternalRepository.Objects);

	/// <summary>The object graphs, each read from the repository once.</summary>
	public override IGraphRepository Graphs => _graphs ??= new SourceGraphRepository(InternalRepository.Graphs);

	/// <summary>The live resources, which find the parent of an object through the cached objects.</summary>
	public override IResourceRepository Resources => _resources ??= new SourceResourceRepository(InternalRepository.Resources, Objects);

	#region Inner Types

	/// <summary>Remembers every object that it read, and that an object was not there.</summary>
	private sealed class SourceObjectRepository(IObjectRepository objects) : ObjectRepositoryDecorator(objects) {

		private readonly Dictionary<string, IObject> _objects = new(StringComparer.Ordinal);

		/// <inheritdoc />
		public override bool Contains(string identity) => TryGet(identity, out _);

		/// <inheritdoc />
		public override bool TryGet(string identity, out IObject entity) {
			// A miss is remembered as well, so the repository is asked once for each identifier.
			if (!_objects.TryGetValue(identity, out entity)) {
				InternalCollection.TryGet(identity, out entity);
				_objects.Add(identity, entity);
			}
			return entity is not null;
		}
	}

	/// <summary>Remembers every graph that it read, and that a graph was not there.</summary>
	private sealed class SourceGraphRepository(IGraphRepository graphs) : GraphRepositoryDecorator(graphs) {

		private readonly Dictionary<string, NotionObjectGraph> _graphs = new(StringComparer.Ordinal);

		/// <inheritdoc />
		public override bool TryGet(string identity, out NotionObjectGraph entity) {
			// A miss is remembered as well, so the repository is asked once for each identifier.
			if (!_graphs.TryGetValue(identity, out entity)) {
				InternalCollection.TryGet(identity, out entity);
				_graphs.Add(identity, entity);
			}
			return entity is not null;
		}
	}

	/// <summary>Finds the parent of an object by following the cached objects.</summary>
	private sealed class SourceResourceRepository(IResourceRepository resources, IObjectRepository objects) : ResourceRepositoryDecorator(resources) {

		/// <inheritdoc />
		public override bool TryGetParent(string objectID, out LocalNotionResource parent) {
			// Follow the parents of the cached objects until one is a resource. An object that was seen before ends the walk.
			parent = null;
			var visited = new HashSet<string>(StringComparer.Ordinal);
			while (!string.IsNullOrWhiteSpace(objectID) && visited.Add(objectID) && objects.TryGet(objectID, out var source)) {
				objectID = source.GetParent()?.Id;
				if (!string.IsNullOrWhiteSpace(objectID) && TryGet(objectID, out parent))
					return true;
			}
			return false;
		}
	}

	#endregion
}
