// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core;

public class SynchronizedLocalNotionRepository : LocalNotionRepositoryDecorator, ISynchronizedObject {
	private readonly SynchronizedObject _syncObj;
	// The guarded parts, each kept for as long as the repository hands out the same part.
	private SynchronizedObjectRepository _objects;
	private SynchronizedGraphRepository _graphs;
	private SynchronizedResourceRepository _resources;
	private IObjectRepository _guardedObjects;
	private IGraphRepository _guardedGraphs;
	private IResourceRepository _guardedResources;

	public SynchronizedLocalNotionRepository(ILocalNotionRepository internalRepository)
		: base(internalRepository) {
		_syncObj = new SynchronizedObject();
	}

	public ISynchronizedObject ParentSyncObject {
		get => _syncObj.ParentSyncObject;
		set => _syncObj.ParentSyncObject = value;
	}

	public ReaderWriterLockSlim ThreadLock => _syncObj.ThreadLock;

	public override int Version {
		get {
			using (EnterReadScope())
				return InternalRepository.Version;
		}
	}

	public override ILogger Logger {
		get {
			using (EnterReadScope())
				return InternalRepository.Logger;
		}
	}

	public override string[] DefaultThemes {
		get {
			using (EnterReadScope())
				return InternalRepository.DefaultThemes;
		}
	}

	/// <inheritdoc />
	public override UnregisteredCMS UnregisteredCMS {
		get {
			using (EnterReadScope())
				return InternalRepository.UnregisteredCMS;
		}
	}

	/// <inheritdoc />
	public override ThemeHosting ThemeHosting {
		get {
			using (EnterReadScope())
				return InternalRepository.ThemeHosting;
		}
	}

	public override IPathResolver Paths {
		get {
			using (EnterReadScope())
				return InternalRepository.Paths;
		}
	}

	public override string DefaultNotionApiKey {
		get {
			using (EnterReadScope())
				return InternalRepository.DefaultNotionApiKey;
		}
	}

	public override string DefaultNotionTokenV2 {
		get {
			using (EnterReadScope())
				return InternalRepository.DefaultNotionTokenV2;
		}
	}

	/// <summary>The Notion objects, with every read and write under the lock of this repository.</summary>
	public override IObjectRepository Objects {
		get {
			using (EnterReadScope()) {
				// Guard the part that the repository hands out now.
				var objects = InternalRepository.Objects;
				if (!ReferenceEquals(objects, _guardedObjects))
					(_guardedObjects, _objects) = (objects, new SynchronizedObjectRepository(objects, _syncObj));
				return _objects;
			}
		}
	}

	/// <summary>The object graphs, with every read and write under the lock of this repository.</summary>
	public override IGraphRepository Graphs {
		get {
			using (EnterReadScope()) {
				// Guard the part that the repository hands out now.
				var graphs = InternalRepository.Graphs;
				if (!ReferenceEquals(graphs, _guardedGraphs))
					(_guardedGraphs, _graphs) = (graphs, new SynchronizedGraphRepository(graphs, _syncObj));
				return _graphs;
			}
		}
	}

	/// <summary>The resources, with their reads and writes under the lock of this repository.</summary>
	public override IResourceRepository Resources {
		get {
			using (EnterReadScope()) {
				// Guard the part that the repository hands out now.
				var resources = InternalRepository.Resources;
				if (!ReferenceEquals(resources, _guardedResources))
					(_guardedResources, _resources) = (resources, new SynchronizedResourceRepository(resources, this));
				return _resources;
			}
		}
	}

	public override IEnumerable<LocalNotionRedirect> Redirects {
		get {
			using (EnterReadScope())
				return InternalRepository.Redirects;
		}
	}

	public override GitSettings GitSettings {
		get {
			using (EnterReadScope())
				return InternalRepository.GitSettings;
		}
	}

	public override bool RequiresLoad {
		get {
			using (EnterReadScope())
				return InternalRepository.RequiresLoad;
		}
	}

	public override bool RequiresSave {
		get {
			using (EnterReadScope())
				return InternalRepository.RequiresSave;
		}
	}

	public override async Task LoadAsync() {
		using (EnterWriteScope())
			await InternalRepository.LoadAsync();
	}

	public override async Task SaveAsync() {
		using (EnterWriteScope())
			await InternalRepository.SaveAsync();
	}

	public override void UpdateGitSettings(bool? enabled = null, bool? push = null) {
		using (EnterWriteScope())
			InternalRepository.UpdateGitSettings(enabled, push);
	}

	/// <inheritdoc />
	public override void UpdateNotionApiKey(string apiKey) {
		using (EnterWriteScope())
			InternalRepository.UpdateNotionApiKey(apiKey);
	}

	/// <inheritdoc />
	public override void UpdateNotionTokenV2(string tokenV2) {
		using (EnterWriteScope())
			InternalRepository.UpdateNotionTokenV2(tokenV2);
	}

	/// <inheritdoc />
	public override void UpdateCMSDatabase(string databaseID) {
		using (EnterWriteScope())
			InternalRepository.UpdateCMSDatabase(databaseID);
	}

	/// <inheritdoc />
	public override CMSDatabaseRemoval RemoveCMSDatabase(string databaseID) {
		using (EnterWriteScope())
			return InternalRepository.RemoveCMSDatabase(databaseID);
	}

	/// <inheritdoc />
	public override void UpdateThemeHosting(ThemeHosting hosting) {
		using (EnterWriteScope())
			InternalRepository.UpdateThemeHosting(hosting);
	}

	public override async Task ClearAsync() {
		using (EnterWriteScope())
			await InternalRepository.ClearAsync();
	}

	public override async Task CleanAsync() {
		using (EnterWriteScope())
			await InternalRepository.CleanAsync();
	}

	public override bool AddRedirect(string from, string to, RedirectType type = RedirectType.Hard, string resourceID = null) {
		using (EnterWriteScope())
			return base.AddRedirect(from, to, type, resourceID);
	}

	public override bool RemoveRedirect(string from) {
		using (EnterWriteScope())
			return base.RemoveRedirect(from);
	}

	public override DateTime? GetDatabaseSyncTime(string databaseID) {
		using (EnterReadScope())
			return base.GetDatabaseSyncTime(databaseID);
	}

	public override void RecordDatabaseSync(string databaseID, DateTime startedOn) {
		using (EnterWriteScope())
			base.RecordDatabaseSync(databaseID, startedOn);
	}

	public override long? GetObjectVersion(string objectID) {
		using (EnterReadScope())
			return base.GetObjectVersion(objectID);
	}

	public override void RecordObjectVersions(IEnumerable<KeyValuePair<string, long>> versions) {
		using (EnterWriteScope())
			base.RecordObjectVersions(versions);
	}

	public ReadScope EnterReadScope() => _syncObj.EnterReadScope();

	public WriteScope EnterWriteScope() => _syncObj.EnterWriteScope();

}
