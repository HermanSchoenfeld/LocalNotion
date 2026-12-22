// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Collections;
using System.Text.RegularExpressions;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using File = System.IO.File;

namespace LocalNotion.Core;

/// <summary>
/// The resources of a loaded Local Notion repository. It records them in the repository's registry, finds them by identifier, name, address, upload and
/// content, and owns their rendered files and the files that pages share. The repository creates it when it is loaded.
/// </summary>
/// <remarks>
/// A change marks the repository as needing a save, and the repository hears of every change before the subscribers of the events here do. The lookups
/// are rebuilt from the registry after every change.
/// </remarks>
public class ResourceRepository : SyncRepositoryBase<LocalNotionResource, string>, IResourceRepository {

	private record RetiredRender(string ResourceID, RenderType RenderType);

	private static readonly Regex _renderLink = new("resource://([0-9a-fA-F-]{36}):", RegexOptions.CultureInvariant);

	private readonly LocalNotionRepository _owner;
	private readonly ObjectRepository _objects;
	private readonly GraphRepository _graphs;
	// Render addresses of resources removed in this session; a re-added copy at another address keeps the old one as a redirect.
	private readonly Dictionary<RetiredRender, string> _retiredRenders = new();
	private readonly ICache<string, LocalNotionResource> _resourcesByNID;
	private readonly ICache<string, CachedSlug> _renderBySlug;
	private readonly ICache<string, LocalNotionEditableResource> _resourceByName;
	// Files by the uploads whose content they hold and by their content hash, so that the same content is stored once.
	private readonly ICache<string, LocalNotionFile> _filesBySource;
	private readonly ICache<string, LocalNotionFile> _filesByContentHash;
	// The registry goes when the repository is disposed, and a lookup that is rebuilt after that fails as it always did.
	private LocalNotionRegistry _registry;

	/// <summary>Takes the registry of a loaded repository with the stores of its Notion objects and graphs.</summary>
	internal ResourceRepository(LocalNotionRepository owner, LocalNotionRegistry registry, ObjectRepository objects, GraphRepository graphs) {
		// The repository owns the registry, the paths and the save.
		Guard.ArgumentNotNull(owner, nameof(owner));
		Guard.ArgumentNotNull(registry, nameof(registry));
		Guard.ArgumentNotNull(objects, nameof(objects));
		Guard.ArgumentNotNull(graphs, nameof(graphs));
		_owner = owner;
		_registry = registry;
		_objects = objects;
		_graphs = graphs;

		// create the resource lookup table
		_resourcesByNID = new BulkFetchActionCache<string, LocalNotionResource>(
			() => {
				var cachedValues = new Dictionary<string, LocalNotionResource>();
				foreach (var resource in _registry.Resources) {
					if (cachedValues.ContainsKey(resource.ID))
						throw new InvalidOperationException($"Duplicate resource ID found in repository: {resource.ID}");
					cachedValues[resource.ID] = resource;

					// We store the local notion database under the primary datasource id as well, as a hack. A linked database has none,
					// since the database that holds the rows of its data source is stored under it.
					if (resource is LocalNotionDatabase { PrimaryDataSourceID.Length: > 0 } lnd) {
						if (cachedValues.ContainsKey(lnd.PrimaryDataSourceID))
							throw new InvalidOperationException($"A conflicting resource was found for DataSourceID: {lnd.PrimaryDataSourceID}");
						cachedValues[lnd.PrimaryDataSourceID] = resource;
					}
				}
				return cachedValues;
			}
		);

		// Create the slug lookup table
		_renderBySlug = new BulkFetchActionCache<string, CachedSlug>(
			() => _registry
			      .Resources
			      .SelectMany(resource => resource.Renders.Select(render => (render.Value.Slug, resource, render)))
			      .Concat(
				      _registry
					      .Resources
					      .Where(r => r is LocalNotionPage { CMSProperties.CustomSlug: not null })
					      .Cast<LocalNotionPage>()
					      .Where(x => x.Renders.ContainsKey(RenderType.HTML))
					      .Select(x => (x.CMSProperties.CustomSlug, (LocalNotionResource)x, x.Renders.Single(z => z.Key == RenderType.HTML)))
			      )
			      .Distinct(x => x.Item1, StringComparer.InvariantCultureIgnoreCase)
			      // possible exception if duplicate slug found in repo
			      .ToDictionary(x => x.Item1, x => new CachedSlug(x.Item2.ID, x.Item3.Key, x.Item1), StringComparer.InvariantCultureIgnoreCase)
		);

		// Create name lookup table
		_resourceByName = new BulkFetchActionCache<string, LocalNotionEditableResource>(
			() => _registry
			      .Resources
			      .Where(r => r is LocalNotionEditableResource)
			      .Cast<LocalNotionEditableResource>()
			      .ToDictionary(r => r.Name)
		);

		// Track files by upload and by content. Two files from before files were shared can hold the same content, and the first one serves then.
		_filesBySource = new BulkFetchActionCache<string, LocalNotionFile>(
			() => _registry
			      .Resources
			      .OfType<LocalNotionFile>()
			      .SelectMany(file => file.Sources.Select(source => (source, file)))
			      .GroupBy(x => x.source)
			      .ToDictionary(x => x.Key, x => x.First().file)
		);
		_filesByContentHash = new BulkFetchActionCache<string, LocalNotionFile>(
			() => _registry
			      .Resources
			      .OfType<LocalNotionFile>()
			      .Where(file => file.ContentHash != null)
			      .GroupBy(file => file.ContentHash)
			      .ToDictionary(x => x.Key, x => x.First())
		);
	}

	/// <inheritdoc />
	public override bool Contains(string identity) => _resourcesByNID.ContainsCachedItem(identity);

	/// <inheritdoc />
	public virtual bool ContainsName(string name) => _resourceByName.ContainsCachedItem(name);

	/// <inheritdoc />
	public override bool TryGet(string identity, out LocalNotionResource entity) {
		// A missing identifier names no resource.
		_owner.CheckLoaded();
		if (identity == null) {
			entity = null;
			return false;
		}

		// A database is also found by the identifier of its data source.
		if (!_resourcesByNID.ContainsCachedItem(identity)) {
			entity = null;
			return false;
		}
		entity = _resourcesByNID[identity];
		return true;
	}

	/// <inheritdoc />
	public virtual bool TryGetByName(string name, out LocalNotionEditableResource resource) {
		// Names are looked up in memory.
		if (!_resourceByName.ContainsCachedItem(name)) {
			resource = null;
			return false;
		}
		resource = _resourceByName[name];
		return true;
	}

	/// <summary>Adds a resource and creates its folder. A page that was removed in this session keeps the address it had as a redirect.</summary>
	/// <exception cref="InvalidOperationException">A resource has the same identifier or name.</exception>
	public override void Create(LocalNotionResource entity) {
		// Identifiers and names are unique.
		_owner.CheckLoaded();
		Guard.ArgumentNotNull(entity, nameof(entity));
		Guard.Against(_resourcesByNID.ContainsCachedItem(entity.ID), $"Resource '{entity.ID}' already registered");
		if (entity is LocalNotionEditableResource lner) {
			Guard.Ensure(!string.IsNullOrWhiteSpace(lner.Name), $"Resource name was null or whitespace");
			Guard.Ensure(!_resourceByName.ContainsCachedItem(lner.Name), $"Resource with name '{lner.Name}' already exists.");
		}
		if (entity is LocalNotionDatabase { PrimaryDataSourceID.Length: > 0 } lnd)
			Guard.Against(_resourcesByNID.ContainsCachedItem(lnd.PrimaryDataSourceID), $"Resource '{lnd.PrimaryDataSourceID}' already registered (Data Source ID)");
		RaiseAdding(entity);

		// Give the resource an empty folder of its own where its kind has one.
		var resourceFolder = _owner.Paths.GetResourceFolderPath(entity.Type, entity.ID, FileSystemPathType.Absolute);
		var useObjectIDFolder = entity.Type switch {
			LocalNotionResourceType.File => _registry.Paths.UseFileIDFolders,
			LocalNotionResourceType.Page => _registry.Paths.UsePageIDFolders,
			LocalNotionResourceType.Database => _registry.Paths.UseDatabaseIDFolders,
			LocalNotionResourceType.Workspace => _registry.Paths.UseWorkspaceIDFolders,
			LocalNotionResourceType.CMS => false,
			_ => throw new NotSupportedException(entity.Type.ToString())
		};
		if (useObjectIDFolder) {
			//Guard.Against(Directory.Exists(resourceFolder), $"Resource '{resource.ID}' path was already existing (dangling resource)");
			// 2012-02-27 No longer enforce dangling resources, since they aren't cleaned at load time
			if (Directory.Exists(resourceFolder))
				Tools.FileSystem.DeleteDirectory(resourceFolder);
			Directory.CreateDirectory(resourceFolder);
		}

		// Update slug cache with CMS properties (if applicable)
		if (entity is LocalNotionPage { CMSProperties.CustomSlug: not null } lnp && lnp.TryGetRender(RenderType.HTML, out _))
			_renderBySlug[lnp.CMSProperties.CustomSlug] = new(entity.ID, RenderType.HTML, lnp.CMSProperties.CustomSlug);
		_registry.Add(entity);
		FlushCaches();
		_owner.RequiresSave = true;

		// The resource's addresses are live again, and a re-added page keeps its previous address as a redirect.
		foreach (var existingRender in entity.Renders.Values)
			_owner.RemoveRedirect(existingRender.Slug);
		if (entity.Type is LocalNotionResourceType.Page or LocalNotionResourceType.Database
			&& _retiredRenders.TryGetValue(new RetiredRender(entity.ID, RenderType.HTML), out var retired)) {
			// The HTML render may come from a later render command, so its address is calculated from the title now
			// and corrected when the render is imported.
			var expected = entity.Renders.TryGetValue(RenderType.HTML, out var html)
				? html.Slug
				: CalculateRenderSlug(
					entity,
					RenderType.HTML,
					_owner.Paths.CalculateResourceFilePath(entity.Type, entity.ID, entity.Title, RenderType.HTML, FileSystemPathType.Absolute)
				);
			_owner.AddRedirect(retired, expected, RedirectType.Hard, entity.ID);
		}
		RaiseAdded(entity);
	}

	/// <summary>
	/// Copies the fields of a detached resource onto the stored one with the same identifier. Rendered files are not touched, so use it only to change
	/// fields: it can leave renders dangling.
	/// </summary>
	/// <exception cref="InvalidOperationException">No such resource is stored, its kind differs, or another resource has its new name.</exception>
	public override void Update(LocalNotionResource entity) {
		// NOTE: Dangerous implementation. This could result in dangling resources/renders. Only invoke this method
		// if changing fields
		Guard.ArgumentNotNull(entity, nameof(entity));
		Guard.Ensure(TryGet(entity.ID, out var resourceInstance), "Resource was not found");
		Guard.Ensure(entity.Type == resourceInstance.Type, "Cannot update resource type");
		if (entity is LocalNotionEditableResource lner) {
			Guard.Ensure(!string.IsNullOrWhiteSpace(lner.Name), $"Resource name was null or whitespace");
			var lnerInstance = (LocalNotionEditableResource)resourceInstance;
			if (lnerInstance.Name != lner.Name)
				Guard.Ensure(!_resourceByName.ContainsCachedItem(lner.Name), $"Resource with name '{lner.Name}' already exists.");
		}

		// Observers must see the stored metadata before the detached replacement is copied.
		RaiseUpdating(resourceInstance);
		if (entity is LocalNotionEditableResource editable) {
			var stored = (LocalNotionEditableResource)resourceInstance;
			stored.Name = editable.Name;
			stored.CreatedOn = editable.CreatedOn;
			stored.LastEditedOn = editable.LastEditedOn;
			stored.Cover = editable.Cover;
			stored.Thumbnail = editable.Thumbnail;
			stored.FeatureImageID = editable.FeatureImageID;
			stored.Keywords = editable.Keywords;
			stored.Bookmarks = editable.Bookmarks;
			stored.CMSProperties = editable.CMSProperties;
		}
		if (entity is LocalNotionPage page)
			((LocalNotionPage)resourceInstance).Sequence = page.Sequence;
		if (entity is LocalNotionDatabase database) {
			var stored = (LocalNotionDatabase)resourceInstance;
			stored.PrimaryDataSourceID = database.PrimaryDataSourceID;
			stored.LinkedDataSourceID = database.LinkedDataSourceID;
			stored.Description = database.Description;
			stored.Properties = database.Properties;
		}

		// Std props
		resourceInstance.Title = entity.Title;
		resourceInstance.ID = entity.ID;
		resourceInstance.ParentResourceID = entity.ParentResourceID;
		resourceInstance.LastSyncedOn = entity.LastSyncedOn;
		resourceInstance.Renders = entity.Renders;
		foreach (var render in resourceInstance.Renders.Values)
			_owner.RemoveRedirect(render.Slug);

		// Don't need to do anything
		FlushCaches();
		_owner.RequiresSave = true;
		RaiseUpdated(resourceInstance);
	}

	/// <summary>Removes a resource and leaves the resources beneath it.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such resource.</exception>
	public override void Delete(string identity) => Delete(identity, false);

	/// <inheritdoc />
	public virtual void Delete(string resourceID, bool removeChildren) {
		// Only a stored resource can be removed.
		_owner.CheckLoaded();
		Guard.ArgumentNotNullOrWhitespace(resourceID, nameof(resourceID));
		if (!_resourcesByNID.ContainsCachedItem(resourceID))
			throw new InvalidOperationException($"Resource {resourceID} not found");
		var resource = _resourcesByNID[resourceID];
		RaiseDeleting(resourceID);

		// Remove resource renders, remembering their addresses in case a refreshed copy is added at another one
		foreach (var render in resource.Renders) {
			if (!string.IsNullOrWhiteSpace(render.Value.Slug))
				_retiredRenders[new RetiredRender(resourceID, render.Key)] = render.Value.Slug;
			RemoveRenderInternal(resource, render.Key, render.Value);
		}

		// Remove resource folder if any
		if (_owner.Paths.UsesObjectIDSubFolders(resource.Type)) {
			var resourceFolderPath = _owner.Paths.GetResourceFolderPath(resource.Type, resource.ID, FileSystemPathType.Absolute);
			if (Directory.Exists(resourceFolderPath))
				Tools.FileSystem.DeleteDirectory(resourceFolderPath);
		}

		// Remove graph
		if (_graphs.Contains(resourceID))
			_graphs.Delete(resourceID);

		// Release the page's icon and cover. Each is deleted unless another page uses the same file.
		if (resource is LocalNotionPage page) {
			if (page.Thumbnail.Type == ThumbnailType.Image && TryFindRenderBySlug(page.Thumbnail.Data, out var attachedFileRender)
				&& this.TryGetFile(attachedFileRender.ResourceID, out _))
				RemoveFileReference(attachedFileRender.ResourceID, resourceID);
			if (!string.IsNullOrWhiteSpace(page.Cover) && TryFindRenderBySlug(page.Cover, out attachedFileRender)
				&& this.TryGetFile(attachedFileRender.ResourceID, out _))
				RemoveFileReference(attachedFileRender.ResourceID, resourceID);
		}

		// Remove child resource if any. The rows of a database name its data source as their parent, and go with the database that holds them.
		if (removeChildren) {
			foreach (var child in GetChildren(resourceID))
				Delete(child.ID, removeChildren);
			if (resource is LocalNotionDatabase { PrimaryDataSourceID.Length: > 0 } holder)
				foreach (var row in GetChildren(holder.PrimaryDataSourceID))
					Delete(row.ID, removeChildren);
		}

		// Remove from caches
		_registry.Remove(resource);
		FlushCaches();
		_owner.RequiresSave = true;
		RaiseDeleted(resource);
	}

	/// <summary>Removes every resource, one after the other and without the resources beneath each.</summary>
	public override void Clear() {
		// The identifiers are listed first, since removing changes the registry.
		_owner.CheckLoaded();
		_registry.Resources.Select(r => r.ID).ToArray().ForEach(x => Delete(x, false));
	}

	/// <inheritdoc />
	public virtual bool TryGetParent(string objectID, out LocalNotionResource parent) {
		// An object that is not stored has no known parent.
		parent = null;
		if (!_objects.TryGet(objectID, out var obj))
			return false;
		var parentID = obj.GetParent()?.Id;
		if (string.IsNullOrWhiteSpace(parentID))
			return false;

		// The parent is a resource, or a block whose own parent is looked for.
		return TryGet(parentID, out parent) || TryGetParent(parentID, out parent);
	}

	/// <inheritdoc />
	public virtual IEnumerable<LocalNotionResource> GetChildren(string resourceID)
		=> this.Where(x => x.ParentResourceID == resourceID).ToArray();  // ToArray ensures enumeration completes as

	/// <inheritdoc />
	public virtual LocalNotionFile[] GetLinkedFiles(string resourceID) {
		// A link can also name a page, or a file that was not pulled.
		_owner.CheckLoaded();
		return FindNamedFiles(GetObjectIDs(this.Get(resourceID)).Distinct())
			.Select(id => TryGet(id, out var resource) ? resource : null)
			.OfType<LocalNotionFile>()
			.ToArray();
	}

	/// <inheritdoc />
	public virtual bool TryGetFileBySource(string sourceID, out LocalNotionFile file) {
		// The uploads of every file are tracked in memory.
		_owner.CheckLoaded();
		Guard.ArgumentNotNullOrWhitespace(sourceID, nameof(sourceID));
		if (!_filesBySource.ContainsCachedItem(sourceID)) {
			file = null;
			return false;
		}
		file = _filesBySource[sourceID];
		return true;
	}

	/// <inheritdoc />
	public virtual LocalNotionFile ImportFile(string sourceID, string filename, string mimeType, string contentFile, string referrerID) {
		// Files are compared by their bytes, including the ones that were stored before they were.
		_owner.CheckLoaded();
		Guard.ArgumentNotNullOrWhitespace(sourceID, nameof(sourceID));
		Guard.ArgumentNotNullOrWhitespace(filename, nameof(filename));
		Guard.FileExists(contentFile);
		HashStoredFiles();
		var contentHash = LocalNotionFile.CalculateContentHash(contentFile);
		var references = referrerID is null ? [] : new[] { referrerID };

		// An upload whose content changed leaves the file that it had. A file that no other upload shares goes, and its users follow to the new content.
		var hasFile = TryGetFileBySource(sourceID, out var file);
		if (hasFile && file.ContentHash != contentHash) {
			if (file.Sources.Length == 1) {
				references = file.References.Union(references).ToArray();
				Delete(file.ID, false);
			} else {
				RaiseUpdating(file);
				file.Sources = file.Sources.Where(source => source != sourceID).ToArray();
				file.References = file.References.Except(references).ToArray();
				FlushCaches();
				_owner.RequiresSave = true;
				RaiseUpdated(file);
			}
			hasFile = false;
		}

		// Content that a file already holds is not stored again. That file serves the upload as well, and gets its bytes back if they were lost.
		if (!hasFile && _filesByContentHash.ContainsCachedItem(contentHash)) {
			file = _filesByContentHash[contentHash];
			hasFile = true;
		}
		if (hasFile) {
			RaiseUpdating(file);
			file.Sources = file.Sources.Union([sourceID]).ToArray();
			file.References = file.References.Union(references).ToArray();
			FlushCaches();
			_owner.RequiresSave = true;
			RaiseUpdated(file);
			if (!ContainsRender(file.ID, RenderType.File))
				ImportRender(file.ID, RenderType.File, contentFile);
			return file;
		}

		// New content becomes a file named after its upload, or after its content while a file that other uploads share has that name.
		file = LocalNotionFile.Parse(Contains(sourceID) ? LocalNotionFile.CalculateID(sourceID, contentHash) : sourceID, filename, null, mimeType);
		file.ContentHash = contentHash;
		file.Sources = [sourceID];
		file.References = references;
		Create(file);
		ImportRender(file.ID, RenderType.File, contentFile);
		return file;
	}

	/// <inheritdoc />
	public virtual void AddFileReference(string fileID, string referrerID) {
		// A page counts once, however often it is pulled.
		_owner.CheckLoaded();
		Guard.ArgumentNotNullOrWhitespace(referrerID, nameof(referrerID));
		var file = this.GetFile(fileID);
		if (file.References.Contains(referrerID))
			return;

		// Use the repository's normal change notifications and save lifecycle.
		RaiseUpdating(file);
		file.References = [.. file.References, referrerID];
		_owner.RequiresSave = true;
		RaiseUpdated(file);
	}

	/// <inheritdoc />
	public virtual void RemoveFileReference(string fileID, string referrerID) {
		// A file that other pages use only loses the reference.
		_owner.CheckLoaded();
		Guard.ArgumentNotNullOrWhitespace(referrerID, nameof(referrerID));
		var file = this.GetFile(fileID);
		var remaining = file.References.Where(reference => reference != referrerID).ToArray();
		if (remaining.Length > 0) {
			if (remaining.Length == file.References.Length)
				return;
			RaiseUpdating(file);
			file.References = remaining;
			_owner.RequiresSave = true;
			RaiseUpdated(file);
			return;
		}

		// The last reference takes the file with it. The users of a file from before references were counted are unknown, so such a file stays while
		// another page shows it as its cover or icon.
		if (file.References.Length == 0 && IsCoverOrIconOfAnother(file, referrerID))
			return;
		Delete(fileID, false);
	}

	/// <inheritdoc />
	public virtual bool ContainsRender(string resourceID, RenderType renderType) {
		// A render that the registry records can still be missing on disk.
		Guard.ArgumentNotNull(resourceID, nameof(resourceID));
		if (!TryGet(resourceID, out var resource))
			return false;
		if (!resource.Renders.TryGetValue(renderType, out var render))
			return false;
		var file = Path.GetFullPath(render.LocalPath, _owner.Paths.GetRepositoryPath(FileSystemPathType.Absolute));
		return File.Exists(file);
	}

	/// <inheritdoc />
	public virtual bool TryFindRenderBySlug(string slug, out CachedSlug result) {
		// Addresses are looked up in memory, the custom addresses of website pages among them.
		if (!_renderBySlug.ContainsCachedItem(slug)) {
			result = null;
			return false;
		}
		result = _renderBySlug[slug];
		return true;
	}

	/// <inheritdoc />
	public virtual string ImportRender(string resourceID, RenderType renderType, string renderedFile) {
		// The rendered file must exist, since it is copied.
		Guard.ArgumentNotNull(resourceID, nameof(resourceID));
		Guard.ArgumentNotNull(renderedFile, nameof(renderedFile));
		Guard.FileExists(renderedFile);
		_owner.CheckLoaded();
		var resource = this.Get(resourceID);
		RaiseUpdating(resource);
		string resourceRenderPath = null;
		if (resource.Renders.ContainsKey(renderType)) {
			// Remove existing render
			var render = resource.Renders[renderType];
			resourceRenderPath = Path.GetFullPath(render.LocalPath, _owner.Paths.GetRepositoryPath(FileSystemPathType.Absolute));
			if (File.Exists(resourceRenderPath))
				File.Delete(resourceRenderPath);
			resource.Renders.Remove(renderType);
		}

		// Try to re-use prior render path (in ebook path profiles, we may have conflicting filenames so this ensures same filename is used)
		if (resourceRenderPath == null) {
			resourceRenderPath = _owner.Paths.CalculateResourceFilePath(resource.Type, resource.ID, resource.Title, renderType, FileSystemPathType.Absolute);
			resourceRenderPath = _owner.Paths.ResolveConflictingFilePath(resourceRenderPath);
		}
		Tools.FileSystem.CopyFile(renderedFile, resourceRenderPath, true, true);
		var renderEntry = new RenderEntry {
			LocalPath = Path.GetRelativePath(_owner.Paths.GetRepositoryPath(FileSystemPathType.Absolute), resourceRenderPath),
			Slug = CalculateRenderSlug(resource, renderType, resourceRenderPath)
		};
		resource.Renders[renderType] = renderEntry;
		FlushCaches();
		_owner.RequiresSave = true;

		// The render's address is live. A render replacing one of a removed copy keeps the old address as a redirect.
		if (_retiredRenders.Remove(new RetiredRender(resourceID, renderType), out var retired))
			_owner.AddRedirect(retired, renderEntry.Slug, RedirectType.Hard, resourceID);
		_owner.RemoveRedirect(renderEntry.Slug);
		RaiseUpdated(resource);
		return resourceRenderPath;
	}

	/// <inheritdoc />
	public virtual void RemoveRender(string resourceID, RenderType renderType) {
		// A resource without that render stays as it is.
		_owner.CheckLoaded();
		var resource = this.Get(resourceID);
		if (!resource.Renders.TryGetValue(renderType, out var render))
			return;
		RaiseUpdating(resource);
		RemoveRenderInternal(resource, renderType, render);
		RaiseUpdated(resource);
	}

	/// <inheritdoc />
	public virtual string CalculateRenderSlug(LocalNotionResource resource, RenderType render, string renderedFilename) {
		// Add resource type folder part (if has one)
		var slugBuilder = new List<string>();
		var resourceTypeFolder = _owner.Paths.GetResourceTypeFolderPath(resource.Type, FileSystemPathType.Relative);
		if (!string.IsNullOrWhiteSpace(resourceTypeFolder))
			slugBuilder.Add(resourceTypeFolder);

		// Add object if folder (if has one)
		if (_owner.Paths.UsesObjectIDSubFolders(resource.Type))
			slugBuilder.Add(LocalNotionHelper.SanitizeSlug(resource.ID));

		// A file keeps its name, and a page is addressed by its name in lower case without the extension.
		if (render == RenderType.File) {
			// use proper filename
			renderedFilename = Tools.FileSystem.GetCaseCorrectFilePath(renderedFilename);
			slugBuilder.Add(Path.GetFileName(renderedFilename));
		} else
			// add HTML/PDF file without extension and lowercase
			slugBuilder.Add(LocalNotionHelper.SanitizeSlug(Path.GetFileNameWithoutExtension(renderedFilename)));
		return slugBuilder.ToDelimittedString("/");
	}

	/// <inheritdoc />
	public virtual TaskContextScope EnterUpdateScope() => EnterUpdateScope(_owner);

	/// <inheritdoc />
	public IEnumerator<LocalNotionResource> GetEnumerator() {
		// The registry hands out a copy, so the resources can change while they are enumerated.
		_owner.CheckLoaded();
		return ((IEnumerable<LocalNotionResource>)_registry.Resources).GetEnumerator();
	}

	/// <inheritdoc />
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	/// <summary>
	/// Enters the update scope of a repository. Scopes of the same repository in one call context join the outermost one, which saves through
	/// <paramref name="repository"/> when it ends, so a wrapper that guards the save is the one to pass.
	/// </summary>
	internal static TaskContextScope EnterUpdateScope(ILocalNotionRepository repository)
		=> new(repository.SaveAsync, ContextScopePolicy.None, "[LocalNotion Scope]:" + repository.Paths.GetRegistryFilePath(FileSystemPathType.Absolute));

	/// <summary>Drops the lookups, which are rebuilt from the registry when they are next asked.</summary>
	internal void FlushCaches() {
		// Each lookup is rebuilt from the registry when it is next asked.
		_resourcesByNID.Purge();
		_renderBySlug.Purge();
		_resourceByName.Purge();
		_filesBySource.Purge();
		_filesByContentHash.Purge();
	}

	/// <summary>The files that Notion objects name, since a pull has replaced their addresses by links to them.</summary>
	internal HashSet<string> FindNamedFiles(IEnumerable<string> objectIDs)
		=> objectIDs
			.Where(_objects.Contains)
			.SelectMany(objectID => _renderLink.Matches(File.ReadAllText(_objects.GetFilePath(objectID))).Select(match => match.Groups[1].Value))
			.ToHashSet(StringComparer.OrdinalIgnoreCase);

	/// <summary>The Notion objects of a resource: what its graph names, and the data source of a database.</summary>
	internal IEnumerable<string> GetObjectIDs(LocalNotionResource resource) {
		// The resource itself comes first.
		yield return resource.ID;
		if (resource is LocalNotionDatabase { PrimaryDataSourceID: not null } database)
			yield return database.PrimaryDataSourceID;
		if (_graphs.TryGet(resource.ID, out var graph))
			foreach (var node in graph.VisitAll())
				yield return node.ObjectID;
	}

	/// <summary>Gives every stored file that lacks one its content hash, which happens once in a repository from before files were compared by content.</summary>
	internal void HashStoredFiles() {
		// A file whose bytes are missing has nothing to hash.
		var hashed = false;
		foreach (var file in _registry.Resources.OfType<LocalNotionFile>().Where(file => file.ContentHash is null)) {
			if (!file.Renders.TryGetValue(RenderType.File, out var render))
				continue;
			var path = Path.GetFullPath(render.LocalPath, _owner.Paths.GetRepositoryPath(FileSystemPathType.Absolute));
			if (!File.Exists(path))
				continue;
			file.ContentHash = LocalNotionFile.CalculateContentHash(path);
			hashed = true;
		}
		if (!hashed)
			return;
		FlushCaches();
		_owner.RequiresSave = true;
	}

	/// <summary>Records for every file the pages and databases whose Notion objects name it, which is what a pull records one page at a time.</summary>
	internal void RebuildFileReferences() {
		// Ask every page and database which files it names.
		var users = this
			.OfType<LocalNotionEditableResource>()
			.SelectMany(resource => GetLinkedFiles(resource.ID).Select(file => (File: file.ID, User: resource.ID)))
			.ToLookup(x => x.File, x => x.User);
		foreach (var file in _registry.Resources.OfType<LocalNotionFile>()) {
			var references = users[file.ID].Distinct().ToArray();
			if (references.Length == file.References.Length && !references.Except(file.References).Any())
				continue;
			file.References = references;
			_owner.RequiresSave = true;
		}
	}

	/// <inheritdoc />
	protected override void DisposeInternal() {
		// A lookup that is asked after this fails, since the registry is gone.
		_resourceByName.Purge();
		_resourcesByNID.Purge();
		_registry = null;
		_renderBySlug.Purge();
	}

	// Deletes a rendered file of a resource and forgets it.
	private void RemoveRenderInternal(LocalNotionResource resource, RenderType renderType, RenderEntry render) {
		// A render whose file is already gone is forgotten all the same.
		var fileToDelete = Path.GetFullPath(render.LocalPath, _owner.Paths.GetRepositoryPath(FileSystemPathType.Absolute));
		if (File.Exists(fileToDelete))
			File.Delete(fileToDelete);
		resource.Renders.Remove(renderType);
		FlushCaches();
		_owner.RequiresSave = true;
	}

	// Whether a page other than the given one shows the file as its cover or icon.
	private bool IsCoverOrIconOfAnother(LocalNotionFile file, string resourceID)
		=> this
			.OfType<LocalNotionPage>()
			.Where(page => page.ID != resourceID)
			.SelectMany(page => new[] { page.Cover, page.Thumbnail.Type == ThumbnailType.Image ? page.Thumbnail.Data : null })
			.Any(address => !string.IsNullOrWhiteSpace(address) && TryFindRenderBySlug(address, out var render) && render.ResourceID == file.ID);

	// The repository hears of a change first: it marks itself as changing and runs its own handling. The subscribers follow, unless the repository
	// suppresses notifications, as it does while it is cleared.
	private void RaiseAdding(LocalNotionResource resource) {
		// Nobody hears of it while the repository suppresses notifications.
		if (_owner.NotifyResourceAdding(resource.ID))
			NotifyAdding(resource);
	}

	// The repository first, then the subscribers.
	private void RaiseAdded(LocalNotionResource resource) {
		// Nobody hears of it while the repository suppresses notifications.
		if (_owner.NotifyResourceAdded(resource))
			NotifyAdded(resource);
	}

	// The repository first, then the subscribers. Both see the stored resource before it changes.
	private void RaiseUpdating(LocalNotionResource resource) {
		// Nobody hears of it while the repository suppresses notifications.
		if (_owner.NotifyResourceUpdating(resource.ID))
			NotifyUpdating(resource);
	}

	// The repository first, then the subscribers.
	private void RaiseUpdated(LocalNotionResource resource) {
		// Nobody hears of it while the repository suppresses notifications.
		if (_owner.NotifyResourceUpdated(resource))
			NotifyUpdated(resource);
	}

	// The repository first, then the subscribers.
	private void RaiseDeleting(string resourceID) {
		// Nobody hears of it while the repository suppresses notifications.
		if (_owner.NotifyResourceRemoving(resourceID))
			NotifyDeleting(resourceID);
	}

	// The repository gets the removed resource, and the subscribers its identifier, as the repository contract has it.
	private void RaiseDeleted(LocalNotionResource resource) {
		// Nobody hears of it while the repository suppresses notifications.
		if (_owner.NotifyResourceRemoved(resource))
			NotifyDeleted(resource.ID);
	}
}
