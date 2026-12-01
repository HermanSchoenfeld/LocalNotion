// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Sphere10.Framework.Data;

namespace LocalNotion.Core;

/// <summary>
/// A repository that keeps each entity as a JSON file named by its Notion identifier, in one folder of a Local Notion repository. The Notion objects and
/// the object graphs are stored this way. A subclass tells how an entity is identified and named in messages.
/// </summary>
/// <remarks>The file of an entity is found from its identifier, so nothing is indexed or held in memory, and every read parses the file again.</remarks>
public abstract class JsonFileRepositoryBase<TEntity> : SyncRepositoryBase<TEntity, string> {

	private readonly LocalNotionRepository _owner;
	private readonly ReverseGuidStringFileStore _store;

	/// <summary>Opens the folder in which the entities of a loaded repository are kept.</summary>
	protected JsonFileRepositoryBase(LocalNotionRepository owner, string folder) {
		// The store maps an identifier to a file, spread over sub-folders.
		Guard.ArgumentNotNull(owner, nameof(owner));
		_owner = owner;
		_store = new ReverseGuidStringFileStore(folder, LocalNotionHelper.ObjectGuidToId, LocalNotionHelper.ObjectIdToGuid, fileExtension: ".json");
	}

	/// <summary>The identifiers of the stored entities, read from the folder as they are asked for.</summary>
	public IEnumerable<string> IDs {
		get {
			_owner.CheckLoaded();
			return _store.FileKeys;
		}
	}

	/// <summary>How an entity is called in a message, such as "Object".</summary>
	protected abstract string EntityName { get; }

	/// <inheritdoc />
	public override bool Contains(string identity) {
		// An entity is stored when its file exists.
		_owner.CheckLoaded();
		return _store.ContainsFile(identity);
	}

	/// <inheritdoc />
	public override bool TryGet(string identity, out TEntity entity) {
		// An entity without a file is not stored.
		_owner.CheckLoaded();
		var path = _store.GetFilePath(identity);
		if (!File.Exists(path)) {
			entity = default;
			return false;
		}
		entity = Tools.Json.ReadFromFile<TEntity>(path);
		return true;
	}

	/// <inheritdoc />
	public override void Create(TEntity entity) {
		// Registering the identifier creates a blank file, which the entity then fills.
		_owner.CheckLoaded();
		var identity = GetID(entity);
		if (!_owner.SuppressNotifications)
			NotifyAdding(entity);
		_store.RegisterFile(identity);
		Tools.Json.WriteToFile(_store.GetFilePath(identity), entity, FileMode.Create);
		if (!_owner.SuppressNotifications)
			NotifyAdded(entity);
	}

	/// <inheritdoc />
	public override void Update(TEntity entity) {
		// Only a stored entity can be replaced.
		_owner.CheckLoaded();
		var identity = GetID(entity);
		Guard.Ensure(Contains(identity), $"{EntityName} not found: {identity}");
		if (!_owner.SuppressNotifications)
			NotifyUpdating(entity);
		Tools.Json.WriteToFile(_store.GetFilePath(identity), entity, FileMode.Create);
		if (!_owner.SuppressNotifications)
			NotifyUpdated(entity);
	}

	/// <inheritdoc />
	public override void Delete(string identity) {
		// The store fails for an identifier that it does not hold.
		_owner.CheckLoaded();
		if (!_owner.SuppressNotifications)
			NotifyDeleting(identity);
		_store.Delete(identity);
		if (!_owner.SuppressNotifications)
			NotifyDeleted(identity);
	}

	/// <inheritdoc />
	public override void Clear() {
		// Every file of the folder goes.
		if (!_owner.SuppressNotifications)
			NotifyClearing();
		_store.Clear();
		if (!_owner.SuppressNotifications)
			NotifyCleared();
	}

	/// <summary>Where the file of an entity is, whether or not it exists.</summary>
	internal string GetFilePath(string identity) => _store.GetFilePath(identity);

	/// <summary>The identifier under which an entity is stored.</summary>
	protected abstract string GetID(TEntity entity);

	/// <inheritdoc />
	protected override void DisposeInternal() => _store.Dispose();
}
