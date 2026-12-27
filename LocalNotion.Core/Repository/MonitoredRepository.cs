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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using LocalNotion.Core;

namespace LocalNotion.Core;

/// <summary>
/// A readonly <see cref="ILocalNotionRepository"/> implementation that monitors an external Local Notion repository via <see cref="FileSystemWatcher"/>. When
/// a change is detected on the registry file, this proxy repository reloads itself. A <see cref="MonitoredRepository"/> is useful for scenarios where the
/// application relies on a repository but does not update it. Thus it only wants read-only access to it. A ASP.NET Core web-application using Local Notion as
/// a View store is a perfect example.
/// </summary>
public class MonitoredRepository : DisposableResource,  ICmsLocalNotionRepository {
	public event EventHandlerEx<object> Loading { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
	public event EventHandlerEx<object> Loaded { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
	public event EventHandlerEx<object>? Changing { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
	public event EventHandlerEx<object>? Changed; // the only event implemented
	public event EventHandlerEx<object> Saving { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
	public event EventHandlerEx<object> Saved { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
	public event EventHandlerEx<object> Clearing { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
	public event EventHandlerEx<object> Cleared { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }

	private readonly MonitoredObjectRepository _objects;
	private readonly MonitoredGraphRepository _graphs;
	private readonly MonitoredResourceRepository _resources;

	public MonitoredRepository(string repositoryFolder) {
		Guard.ArgumentNotNullOrEmpty(repositoryFolder, nameof(repositoryFolder));
		Guard.DirectoryExists(repositoryFolder);
		var registryFile = PathResolver.ResolveDefaultRegistryFilePath(repositoryFolder);
		Guard.FileExists(registryFile);
		_objects = new MonitoredObjectRepository(this);
		_graphs = new MonitoredGraphRepository(this);
		_resources = new MonitoredResourceRepository(this);
		InternalRepository = Tools.Values.Future.Reloadable(() =>  (ICmsLocalNotionRepository) LocalNotionRepository.OpenRegistry(registryFile).ResultSafe());
		var fileMonitor = Tools.FileSystem.MonitorFile(
			registryFile, 
			(WatcherChangeTypes changeType, string file) => {
				if (changeType.HasFlag(WatcherChangeTypes.Changed)) {
					InternalRepository.Invalidate();
					Changed?.Invoke(this);
				}
			}
		);

		Disposables.Add(fileMonitor);
	}

	private Reloadable<ICmsLocalNotionRepository> InternalRepository { get; }
	
	public virtual int Version => InternalRepository.Value.Version;
	
	public virtual ILogger Logger => InternalRepository.Value.Logger;

	public virtual string[] DefaultThemes => InternalRepository.Value.DefaultThemes;

	/// <inheritdoc />
	public virtual ThemeHosting ThemeHosting => InternalRepository.Value.ThemeHosting;

	public virtual IPathResolver Paths => InternalRepository.Value.Paths;

	public virtual string DefaultNotionApiKey => InternalRepository.Value.DefaultNotionApiKey;

	public virtual string DefaultNotionTokenV2 => InternalRepository.Value.DefaultNotionTokenV2;

	public string CMSDatabaseID => InternalRepository.Value.CMSDatabaseID;

	/// <inheritdoc />
	public UnregisteredCMS UnregisteredCMS => InternalRepository.Value.UnregisteredCMS;

	//public string CMSDataSourceID => InternalRepository.Value.CMSDataSourceID;

	public CMSDatabase CMSDatabase => InternalRepository.Value.CMSDatabase;

	/// <summary>The Notion objects of the repository that is loaded now. They can be read and not changed.</summary>
	public virtual IObjectRepository Objects => _objects;

	/// <summary>The object graphs of the repository that is loaded now. A graph can be read and added, and not replaced or removed.</summary>
	public virtual IGraphRepository Graphs => _graphs;

	/// <summary>The resources of the repository that is loaded now. Its renders cannot be changed and no resource can be removed.</summary>
	public virtual IResourceRepository Resources => _resources;

	public IEnumerable<CMSItem> CMSItems => InternalRepository.Value.CMSItems;

	public IEnumerable<LocalNotionRedirect> Redirects => InternalRepository.Value.Redirects;

	public virtual GitSettings GitSettings => InternalRepository.Value.GitSettings;

	public virtual NGinxSettings NGinxSettings => InternalRepository.Value.NGinxSettings;

	public virtual ApacheSettings ApacheSettings => InternalRepository.Value.ApacheSettings;

	public virtual bool RequiresLoad => InternalRepository.Value.RequiresLoad;

	public virtual bool RequiresSave => InternalRepository.Value.RequiresSave;

	//public virtual void IdentifyPrimaryDataSourceID(string dataSourceID) => InternalRepository.Value.IdentifyPrimaryDataSourceID(dataSourceID);

	public virtual Task LoadAsync() => InternalRepository.Value.LoadAsync();

	public virtual Task SaveAsync() => throw new NotSupportedException();

	public virtual void UpdateGitSettings(bool? enabled = null, bool? push = null) => throw new NotSupportedException();

	/// <inheritdoc />
	public virtual void UpdateNotionApiKey(string apiKey) => throw new NotSupportedException();

	/// <inheritdoc />
	public virtual void UpdateNotionTokenV2(string tokenV2) => throw new NotSupportedException();

	/// <inheritdoc />
	public virtual void UpdateCMSDatabase(string databaseID) => throw new NotSupportedException();

	/// <inheritdoc />
	public virtual CMSDatabaseRemoval RemoveCMSDatabase(string databaseID) => throw new NotSupportedException();

	/// <inheritdoc />
	public virtual void UpdateThemeHosting(ThemeHosting hosting) => throw new NotSupportedException();

	public virtual Task ClearAsync() => throw new NotSupportedException();

	public virtual Task CleanAsync() => throw new NotSupportedException();

	public virtual bool AddRedirect(string from, string to, RedirectType type = RedirectType.Hard, string resourceID = null) => throw new NotSupportedException();

	public virtual bool RemoveRedirect(string from) => throw new NotSupportedException();

	public virtual DateTime? GetDatabaseSyncTime(string databaseID) => InternalRepository.Value.GetDatabaseSyncTime(databaseID);

	public virtual void RecordDatabaseSync(string databaseID, DateTime startedOn) => throw new NotSupportedException();

	public virtual long? GetObjectVersion(string objectID) => InternalRepository.Value.GetObjectVersion(objectID);

	public virtual void RecordObjectVersions(IEnumerable<KeyValuePair<string, long>> versions) => throw new NotSupportedException();

	public virtual bool ContainsCmsItem(string slug) => InternalRepository.Value.ContainsCmsItem(slug);

	public virtual bool TryGetCMSItem(string slug, out CMSItem cmsItem) => InternalRepository.Value.TryGetCMSItem(slug, out cmsItem);

	public virtual void AddCMSItem(CMSItem cmsItem) => InternalRepository.Value.AddCMSItem(cmsItem);

	public virtual void UpdateCMSItem(CMSItem cmsItem) => InternalRepository.Value.UpdateCMSItem(cmsItem);

	public virtual void AddOrUpdateCMSItem(CMSItem cmsItem) => InternalRepository.Value.AddOrUpdateCMSItem(cmsItem);

	public virtual void RemoveCmsItem(string slug) => InternalRepository.Value.RemoveCmsItem(slug);

	protected override void DisposeInternal() {
		base.DisposeInternal();
		if (InternalRepository.Loaded)
			InternalRepository.Value.Dispose();

	}

	protected override async ValueTask DisposeInternalAsync() {
		if (InternalRepository.Loaded)
			await InternalRepository.Value.DisposeAsync();
		await base.DisposeInternalAsync();
	}

	#region Inner Types

	/// <summary>
	/// A part of the monitored repository. It asks the repository that is loaded at the moment of each call, so it stays valid when the registry
	/// changes on disk and the repository is loaded again. It reads, and it refuses every event and every write that a subclass does not forward.
	/// </summary>
	private abstract class MonitoredPartBase<TEntity, TRepository> : IRepository<TEntity, string>
		where TRepository : IRepository<TEntity, string> {

		public event EventHandlerEx<TEntity> Changing { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<TEntity> Changed { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<TEntity> Saving { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<TEntity> Saved { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx Clearing { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx Cleared { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<TEntity> Adding { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<TEntity> Added { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<TEntity> Updating { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<TEntity> Updated { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<string> Deleting { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }
		public event EventHandlerEx<string> Deleted { add => throw new NotSupportedException(); remove => throw new NotSupportedException(); }

		/// <summary>The same part of the repository that is loaded now.</summary>
		protected abstract TRepository Current { get; }

		/// <inheritdoc />
		public virtual bool Contains(string identity) => Current.Contains(identity);

		/// <inheritdoc />
		public virtual Task<bool> ContainsAsync(string identity) => Current.ContainsAsync(identity);

		/// <inheritdoc />
		public virtual bool TryGet(string identity, out TEntity entity) => Current.TryGet(identity, out entity);

		/// <inheritdoc />
		public virtual Task<(bool, TEntity)> TryGetAsync(string identity) => Current.TryGetAsync(identity);

		/// <inheritdoc />
		public virtual void Create(TEntity entity) => throw new NotSupportedException();

		/// <inheritdoc />
		public virtual Task CreateAsync(TEntity entity) => throw new NotSupportedException();

		/// <inheritdoc />
		public virtual void Update(TEntity entity) => throw new NotSupportedException();

		/// <inheritdoc />
		public virtual Task UpdateAsync(TEntity entity) => throw new NotSupportedException();

		/// <inheritdoc />
		public virtual void Delete(string identity) => throw new NotSupportedException();

		/// <inheritdoc />
		public virtual Task DeleteAsync(string identity) => throw new NotSupportedException();

		/// <inheritdoc />
		public virtual void Clear() => throw new NotSupportedException();

		/// <inheritdoc />
		public virtual Task ClearAsync() => throw new NotSupportedException();

		/// <summary>Does nothing, since the monitored repository disposes the repository that it loaded.</summary>
		public void Dispose() {
		}

		/// <summary>Does nothing, since the monitored repository disposes the repository that it loaded.</summary>
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>The Notion objects of the monitored repository, which can be read.</summary>
	private sealed class MonitoredObjectRepository(MonitoredRepository owner) : MonitoredPartBase<IObject, IObjectRepository>, IObjectRepository {

		/// <inheritdoc />
		public IEnumerable<string> IDs => Current.IDs;

		/// <inheritdoc />
		protected override IObjectRepository Current => owner.InternalRepository.Value.Objects;
	}

	/// <summary>The object graphs of the monitored repository, which can be read and added.</summary>
	private sealed class MonitoredGraphRepository(MonitoredRepository owner) : MonitoredPartBase<NotionObjectGraph, IGraphRepository>, IGraphRepository {

		/// <inheritdoc />
		public IEnumerable<string> IDs => Current.IDs;

		/// <inheritdoc />
		protected override IGraphRepository Current => owner.InternalRepository.Value.Graphs;

		/// <inheritdoc />
		public override void Create(NotionObjectGraph entity) => Current.Create(entity);

		/// <inheritdoc />
		public override Task CreateAsync(NotionObjectGraph entity) => Current.CreateAsync(entity);
	}

	/// <summary>
	/// The resources of the monitored repository. They can be read, added and updated, and files can be shared and released. No resource can be removed
	/// and no rendered file imported or removed.
	/// </summary>
	private sealed class MonitoredResourceRepository(MonitoredRepository owner)
		: MonitoredPartBase<LocalNotionResource, IResourceRepository>, IResourceRepository {

		/// <inheritdoc />
		protected override IResourceRepository Current => owner.InternalRepository.Value.Resources;

		/// <inheritdoc />
		public override void Create(LocalNotionResource entity) => Current.Create(entity);

		/// <inheritdoc />
		public override Task CreateAsync(LocalNotionResource entity) => Current.CreateAsync(entity);

		/// <inheritdoc />
		public override void Update(LocalNotionResource entity) => Current.Update(entity);

		/// <inheritdoc />
		public override Task UpdateAsync(LocalNotionResource entity) => Current.UpdateAsync(entity);

		/// <inheritdoc />
		public bool ContainsName(string name) => Current.ContainsName(name);

		/// <inheritdoc />
		public bool TryGetByName(string name, out LocalNotionEditableResource resource) => Current.TryGetByName(name, out resource);

		/// <inheritdoc />
		public void Delete(string resourceID, bool removeChildren) => throw new NotSupportedException();

		/// <inheritdoc />
		public bool TryGetParent(string objectID, out LocalNotionResource parent) => Current.TryGetParent(objectID, out parent);

		/// <inheritdoc />
		public IEnumerable<LocalNotionResource> GetChildren(string resourceID) => Current.GetChildren(resourceID);

		/// <inheritdoc />
		public LocalNotionFile[] GetLinkedFiles(string resourceID) => Current.GetLinkedFiles(resourceID);

		/// <inheritdoc />
		public bool TryGetFileBySource(string sourceID, out LocalNotionFile file) => Current.TryGetFileBySource(sourceID, out file);

		/// <inheritdoc />
		public LocalNotionFile ImportFile(string sourceID, string filename, string mimeType, string contentFile, string referrerID)
			=> Current.ImportFile(sourceID, filename, mimeType, contentFile, referrerID);

		/// <inheritdoc />
		public void AddFileReference(string fileID, string referrerID) => Current.AddFileReference(fileID, referrerID);

		/// <inheritdoc />
		public void RemoveFileReference(string fileID, string referrerID) => Current.RemoveFileReference(fileID, referrerID);

		/// <inheritdoc />
		public bool ContainsRender(string resourceID, RenderType renderType) => Current.ContainsRender(resourceID, renderType);

		/// <inheritdoc />
		public bool TryFindRenderBySlug(string slug, out CachedSlug result) => Current.TryFindRenderBySlug(slug, out result);

		/// <inheritdoc />
		public string ImportRender(string resourceID, RenderType renderType, string renderedFile) => throw new NotSupportedException();

		/// <inheritdoc />
		public void RemoveRender(string resourceID, RenderType renderType) => throw new NotSupportedException();

		/// <inheritdoc />
		public string CalculateRenderSlug(LocalNotionResource resource, RenderType render, string renderedFilename)
			=> Current.CalculateRenderSlug(resource, render, renderedFilename);

		/// <summary>Enters a scope that ends by saving the monitored repository, which it refuses.</summary>
		public TaskContextScope EnterUpdateScope() => ResourceRepository.EnterUpdateScope(owner);

		/// <inheritdoc />
		public IEnumerator<LocalNotionResource> GetEnumerator() => Current.GetEnumerator();

		/// <inheritdoc />
		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	#endregion
}

