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

/// <summary>
/// The resources of a Local Notion repository: the pages, databases, workspaces and files that it renders or serves, with their rendered files and the
/// addresses those are served at. Enumerating it yields every resource. Reach it through <see cref="ILocalNotionRepository.Resources"/>.
/// </summary>
/// <remarks>
/// The registry of the repository records the resources, so a change is on disk once the repository is saved. <see cref="EnterUpdateScope"/> saves once for
/// a batch of changes.
/// </remarks>
public interface IResourceRepository : IRepository<LocalNotionResource, string>, IEnumerable<LocalNotionResource> {

	/// <summary>Whether a page or database has the given name.</summary>
	bool ContainsName(string name);

	/// <summary>Finds the page or database with the given name.</summary>
	bool TryGetByName(string name, out LocalNotionEditableResource resource);

	/// <summary>
	/// Removes a resource with its rendered files, its folder and its graph. A page releases its cover and icon. With
	/// <paramref name="removeChildren"/> the resources beneath it are removed as well.
	/// </summary>
	/// <exception cref="InvalidOperationException">The repository has no such resource.</exception>
	void Delete(string resourceID, bool removeChildren);

	/// <summary>Finds the page, database or workspace that holds a Notion object, by following the parents of the stored objects.</summary>
	bool TryGetParent(string objectID, out LocalNotionResource parent);

	/// <summary>The resources directly beneath a resource.</summary>
	IEnumerable<LocalNotionResource> GetChildren(string resourceID);

	/// <summary>
	/// The files that the Notion objects of a page or database name, each once. A pulled file belongs to no page, since several can name it, so these are not
	/// among the page's <see cref="GetChildren"/>.
	/// </summary>
	/// <exception cref="InvalidOperationException">The repository has no such resource.</exception>
	LocalNotionFile[] GetLinkedFiles(string resourceID);

	/// <summary>
	/// The file that holds the content of an upload. Uploads with the same content share one file, so the file can have the ID of another upload.
	/// </summary>
	/// <param name="sourceID">The identifier that the upload's address gives it.</param>
	bool TryGetFileBySource(string sourceID, out LocalNotionFile file);

	/// <summary>
	/// Stores the content of an upload and returns its file. Content that a file already holds is not stored again, and that file serves the upload as
	/// well. An upload whose content changed leaves the file that it had, which is deleted unless other uploads share it.
	/// </summary>
	/// <param name="sourceID">The identifier that the upload's address gives it. It names a new file.</param>
	/// <param name="contentFile">The downloaded content, which is copied.</param>
	/// <param name="referrerID">The page or database that uses the file, or null when none is to be recorded.</param>
	LocalNotionFile ImportFile(string sourceID, string filename, string mimeType, string contentFile, string referrerID);

	/// <summary>Records that a page or database uses a file. It counts once, however often it is pulled.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such file.</exception>
	void AddFileReference(string fileID, string referrerID);

	/// <summary>
	/// Releases the use of a file by a page or database. The file is deleted with its last reference. A file without recorded references, from before they
	/// were counted, is deleted unless another page shows it as its cover or icon.
	/// </summary>
	/// <exception cref="InvalidOperationException">The repository has no such file.</exception>
	void RemoveFileReference(string fileID, string referrerID);

	/// <summary>Whether a resource has a rendered file of the given kind on disk.</summary>
	bool ContainsRender(string resourceID, RenderType renderType);

	/// <summary>Finds the rendered file that is served at an address, which can also be the custom address of a website page.</summary>
	bool TryFindRenderBySlug(string slug, out CachedSlug result);

	/// <summary>
	/// Copies a rendered file into the repository as the render of a resource, in place of the one it had, and returns where it is. The address of the
	/// render is live from then on, and an address that a removed copy had redirects to it.
	/// </summary>
	/// <exception cref="InvalidOperationException">The repository has no such resource.</exception>
	string ImportRender(string resourceID, RenderType renderType, string renderedFile);

	/// <summary>Deletes the rendered file of the given kind that a resource has, if any.</summary>
	/// <exception cref="InvalidOperationException">The repository has no such resource.</exception>
	void RemoveRender(string resourceID, RenderType renderType);

	/// <summary>The address at which a rendered file of a resource is served.</summary>
	string CalculateRenderSlug(LocalNotionResource resource, RenderType render, string renderedFilename);

	/// <summary>
	/// Starts a batch of changes. Scopes that are entered while one is open join it, and the repository is saved once when the outermost scope ends, also
	/// when the work inside it failed, so what was changed until then is kept.
	/// </summary>
	TaskContextScope EnterUpdateScope();
}
