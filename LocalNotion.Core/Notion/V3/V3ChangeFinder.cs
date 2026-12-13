// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using V3 = Sphere10.Framework.Web.Notion.V3;

namespace LocalNotion.Core;

/// <summary>
/// Adds to the changes of the wrapped finder those that Notion's private API tells. It asks Notion for the record of every object the
/// repository holds, a hundred per call, and compares each record's version with the one the repository recorded. That finds an edit
/// the moment it is made, which the search of the official API finds only once its index has taken the edit in.
/// </summary>
/// <remarks>
/// The private API only says where to look. Every changed object is read again through the fetchers, after its record, so the version
/// of a change never claims more than the object that comes with it, and an object counts as removed only when the official API no
/// longer returns it either. An object without a recorded version is taken as edited when Notion stamped its last edit in the minute
/// of its last pull or later. The changes of the wrapped finder are kept: the private API cannot see what the repository does not
/// hold yet, and when it fails they are all there is. A view is found here alone, since the search of the official API never returns
/// one: a view whose version changed is read again, one in the trash is told as removed, and one without a recorded version is read
/// once, since its record tells no edit time.
/// </remarks>
public class V3ChangeFinder : NotionChangeFinderDecorator {

	/// <summary>How many records one call asks for.</summary>
	public const int BatchSize = 100;

	private readonly V3Session _session;
	private readonly INotionPageFetcher _pages;
	private readonly INotionDatabaseFetcher _databases;
	private readonly INotionDataSourceFetcher _dataSources;
	private readonly INotionViewFetcher _views;
	private readonly INotionWorkspaceFetcher _workspace;
	private readonly ILogger _logger;

	/// <summary>Wraps a change finder.</summary>
	/// <param name="internalFinder">The finder whose changes are added to.</param>
	/// <param name="session">The private API.</param>
	/// <param name="pages">Reads a changed page.</param>
	/// <param name="databases">Reads a changed database.</param>
	/// <param name="dataSources">Reads a changed data source.</param>
	/// <param name="views">Reads a changed view.</param>
	/// <param name="workspace">Tells whether an object that the records put in the trash still exists.</param>
	/// <param name="logger">Receives what was found.</param>
	internal V3ChangeFinder(
		INotionChangeFinder internalFinder, V3Session session, INotionPageFetcher pages, INotionDatabaseFetcher databases,
		INotionDataSourceFetcher dataSources, INotionViewFetcher views, INotionWorkspaceFetcher workspace, ILogger logger
	)
		: base(internalFinder) {
		Guard.ArgumentNotNull(session, nameof(session));
		Guard.ArgumentNotNull(pages, nameof(pages));
		Guard.ArgumentNotNull(databases, nameof(databases));
		Guard.ArgumentNotNull(dataSources, nameof(dataSources));
		Guard.ArgumentNotNull(views, nameof(views));
		Guard.ArgumentNotNull(workspace, nameof(workspace));
		_session = session;
		_pages = pages;
		_databases = databases;
		_dataSources = dataSources;
		_views = views;
		_workspace = workspace;
		_logger = logger ?? new NoOpLogger();
	}

	/// <inheritdoc />
	public override async Task<NotionChangeSet> FindChangesAsync(IEnumerable<NotionKnownObject> known, DateTime since, CancellationToken cancellationToken = default) {
		// The records are read first, so that everything read afterwards is at least as new as the versions they tell.
		Guard.ArgumentNotNull(known, nameof(known));
		var held = known.ToArray();
		var records = await ReadRecordsAsync(held, cancellationToken);
		var searched = await base.FindChangesAsync(held, since, cancellationToken);
		if (records is null)
			return searched;

		// What the search found is kept, and what the records tell is added to it.
		var changes = new Dictionary<string, NotionChange>(StringComparer.OrdinalIgnoreCase);
		foreach (var change in searched.Changes)
			changes[change.ID] = change;
		var versions = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
		var found = 0;
		foreach (var item in held) {
			// A record that the private API's user cannot read tells nothing, and the object is left to the search.
			cancellationToken.ThrowIfCancellationRequested();
			var state = ReadState(records, item);
			if (state is null)
				continue;

			// An unchanged object only tells its version.
			if (state.Alive && !IsEdited(item, state)) {
				versions[item.ID] = state.Version;
				continue;
			}

			// A changed object is read as it is now, unless the search read it already.
			var searchedObject = changes.TryGetValue(item.ID, out var searchedChange) ? searchedChange.Object : null;
			var change = searchedObject != null
				? new NotionChange(item.ID, NotionChangeKind.Edited, searchedObject, state.Version)
				: await ReadChangeAsync(item, state, cancellationToken);
			if (change is null)
				continue;
			if (change.Object is IVersionedObject versioned)
				versioned.Version = state.Version;
			if (state.Alive)
				versions[item.ID] = state.Version;
			changes[item.ID] = change;
			found++;
		}
		_logger.Info($"Notion's records tell of {found} changed object(s) among the {held.Length} that the repository holds");
		return new NotionChangeSet { Changes = changes.Values.ToArray(), Versions = versions };
	}

	// Reads the record of every held object, or null when the private API cannot be asked.
	private async Task<V3.RecordMap> ReadRecordsAsync(NotionKnownObject[] held, CancellationToken cancellationToken) {
		// A page and a database are records of the block table, a data source is one of the collection table and a view has a table of its own.
		var pointers = held.Select(item => new V3.RecordPointer(TableOf(item.Kind), item.ID)).ToArray();
		var records = new V3.RecordMap();
		foreach (var batch in pointers.Chunk(BatchSize)) {
			var chunk = await _session.TryAsync(
				"reading the versions of what the repository holds",
				client => client.SyncRecordValuesAsync(batch, cancellationToken),
				cancellationToken
			);
			if (chunk?.RecordMap is null)
				return null;
			records.Merge(chunk.RecordMap);
		}
		return records;
	}

	// The table of the private API that holds the records of a kind of object.
	private static string TableOf(NotionObjectKind kind)
		=> kind switch {
			NotionObjectKind.DataSource => V3.RecordPointer.CollectionTable,
			NotionObjectKind.View => V3.RecordPointer.CollectionViewTable,
			_ => V3.RecordPointer.BlockTable
		};

	// What a record tells of a held object, or null when the map has no record of it.
	private static RecordState ReadState(V3.RecordMap records, NotionKnownObject item) {
		if (item.Kind == NotionObjectKind.DataSource) {
			var collection = records.GetCollection(item.ID);
			return collection is null ? null : new RecordState(collection.Version, collection.Alive, null);
		}
		if (item.Kind == NotionObjectKind.View) {
			var view = records.GetCollectionView(item.ID);
			return view is null ? null : new RecordState(view.Version, view.Alive, null);
		}
		var block = records.GetBlock(item.ID);
		return block is null ? null : new RecordState(block.Version, block.Alive, block.LastEditedOn);
	}

	// A recorded version decides alone. Without one, an edit stamped in the minute of the last pull or later may have come after that pull,
	// and a view, whose record tells no edit time, is read once to learn its version.
	private static bool IsEdited(NotionKnownObject item, RecordState state) {
		if (item.Version.HasValue)
			return item.Version != state.Version;
		if (item.Kind == NotionObjectKind.View)
			return true;
		if (state.LastEditedOn is not { } edited)
			return false;
		var synced = item.LastSyncedOn.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(item.LastSyncedOn, DateTimeKind.Utc) : item.LastSyncedOn.ToUniversalTime();
		return edited >= new DateTime(synced.Year, synced.Month, synced.Day, synced.Hour, synced.Minute, 0, DateTimeKind.Utc);
	}

	// Reads a changed object through the official API. Null leaves the object to the search, and the failure is reported.
	private async Task<NotionChange> ReadChangeAsync(NotionKnownObject item, RecordState state, CancellationToken cancellationToken) {
		try {
			// A view in the trash is gone from the tabs of its database, whose views are read again without it.
			if (!state.Alive && item.Kind == NotionObjectKind.View)
				return new NotionChange(item.ID, NotionChangeKind.Removed, null, state.Version);

			// An object in the trash that the official API no longer returns is gone. The records alone never remove anything.
			if (!state.Alive && item.Kind != NotionObjectKind.DataSource) {
				var qualification = await _workspace.QualifyObjectAsync(item.ID, cancellationToken);
				if (qualification.ResourceType is null)
					return new NotionChange(item.ID, NotionChangeKind.Removed, null, state.Version);
			}

			// Anything else is read as it is now, which tells a page or database in the trash as well.
			IObject current = item.Kind switch {
				NotionObjectKind.Database => await _databases.FetchDatabaseAsync(item.ID, cancellationToken),
				NotionObjectKind.DataSource => await _dataSources.FetchDataSourceAsync(item.ID, cancellationToken),
				NotionObjectKind.View => await _views.FetchViewAsync(item.ID, cancellationToken),
				_ => await _pages.FetchPageAsync(item.ID, cancellationToken)
			};
			return current is null ? null : new NotionChange(item.ID, NotionChangeKind.Edited, current, state.Version);
		} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
			throw;
		} catch (Exception error) {
			_logger.Warning($"'{item.ID}' changed in Notion and could not be read: {error.Message}");
			return null;
		}
	}

	#region Inner Types

	/// <summary>What a record of the private API tells of a held object.</summary>
	/// <param name="Version">The version of the record.</param>
	/// <param name="Alive">Whether the object is outside the trash.</param>
	/// <param name="LastEditedOn">The minute of the last edit in UTC, which a data source does not tell.</param>
	private sealed record RecordState(long Version, bool Alive, DateTime? LastEditedOn);

	#endregion
}
