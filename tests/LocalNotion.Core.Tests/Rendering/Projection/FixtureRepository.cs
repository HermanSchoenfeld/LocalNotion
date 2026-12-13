// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections;
using System.Collections.Generic;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using LocalNotion.Core;

namespace LocalNotion.Core.Tests;

/// <summary>
/// A repository held in memory for the projection tests. A test fills the maps, and the three parts of the repository answer from them. What a test does
/// not need is not supported.
/// </summary>
internal sealed class FixtureRepository(IPathResolver pathResolver) : LocalNotionRepositoryDecorator(null), ILocalNotionRepository {

	private FixtureObjectRepository _objects;

	private FixtureGraphRepository _graphs;

	private FixtureResourceRepository _resources;

	/// <summary>The Notion objects, by identifier.</summary>
	public Dictionary<string, IObject> ObjectMap { get; } = new();

	/// <summary>The object graphs, by the identifier of their page or database.</summary>
	public Dictionary<string, NotionObjectGraph> GraphMap { get; } = new();

	/// <summary>The resources, by identifier.</summary>
	public Dictionary<string, LocalNotionResource> ResourceMap { get; } = new();

	/// <summary>The resource that holds each object, by the identifier of the object.</summary>
	public Dictionary<string, LocalNotionResource> Parents { get; } = new();

	/// <summary>The paths that the test supplies.</summary>
	public override IPathResolver Paths => pathResolver;

	/// <summary>The default theme alone.</summary>
	public override string[] DefaultThemes => ["default"];

	/// <summary>The CMS database, which the test sets through <see cref="CMSDatabaseIdentifier"/>.</summary>
	string ILocalNotionRepository.CMSDatabaseID => CMSDatabaseIdentifier;

	/// <summary>The CMS database that the repository publishes, or null.</summary>
	public string CMSDatabaseIdentifier { get; set; }

	/// <inheritdoc />
	public override UnregisteredCMS UnregisteredCMS => UnregisteredCMSDatabase;

	/// <summary>The CMS that the repository no longer publishes.</summary>
	public UnregisteredCMS UnregisteredCMSDatabase { get; set; }

	/// <summary>How often an object was read.</summary>
	public int ObjectReads { get; private set; }

	/// <summary>The objects of <see cref="ObjectMap"/>. Every read of one is counted in <see cref="ObjectReads"/>.</summary>
	public override IObjectRepository Objects => _objects ??= new FixtureObjectRepository(this);

	/// <summary>The graphs of <see cref="GraphMap"/>.</summary>
	public override IGraphRepository Graphs => _graphs ??= new FixtureGraphRepository(this);

	/// <summary>The resources of <see cref="ResourceMap"/>, with the parents of <see cref="Parents"/>.</summary>
	public override IResourceRepository Resources => _resources ??= new FixtureResourceRepository(this);

	#region Inner Types

	/// <summary>Answers from the object map and counts the reads.</summary>
	private sealed class FixtureObjectRepository(FixtureRepository fixture)
		: DictionaryRepositoryAdapter<IObject, string>(fixture.ObjectMap, source => source.Id), IObjectRepository {

		/// <inheritdoc />
		public IEnumerable<string> IDs => fixture.ObjectMap.Keys;

		/// <inheritdoc />
		public override bool TryGet(string identity, out IObject entity) {
			// Count the read, then answer from the map.
			fixture.ObjectReads++;
			return base.TryGet(identity, out entity);
		}
	}

	/// <summary>Answers from the graph map.</summary>
	private sealed class FixtureGraphRepository(FixtureRepository fixture)
		: DictionaryRepositoryAdapter<NotionObjectGraph, string>(fixture.GraphMap, graph => graph.ObjectID), IGraphRepository {

		/// <inheritdoc />
		public IEnumerable<string> IDs => fixture.GraphMap.Keys;
	}

	/// <summary>Answers from the resource map and the parents map. It finds renders by address and supports no files, renders or scopes.</summary>
	private sealed class FixtureResourceRepository(FixtureRepository fixture)
		: DictionaryRepositoryAdapter<LocalNotionResource, string>(fixture.ResourceMap, resource => resource.ID), IResourceRepository {

		/// <inheritdoc />
		public override bool TryGet(string identity, out LocalNotionResource entity) {
			// A resource without a parent names none, as in the repository proper.
			entity = null;
			return identity != null && base.TryGet(identity, out entity);
		}

		/// <inheritdoc />
		public bool ContainsName(string name) => throw new NotSupportedException();

		/// <inheritdoc />
		public bool TryGetByName(string name, out LocalNotionEditableResource resource) => throw new NotSupportedException();

		/// <inheritdoc />
		public void Delete(string resourceID, bool removeChildren) => throw new NotSupportedException();

		/// <inheritdoc />
		public bool TryGetParent(string objectID, out LocalNotionResource parent) => fixture.Parents.TryGetValue(objectID, out parent);

		/// <inheritdoc />
		public IEnumerable<LocalNotionResource> GetChildren(string resourceID) => throw new NotSupportedException();

		/// <inheritdoc />
		public LocalNotionFile[] GetLinkedFiles(string resourceID) => throw new NotSupportedException();

		/// <inheritdoc />
		public bool TryGetFileBySource(string sourceID, out LocalNotionFile file) => throw new NotSupportedException();

		/// <inheritdoc />
		public LocalNotionFile ImportFile(string sourceID, string filename, string mimeType, string contentFile, string referrerID)
			=> throw new NotSupportedException();

		/// <inheritdoc />
		public void AddFileReference(string fileID, string referrerID) => throw new NotSupportedException();

		/// <inheritdoc />
		public void RemoveFileReference(string fileID, string referrerID) => throw new NotSupportedException();

		/// <inheritdoc />
		public bool ContainsRender(string resourceID, RenderType renderType) => throw new NotSupportedException();

		/// <inheritdoc />
		public bool TryFindRenderBySlug(string slugValue, out CachedSlug valueValue) {
			// Every render of every resource is compared.
			foreach (var resourceValue in fixture.ResourceMap.Values)
				foreach (var renderValue in resourceValue.Renders)
					if (renderValue.Value.Slug == slugValue) {
						valueValue = new(resourceValue.ID, renderValue.Key, renderValue.Value.Slug);
						return true;
					}
			valueValue = null;
			return false;
		}

		/// <inheritdoc />
		public string ImportRender(string resourceID, RenderType renderType, string renderedFile) => throw new NotSupportedException();

		/// <inheritdoc />
		public void RemoveRender(string resourceID, RenderType renderType) => throw new NotSupportedException();

		/// <inheritdoc />
		public string CalculateRenderSlug(LocalNotionResource resource, RenderType render, string renderedFilename) => throw new NotSupportedException();

		/// <inheritdoc />
		public TaskContextScope EnterUpdateScope() => throw new NotSupportedException();

		/// <inheritdoc />
		public IEnumerator<LocalNotionResource> GetEnumerator() => fixture.ResourceMap.Values.GetEnumerator();

		/// <inheritdoc />
		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	#endregion
}
