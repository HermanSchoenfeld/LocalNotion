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
/// Guards a resource repository with the lock of the synchronized Local Notion repository that it belongs to: reads share the lock and writes hold it alone.
/// </summary>
/// <remarks>Its update scope saves through the synchronized repository, so the save holds the lock as well.</remarks>
public class SynchronizedResourceRepository : ResourceRepositoryDecorator {

	private readonly SynchronizedLocalNotionRepository _owner;

	/// <summary>Wraps the resources of the repository that a synchronized repository guards.</summary>
	public SynchronizedResourceRepository(IResourceRepository resources, SynchronizedLocalNotionRepository owner)
		: base(resources) {
		Guard.ArgumentNotNull(owner, nameof(owner));
		_owner = owner;
	}

	/// <inheritdoc />
	public override bool Contains(string identity) {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.Contains(identity);
	}

	/// <inheritdoc />
	public override bool TryGet(string identity, out LocalNotionResource entity) {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.TryGet(identity, out entity);
	}

	/// <inheritdoc />
	public override void Create(LocalNotionResource entity) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.Create(entity);
	}

	/// <inheritdoc />
	public override void Update(LocalNotionResource entity) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.Update(entity);
	}

	/// <inheritdoc />
	public override void Delete(string identity) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.Delete(identity);
	}

	/// <inheritdoc />
	public override void Delete(string resourceID, bool removeChildren) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.Delete(resourceID, removeChildren);
	}

	/// <inheritdoc />
	public override void Clear() {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.Clear();
	}

	/// <inheritdoc />
	public override LocalNotionFile[] GetLinkedFiles(string resourceID) {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.GetLinkedFiles(resourceID);
	}

	/// <inheritdoc />
	public override bool TryGetFileBySource(string sourceID, out LocalNotionFile file) {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.TryGetFileBySource(sourceID, out file);
	}

	/// <inheritdoc />
	public override LocalNotionFile ImportFile(string sourceID, string filename, string mimeType, string contentFile, string referrerID) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			return base.ImportFile(sourceID, filename, mimeType, contentFile, referrerID);
	}

	/// <inheritdoc />
	public override void AddFileReference(string fileID, string referrerID) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.AddFileReference(fileID, referrerID);
	}

	/// <inheritdoc />
	public override void RemoveFileReference(string fileID, string referrerID) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.RemoveFileReference(fileID, referrerID);
	}

	/// <inheritdoc />
	public override bool ContainsRender(string resourceID, RenderType renderType) {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.ContainsRender(resourceID, renderType);
	}

	/// <inheritdoc />
	public override bool TryFindRenderBySlug(string slug, out CachedSlug result) {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.TryFindRenderBySlug(slug, out result);
	}

	/// <inheritdoc />
	public override string ImportRender(string resourceID, RenderType renderType, string renderedFile) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			return base.ImportRender(resourceID, renderType, renderedFile);
	}

	/// <inheritdoc />
	public override void RemoveRender(string resourceID, RenderType renderType) {
		// A writer holds the lock alone.
		using (_owner.EnterWriteScope())
			base.RemoveRender(resourceID, renderType);
	}

	/// <inheritdoc />
	public override string CalculateRenderSlug(LocalNotionResource resource, RenderType render, string renderedFilename) {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.CalculateRenderSlug(resource, render, renderedFilename);
	}

	/// <inheritdoc />
	public override TaskContextScope EnterUpdateScope() => ResourceRepository.EnterUpdateScope(_owner);

	/// <inheritdoc />
	public override IEnumerator<LocalNotionResource> GetEnumerator() {
		// Readers share the lock.
		using (_owner.EnterReadScope())
			return base.GetEnumerator();
	}
}
