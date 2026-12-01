// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using LocalNotion.Core;
using Notion.Client;

namespace LocalNotion.Core.Tests;

/// <summary>Counts how often the objects and the graphs of a repository are read through it.</summary>
internal sealed class ProjectionReadCountingRepository : LocalNotionRepositoryDecorator {

	private readonly CountingObjectRepository _objects;

	private readonly CountingGraphRepository _graphs;

	/// <summary>Wraps the repository whose reads are counted.</summary>
	public ProjectionReadCountingRepository(ILocalNotionRepository repository)
		: base(repository) {
		_objects = new CountingObjectRepository(this, repository.Objects);
		_graphs = new CountingGraphRepository(this, repository.Graphs);
	}

	/// <summary>How often an object was read.</summary>
	public int ObjectReads { get; private set; }

	/// <summary>How often a graph was read.</summary>
	public int GraphReads { get; private set; }

	/// <summary>The objects of the repository, with every read counted.</summary>
	public override IObjectRepository Objects => _objects;

	/// <summary>The graphs of the repository, with every read counted.</summary>
	public override IGraphRepository Graphs => _graphs;

	#region Inner Types

	/// <summary>Counts a read and forwards it.</summary>
	private sealed class CountingObjectRepository(ProjectionReadCountingRepository owner, IObjectRepository objects) : ObjectRepositoryDecorator(objects) {

		/// <inheritdoc />
		public override bool TryGet(string identity, out IObject entity) {
			// Count, then forward.
			owner.ObjectReads++;
			return base.TryGet(identity, out entity);
		}
	}

	/// <summary>Counts a read and forwards it.</summary>
	private sealed class CountingGraphRepository(ProjectionReadCountingRepository owner, IGraphRepository graphs) : GraphRepositoryDecorator(graphs) {

		/// <inheritdoc />
		public override bool TryGet(string identity, out NotionObjectGraph entity) {
			// Count, then forward.
			owner.GraphReads++;
			return base.TryGet(identity, out entity);
		}
	}

	#endregion
}
