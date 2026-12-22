// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using File = System.IO.File;

namespace LocalNotion.Core;

/// <summary>Lookups and writes of resources that are written in terms of <see cref="IResourceRepository"/>.</summary>
public static class ResourceRepositoryExtensions {

	/// <summary>The resource with the given identifier.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such resource.</exception>
	public static LocalNotionResource Get(this IResourceRepository resources, string objectID)
		=> resources.TryGet(objectID, out var resource) ? resource : throw new InvalidOperationException($"Resource '{objectID}' not found");

	/// <summary>The page or database with the given name.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such resource.</exception>
	public static LocalNotionEditableResource GetByName(this IResourceRepository resources, string name)
		=> resources.TryGetByName(name, out var resource) ? resource : throw new InvalidOperationException($"Resource '{name}' not found");

	/// <summary>Finds the page with the given identifier. A resource of another kind is not found.</summary>
	public static bool TryGetPage(this IResourceRepository resources, string pageID, out LocalNotionPage page) {
		// A resource of another kind is no page.
		page = null;
		if (!resources.TryGet(pageID, out var resource))
			return false;
		if (resource is not LocalNotionPage lnp)
			return false;
		page = lnp;
		return true;
	}

	/// <summary>The page with the given identifier.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such page.</exception>
	public static LocalNotionPage GetPage(this IResourceRepository resources, string pageID)
		=> resources.TryGetPage(pageID, out var resource) ? resource : throw new InvalidOperationException($"Page '{pageID}' not found");

	/// <summary>Finds the database with the given identifier. A resource of another kind is not found.</summary>
	public static bool TryGetDatabase(this IResourceRepository resources, string databaseID, out LocalNotionDatabase database) {
		// A resource of another kind is no database.
		database = null;
		if (!resources.TryGet(databaseID, out var resource))
			return false;
		if (resource is not LocalNotionDatabase lndb)
			return false;
		database = lndb;
		return true;
	}

	/// <summary>The database with the given identifier.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such database.</exception>
	public static LocalNotionDatabase GetDatabase(this IResourceRepository resources, string databaseID)
		=> resources.TryGetDatabase(databaseID, out var resource) ? resource : throw new InvalidOperationException($"Database '{databaseID}' not found");

	/// <summary>Finds the file with the given identifier. A resource of another kind is not found.</summary>
	public static bool TryGetFile(this IResourceRepository resources, string fileID, out LocalNotionFile file) {
		// A resource of another kind is no file.
		file = null;
		if (!resources.TryGet(fileID, out var resource))
			return false;
		if (resource is not LocalNotionFile lnf)
			return false;
		file = lnf;
		return true;
	}

	/// <summary>The file with the given identifier.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such file.</exception>
	public static LocalNotionFile GetFile(this IResourceRepository resources, string fileID)
		=> resources.TryGetFile(fileID, out var resource) ? resource : throw new InvalidOperationException($"File '{fileID}' not found");

	/// <summary>Adds a resource, or updates the one with the same identifier if there is one.</summary>
	public static void Save(this IResourceRepository resources, LocalNotionResource resource) {
		// A stored resource is updated, and a new one is added.
		if (resources.Contains(resource.ID))
			resources.Update(resource);
		else
			resources.Create(resource);
	}

	/// <summary>Gives a resource an empty rendered file, which reserves its place and address until the real one is rendered.</summary>
	public static void ImportBlankRender(this IResourceRepository resources, string resourceID, RenderType renderType) {
		// The repository copies the file, so the temporary one goes when the render is imported.
		var tmpFile = Path.GetTempFileName();
		using var disposables = new Disposables();
		disposables.Add(() => File.Delete(tmpFile));
		resources.ImportRender(resourceID, renderType, tmpFile);
	}

	/// <summary>A resource followed by the resources above it, nearest first.</summary>
	public static IEnumerable<LocalNotionResource> GetAncestry(this IResourceRepository resources, LocalNotionResource resource) {
		// The walk ends at a resource whose parent is not stored.
		do {
			yield return resource;
		} while (resources.TryGet(resource.ParentResourceID, out resource));
	}

	/// <summary>The rendered file that is served at an address, with the resource it belongs to.</summary>
	/// <exception cref="InvalidOperationException">Nothing is served at the address.</exception>
	public static RenderEntry FindRenderBySlug(this IResourceRepository resources, string slug, out LocalNotionResource resource) {
		// The resource is looked up by the address, as it always was here.
		if (!resources.TryFindRenderBySlug(slug, out var render))
			throw new InvalidOperationException($"No render with slug '{slug}' was found");
		resource = resources.Get(slug);
		return resource.Renders[render.RenderType];
	}
}
