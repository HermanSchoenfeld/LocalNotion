// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Collections;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core;

/// <summary>Forwards every member to another resource repository. Derive from it to change or observe some of them.</summary>
public class ResourceRepositoryDecorator : RepositoryDecorator<LocalNotionResource, string, IResourceRepository>, IResourceRepository {

	/// <summary>Wraps a resource repository.</summary>
	public ResourceRepositoryDecorator(IResourceRepository resources)
		: base(resources) {
	}

	/// <inheritdoc />
	public virtual bool ContainsName(string name) => InternalCollection.ContainsName(name);

	/// <inheritdoc />
	public virtual bool TryGetByName(string name, out LocalNotionEditableResource resource) => InternalCollection.TryGetByName(name, out resource);

	/// <inheritdoc />
	public virtual void Delete(string resourceID, bool removeChildren) => InternalCollection.Delete(resourceID, removeChildren);

	/// <inheritdoc />
	public virtual bool TryGetParent(string objectID, out LocalNotionResource parent) => InternalCollection.TryGetParent(objectID, out parent);

	/// <inheritdoc />
	public virtual IEnumerable<LocalNotionResource> GetChildren(string resourceID) => InternalCollection.GetChildren(resourceID);

	/// <inheritdoc />
	public virtual LocalNotionFile[] GetLinkedFiles(string resourceID) => InternalCollection.GetLinkedFiles(resourceID);

	/// <inheritdoc />
	public virtual bool TryGetFileBySource(string sourceID, out LocalNotionFile file) => InternalCollection.TryGetFileBySource(sourceID, out file);

	/// <inheritdoc />
	public virtual LocalNotionFile ImportFile(string sourceID, string filename, string mimeType, string contentFile, string referrerID)
		=> InternalCollection.ImportFile(sourceID, filename, mimeType, contentFile, referrerID);

	/// <inheritdoc />
	public virtual void AddFileReference(string fileID, string referrerID) => InternalCollection.AddFileReference(fileID, referrerID);

	/// <inheritdoc />
	public virtual void RemoveFileReference(string fileID, string referrerID) => InternalCollection.RemoveFileReference(fileID, referrerID);

	/// <inheritdoc />
	public virtual bool ContainsRender(string resourceID, RenderType renderType) => InternalCollection.ContainsRender(resourceID, renderType);

	/// <inheritdoc />
	public virtual bool TryFindRenderBySlug(string slug, out CachedSlug result) => InternalCollection.TryFindRenderBySlug(slug, out result);

	/// <inheritdoc />
	public virtual string ImportRender(string resourceID, RenderType renderType, string renderedFile)
		=> InternalCollection.ImportRender(resourceID, renderType, renderedFile);

	/// <inheritdoc />
	public virtual void RemoveRender(string resourceID, RenderType renderType) => InternalCollection.RemoveRender(resourceID, renderType);

	/// <inheritdoc />
	public virtual string CalculateRenderSlug(LocalNotionResource resource, RenderType render, string renderedFilename)
		=> InternalCollection.CalculateRenderSlug(resource, render, renderedFilename);

	/// <inheritdoc />
	public virtual TaskContextScope EnterUpdateScope() => InternalCollection.EnterUpdateScope();

	/// <inheritdoc />
	public virtual IEnumerator<LocalNotionResource> GetEnumerator() => InternalCollection.GetEnumerator();

	/// <inheritdoc />
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
