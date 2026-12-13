// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Net;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// Pulls only what changed in Notion since the last completed pull of a database. Every row of the database is listed, which finds changed, new,
/// moved and deleted rows. Pages and databases further down (child pages and the rows of child databases) are found by the gateway's
/// <see cref="INotionChangeFinder" />. Each one found is climbed through its Notion parents to the database; one outside it is ignored. The
/// changed objects are pulled first, then their ancestors, deepest first and each once, since an ancestor shows what lies below it.
/// </summary>
/// <remarks>
/// The change finder searches Notion for what was edited since the last pull. A gateway that reads Notion's private API also compares the version
/// of everything the repository holds below the database with Notion's, which finds an edit before the search does, and an object that is gone.
/// An object whose version changed is read again in full whatever its edit time, which Notion stamps only to the minute, and so is the page
/// that showed an object which is gone. The pull records those versions for the next one. A pull with no record of the last one, a forced pull,
/// or a change of the database itself pulls everything, as <see cref="StandardSyncOrchestrator" /> does. Without the private API, a page that
/// the API moved or deleted below a row keeps every edit time, so only such a pull finds it.
/// <para>
/// A database that a page shows holds rows of its own. They are listed with every pull as the rows of the database itself are, since Notion
/// stamps neither a database nor the page that shows it when a row is added, moved or put in the trash, and its search finds an edit late.
/// A linked database holds no rows: when the rows that it shows changed, its views are read again and the page that shows it is rendered
/// again.
/// </para>
/// <para>
/// The views of a database, and the pages each shows, are read again when a row of that database was added, changed or removed. With
/// the private API they are also read again when the author changed, added, removed or reordered a view, which Notion tells through
/// the version of the view and of the database and through nothing else. Without it, the order of the first view, which is the order of
/// the rows, is asked for with every pull, and any other change of a view waits for a pull of everything.
/// </para>
/// </remarks>
public class FastSyncOrchestrator : SyncOrchestratorBase {
	private readonly HashSet<string> _changed = new(StringComparer.Ordinal);
	private readonly HashSet<string> _viewsChanged = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> _viewDatabases = new(StringComparer.OrdinalIgnoreCase);
	private readonly HashSet<string> _linkedMarked = new(StringComparer.Ordinal);
	private bool _fast;

	public FastSyncOrchestrator(INotionGateway notion, ILocalNotionRepository repository, IBookmarkBuilder bookmarkBuilder = null)
		: base(notion, repository, bookmarkBuilder) {
	}

	/// <inheritdoc />
	protected override async Task<LocalNotionResource[]> PullDatabaseAsync(
		string databaseID, DateTime? knownNotionLastEditTime, DownloadOptions options, CancellationToken cancellationToken
	) {
		// Everything is pulled when the last pull is unknown or the database itself changed.
		var lastSync = Repository.GetDatabaseSyncTime(databaseID);
		if (options.ForceRefresh || lastSync is null || !Repository.Resources.TryGetDatabase(databaseID, out var localDatabase)
			|| string.IsNullOrWhiteSpace(localDatabase.PrimaryDataSourceID)) {
			Logger.Info($"Pulling all of database '{databaseID}'");
			return await DownloadDatabaseContentAsync(databaseID, knownNotionLastEditTime, options, cancellationToken);
		}
		var notionDatabase = await FetchDatabaseHeader(databaseID, cancellationToken);
		if (localDatabase.LastEditedOn != notionDatabase.LastEditedTime || WasSyncedInEditMinute(localDatabase)) {
			Logger.Info($"Database '{localDatabase.Title}' changed, pulling all of it");
			return await DownloadDatabaseContentAsync(databaseID, notionDatabase.LastEditedTime, options, cancellationToken);
		}

		// Only the children that the repository does not hold yet are followed from a page.
		_fast = true;
		try {
			return await PullChangesAsync(localDatabase, lastSync.Value, options, cancellationToken);
		} finally {
			_fast = false;
			_changed.Clear();
			_viewsChanged.Clear();
			_viewDatabases.Clear();
			_linkedMarked.Clear();
		}
	}

	/// <inheritdoc />
	protected override bool ShouldDownloadChild(string childID) => !_fast || !Repository.Resources.Contains(LocalNotionHelper.SanitizeObjectID(childID));

	/// <inheritdoc />
	protected override bool IsKnownChanged(string objectID) => _changed.Contains(LocalNotionHelper.SanitizeObjectID(objectID));

	private async Task<LocalNotionResource[]> PullChangesAsync(
		LocalNotionDatabase database, DateTime lastSync, DownloadOptions options, CancellationToken cancellationToken
	) {
		// One pull session and one batch of repository changes, like a full pull.
		using var pull = BeginPull();
		using var download = EnterDownload();
		var downloads = new List<LocalNotionResource>();
		await using (Repository.Resources.EnterUpdateScope()) {
			var climber = new ParentClimber(this, database, cancellationToken);
			var nodes = new Dictionary<string, PullNode>(StringComparer.Ordinal);

			// What changed below the rows is asked first, so that everything read after it is at least as new as the versions it tells.
			var changes = await Notion.Changes.FindChangesAsync(GetKnownObjects(database), lastSync, cancellationToken);

			// The rows: a new, changed or moved-in row is pulled, and a row that Notion no longer lists is removed.
			Logger.Info($"Listing the rows of database '{database.Title}'");
			var rows = await FetchDatabasePagesAsync(database.PrimaryDataSourceID, null, cancellationToken).ToListAsync(cancellationToken);
			var rowsChanged = false;
			foreach (var row in rows) {
				var rowID = LocalNotionHelper.SanitizeObjectID(row.Id);
				if (!IsChangedRow(rowID, row.LastEditedTime, climber))
					continue;
				AddNode(nodes, new PullNode(rowID, false, 1, row.LastEditedTime, true));
				rowsChanged = true;
			}
			var listedRows = rows.Select(row => LocalNotionHelper.SanitizeObjectID(row.Id)).ToHashSet(StringComparer.Ordinal);
			foreach (var removedRow in Repository.Resources.GetChildren(database.ID)
				.Concat(Repository.Resources.GetChildren(database.PrimaryDataSourceID))
				.OfType<LocalNotionPage>()
				.Select(page => page.ID)
				.Distinct(StringComparer.Ordinal)
				.Where(id => !listedRows.Contains(id))
				.ToArray()) {
				Logger.Info($"Removing row '{removedRow}', which the database no longer lists");
				Repository.Resources.Delete(removedRow, true);
				_viewsChanged.Add(database.ID);
				rowsChanged = true;
			}
			rowsChanged |= RecordDatabaseRows(database.ID, rows.Select(row => row.Id));
			if (rowsChanged)
				await MarkLinkedDatabasesAsync(database.PrimaryDataSourceID, climber, nodes);

			// Everything that changed below the rows, with the ancestors that show it. Each change is brought up to date by the pull of one object.
			climber.Remember(changes.Changes.Select(change => change.Object).Where(changed => changed != null));
			var pulledBy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var change in changes.Changes) {
				cancellationToken.ThrowIfCancellationRequested();
				pulledBy[change.ID] = await AddChangedAsync(change, climber, nodes);
			}

			// The databases that the rows show hold rows of their own, which are listed in the same way. The changes were worked through
			// first, which removed the databases that left the site.
			foreach (var held in GetHeldDatabases(database)) {
				cancellationToken.ThrowIfCancellationRequested();
				try {
					await AddChangedRowsAsync(held, climber, nodes, cancellationToken);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					ReportFailure($"Failed to list the rows of database '{held.Title}' ({held.ID}).", error);
					if (!options.FaultTolerant)
						throw;
				}
			}

			// Deepest first, so an ancestor is pulled after what lies below it.
			var rendered = new List<LocalNotionResource>();
			var pulled = new HashSet<string>(StringComparer.Ordinal);
			foreach (var node in nodes.Values.OrderByDescending(node => node.Depth).ToArray()) {
				cancellationToken.ThrowIfCancellationRequested();
				// A new object below another new one is pulled with it.
				if (!node.ParentHeld && !Repository.Resources.Contains(node.ID))
					continue;
				try {
					downloads.AddRange(node.IsDatabase
						? await PullDatabaseNodeAsync(node, options, cancellationToken)
						: await DownloadPageAsync(node.ID, node.KnownLastEditTime, DownloadOptions.WithoutRender(options), cancellationToken));
					pulled.Add(node.ID);
					if (Repository.Resources.TryGet(node.ID, out var resource))
						rendered.Add(resource);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					ReportFailure($"Failed to process {(node.IsDatabase ? "database" : "page")} '{node.ID}'.", error);
					if (!options.FaultTolerant)
						throw;
				}
			}

			// The views of the database itself are read again when a row of it was pulled or removed, or when one of its views changed, and
			// once for a database pulled before views were recorded. The database is drawn again with them.
			if (pulled.Overlaps(listedRows))
				_viewsChanged.Add(database.ID);
			if (await RefreshDatabaseViewsAsync(database.ID, _viewsChanged.Contains(database.ID), cancellationToken, !Notion.UsesPrivateApi)) {
				pulled.Add(database.ID);
				rendered.Add(database);
			}

			// A version is recorded for what the repository holds as Notion had it then: everything unchanged, and each change that was pulled.
			// The version of a view is recorded on the view itself when it is read.
			var notPulled = pulledBy
				.Where(change => change.Value is null || !pulled.Contains(change.Value))
				.Select(change => change.Key)
				.ToHashSet(StringComparer.OrdinalIgnoreCase);
			Repository.RecordObjectVersions(changes.Versions.Where(version => !notPulled.Contains(version.Key) && !_viewDatabases.ContainsKey(version.Key)));

			// The ancestors are rendered again whether or not they changed, since what they show did.
			downloads.AddRange(rendered.Where(resource => !downloads.Any(held => held.ID == resource.ID)));

			// What concerns everything that was pulled is done once it all was
			await CompleteDownloadAsync(downloads, options, cancellationToken);
			if (options.Render)
				RenderDownloads(downloads, options, cancellationToken);
		}
		return downloads.ToArray();
	}

	// The pages and databases that the repository holds below a database, and the data source of each of those databases, with the version
	// that the repository recorded of each. With the private API, also the database itself and the views of every database held, since a
	// view tells its changes through its version alone.
	private NotionKnownObject[] GetKnownObjects(LocalNotionDatabase root) {
		// The children of each resource, read once. A row names its database or its data source as its parent.
		var children = Repository.Resources
			.OfType<LocalNotionEditableResource>()
			.Where(resource => resource.ParentResourceID != null)
			.ToLookup(resource => resource.ParentResourceID, StringComparer.Ordinal);
		var known = new List<NotionKnownObject>();
		var visited = new HashSet<string>(StringComparer.Ordinal) { root.ID, root.PrimaryDataSourceID };
		var pending = new Queue<string>(visited);
		if (Notion.UsesPrivateApi) {
			known.Add(new NotionKnownObject(root.ID, NotionObjectKind.Database, Repository.GetObjectVersion(root.ID), root.LastSyncedOn));
			AddKnownViews(known, root);
		}
		while (pending.TryDequeue(out var parentID)) {
			foreach (var resource in children[parentID]) {
				if (!visited.Add(resource.ID))
					continue;
				var kind = resource is LocalNotionDatabase ? NotionObjectKind.Database : NotionObjectKind.Page;
				known.Add(new NotionKnownObject(resource.ID, kind, Repository.GetObjectVersion(resource.ID), resource.LastSyncedOn));
				pending.Enqueue(resource.ID);
				if (Notion.UsesPrivateApi && resource is LocalNotionDatabase heldDatabase)
					AddKnownViews(known, heldDatabase);

				// The schema and title of a database belong to its data source, which has a version of its own.
				if (resource is LocalNotionDatabase { PrimaryDataSourceID: { Length: > 0 } dataSourceID } && visited.Add(dataSourceID)) {
					known.Add(new NotionKnownObject(dataSourceID, NotionObjectKind.DataSource, Repository.GetObjectVersion(dataSourceID), resource.LastSyncedOn));
					pending.Enqueue(dataSourceID);
				}
			}
		}
		return known.ToArray();
	}

	// Adds the views that the repository recorded of a database, each with the version it was read at, and remembers their database.
	private void AddKnownViews(ICollection<NotionKnownObject> known, LocalNotionDatabase database) {
		if (!Repository.Objects.TryGet(database.ID, out var stored) || stored is not Database { Views: { } views })
			return;
		foreach (var view in views) {
			known.Add(new NotionKnownObject(view.Id, NotionObjectKind.View, view.Version, database.LastSyncedOn));
			_viewDatabases[view.Id] = database.ID;
		}
	}

	// A row is pulled when the repository does not hold it, when it changed or may have changed in the minute of the last pull, or when it was
	// held elsewhere and moved into the database.
	private bool IsChangedRow(string rowID, DateTime listedLastEditTime, ParentClimber climber) {
		if (!Repository.Resources.TryGetPage(rowID, out var page))
			return true;
		if (page.LastEditedOn != listedLastEditTime)
			return true;
		if (WasSyncedInEditMinute(page))
			return true;
		return !climber.IsRoot(page.ParentResourceID);
	}

	// Adds a changed object, and the ancestors old and new that show it, to the objects to pull. Returns the ID of the page or database whose
	// pull brings the object up to date, or null when no pull of this one does.
	private async Task<string> AddChangedAsync(NotionChange change, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		string pulledBy = null;
		switch (change) {
			case not null when _viewDatabases.TryGetValue(change.ID, out var viewDatabaseID):
				pulledBy = await AddChangedViewAsync(viewDatabaseID, climber, nodes);
				break;
			case { Kind: NotionChangeKind.Removed }:
				await RemoveAsync(change.ID, climber, nodes);
				break;
			case { Object: Page page }:
				pulledBy = await AddChangedPageAsync(page, change.Version.HasValue, climber, nodes);
				break;
			case { Object: Database database }:
				pulledBy = await AddChangedDatabaseAsync(database, change.Version.HasValue, climber, nodes);
				break;
			case { Object: DataSource dataSource }:
				pulledBy = await AddChangedDataSourceAsync(dataSource, change.Version.HasValue, climber, nodes);
				break;
		}
		climber.SaveRetrievedBlocks();
		return pulledBy;
	}

	// A view that changed or went to the trash has the views of its database read again, and what shows the database is rendered again.
	private async Task<string> AddChangedViewAsync(string databaseID, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		// The views of the database of the pull are read once the changes below it were pulled.
		_viewsChanged.Add(databaseID);
		if (climber.IsRoot(databaseID))
			return databaseID;

		// A child database is reached as an ancestor is, which reads its views again and leaves its rows alone.
		if (!Repository.Objects.TryGet(databaseID, out var stored) || !stored.TryGetParent(out var parent))
			return null;
		var chain = await climber.ClimbAsync(parent);
		if (chain is null)
			return null;
		AddNode(nodes, new PullNode(databaseID, true, chain.Count + 1, null, chain.Count == 0 || IsHeld(chain[0])));
		AddChain(nodes, chain);
		return databaseID;
	}

	// A changed page is pulled with the ancestors that show it, and one that left the site or went to the trash is removed.
	private async Task<string> AddChangedPageAsync(Page page, bool versionChanged, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		// A row is handled by the listing of the rows, except for a change that only its version tells.
		var pageID = LocalNotionHelper.SanitizeObjectID(page.Id);
		if (!page.TryGetParent(out var parent))
			return null;
		if (climber.IsRoot(parent)) {
			if (!versionChanged || page.InTrash)
				return null;
			_changed.Add(pageID);
			AddNode(nodes, new PullNode(pageID, false, 1, page.LastEditedTime, true));
			await MarkLinkedDatabasesAsync(climber.RootDataSourceID, climber, nodes);
			return pageID;
		}

		// The chain that the repository held for the page, which is the new one unless the page moved.
		var held = Repository.Resources.TryGetPage(pageID, out _);
		var chain = page.InTrash ? null : await climber.ClimbAsync(parent);
		var oldChain = held && Repository.Objects.TryGet(pageID, out var stored) && stored.TryGetParent(out var oldParent)
			? await climber.ClimbAsync(oldParent)
			: null;
		if (chain is null && oldChain is null)
			return null;

		// A row of a child database joins, leaves or moves within the views of that database, which are read again.
		await MarkViewsOfDatabaseAsync(chain, climber, nodes);
		await MarkViewsOfDatabaseAsync(oldChain, climber, nodes);

		// A held page that moved out of the site, or went to the trash, is removed, and what showed it is rendered again.
		if (chain is null) {
			if (held) {
				Logger.Info($"Removing page '{pageID}', which is no longer part of the site");
				Repository.Resources.Delete(pageID, true);
				MarkShowedRemoved(oldChain);
			}
			AddChain(nodes, oldChain);
			return null;
		}
		if (versionChanged)
			_changed.Add(pageID);
		AddNode(nodes, new PullNode(pageID, false, chain.Count + 1, page.LastEditedTime, chain.Count == 0 || IsHeld(chain[0])));
		AddChain(nodes, chain);
		AddChain(nodes, oldChain);
		return pageID;
	}

	// A changed child database is pulled as an ancestor is, and one that left the site or went to the trash is removed.
	private async Task<string> AddChangedDatabaseAsync(Database database, bool versionChanged, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		// The database of the pull itself was compared before the changes were asked for. A change that its version alone tells is one of
		// its tabs, such as a new view or views in another order, so its views are read again.
		var databaseID = LocalNotionHelper.SanitizeObjectID(database.Id);
		if (climber.IsRoot(databaseID)) {
			if (!versionChanged || database.InTrash)
				return null;
			_viewsChanged.Add(databaseID);
			return databaseID;
		}
		if (!database.TryGetParent(out var parent))
			return null;

		// The chain that the repository held for the database, which is the new one unless the database moved.
		var held = Repository.Resources.TryGetDatabase(databaseID, out _);
		var chain = database.InTrash ? null : await climber.ClimbAsync(parent);
		var oldChain = held && Repository.Objects.TryGet(databaseID, out var stored) && stored.TryGetParent(out var oldParent)
			? await climber.ClimbAsync(oldParent)
			: null;
		if (chain is null && oldChain is null)
			return null;
		if (chain is null) {
			if (held) {
				Logger.Info($"Removing database '{databaseID}', which is no longer part of the site");
				Repository.Resources.Delete(databaseID, true);
				MarkShowedRemoved(oldChain);
			}
			AddChain(nodes, oldChain);
			return null;
		}
		if (versionChanged)
			_changed.Add(databaseID);
		AddNode(nodes, new PullNode(databaseID, true, chain.Count + 1, database.LastEditedTime, chain.Count == 0 || IsHeld(chain[0])));
		AddChain(nodes, chain);
		AddChain(nodes, oldChain);
		return databaseID;
	}

	// A child database whose schema or title changed is pulled as an ancestor is.
	private async Task<string> AddChangedDataSourceAsync(DataSource dataSource, bool versionChanged, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		// The nearest link of the chain is the database that shows the data source.
		if (!dataSource.TryGetParent(out var parent) || climber.IsRoot(parent))
			return null;
		var chain = await climber.ClimbAsync(parent);
		AddChain(nodes, chain);
		if (chain is not { Count: > 0 })
			return null;
		if (versionChanged)
			_changed.Add(chain[0].ID);

		// A linked database draws the rows with the properties of the data source that it shows.
		await MarkLinkedDatabasesAsync(dataSource.Id, climber, nodes);
		return chain[0].ID;
	}

	// Removes a held page or database that Notion no longer has, and has what showed it rendered again.
	private async Task RemoveAsync(string objectID, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		// A row is removed by the listing of the rows, and an object without a stored parent has nothing that shows it. The database of
		// the pull is never removed by a pull of what lies below it.
		var id = LocalNotionHelper.SanitizeObjectID(objectID);
		if (climber.IsRoot(id) || !Repository.Resources.TryGet(id, out var resource) || resource is not LocalNotionEditableResource)
			return;
		if (!Repository.Objects.TryGet(id, out var stored) || !stored.TryGetParent(out var oldParent) || climber.IsRoot(oldParent))
			return;
		var oldChain = await climber.ClimbAsync(oldParent);
		Logger.Info($"Removing '{resource.Title}' ({id}), which Notion no longer has");
		Repository.Resources.Delete(id, true);
		MarkShowedRemoved(oldChain);
		await MarkViewsOfDatabaseAsync(oldChain, climber, nodes);
		AddChain(nodes, oldChain);
	}

	// The page or database that showed a removed object lost it, so it is read again in full whatever its edit time.
	private void MarkShowedRemoved(IReadOnlyList<ChainLink> oldChain) {
		if (oldChain is { Count: > 0 })
			_changed.Add(oldChain[0].ID);
	}

	// The nearest link of a chain is what holds the object. When that is a database, the object is one of its rows and its views changed,
	// and so did the views of every linked database that shows those rows.
	private async Task MarkViewsOfDatabaseAsync(IReadOnlyList<ChainLink> chain, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		if (chain is not { Count: > 0 } || !chain[0].IsDatabase)
			return;
		_viewsChanged.Add(chain[0].ID);
		if (Repository.Resources.TryGetDatabase(chain[0].ID, out var holder))
			await MarkLinkedDatabasesAsync(holder.PrimaryDataSourceID, climber, nodes);
	}

	// The rows of a data source changed, so every linked database that shows them has its views read again, and it and the pages above
	// it are rendered again.
	private async Task MarkLinkedDatabasesAsync(string dataSourceID, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		if (string.IsNullOrWhiteSpace(dataSourceID) || !_linkedMarked.Add(LocalNotionHelper.SanitizeObjectID(dataSourceID)))
			return;
		foreach (var linked in Repository.Resources.OfType<LocalNotionDatabase>()
			.Where(linked => linked.IsLinked && LocalNotionHelper.SanitizeObjectID(linked.LinkedDataSourceID) == LocalNotionHelper.SanitizeObjectID(dataSourceID))
			.ToArray()) {
			_viewsChanged.Add(linked.ID);
			AddChain(nodes, await climber.ClimbFromDatabaseAsync(linked.ID));
		}
	}

	// The databases below the database of the pull that hold rows, which a linked database does not.
	private LocalNotionDatabase[] GetHeldDatabases(LocalNotionDatabase root)
		=> Repository.Resources.OfType<LocalNotionDatabase>()
			.Where(held => held.ID != root.ID && !string.IsNullOrWhiteSpace(held.PrimaryDataSourceID))
			.Where(held => Repository.Resources.GetAncestry(held).Any(ancestor => ancestor.ID == root.ID))
			.ToArray();

	// Lists the rows of a database that a page shows. A new, changed or moved-in row is pulled, a row that Notion no longer lists is
	// removed, and the database and the pages above it are rendered again when its rows or their order changed.
	private async Task AddChangedRowsAsync(LocalNotionDatabase held, ParentClimber climber, IDictionary<string, PullNode> nodes, CancellationToken cancellationToken) {
		// A database that is known to have changed is downloaded with its rows, which lists them. The way up to the database of the pull
		// is told by the repository without asking Notion.
		if (IsKnownChanged(held.ID))
			return;
		var chain = await climber.ClimbFromDatabaseAsync(held.ID);
		if (chain is null)
			return;
		Logger.Info($"Listing the rows of database '{held.Title}'");
		List<Page> rows;
		try {
			rows = await FetchDatabasePagesAsync(held.PrimaryDataSourceID, null, cancellationToken).ToListAsync(cancellationToken);
		} catch (V1.NotionApiException error) when (error.StatusCode == HttpStatusCode.NotFound) {
			// Notion refuses to list the rows of a database in the trash, and stamps neither the database nor its page when it goes there.
			// The database is removed with its rows, and the page that showed it is read again, which no longer names it.
			if (!await RemoveTrashedDatabaseAsync(held.ID, cancellationToken))
				throw;
			await MarkLinkedDatabasesAsync(held.PrimaryDataSourceID, climber, nodes);
			AddChain(nodes, chain);
			return;
		}
		var changed = false;
		foreach (var row in rows) {
			// A row held here that is as Notion has it stays as it is.
			var rowID = LocalNotionHelper.SanitizeObjectID(row.Id);
			if (Repository.Resources.TryGetPage(rowID, out var page) && (page.ParentResourceID == held.PrimaryDataSourceID || page.ParentResourceID == held.ID)
				&& page.LastEditedOn == row.LastEditedTime && !WasSyncedInEditMinute(page))
				continue;
			AddNode(nodes, new PullNode(rowID, false, chain.Count + 1, row.LastEditedTime, true));
			changed = true;
		}
		var listedRows = rows.Select(row => LocalNotionHelper.SanitizeObjectID(row.Id)).ToHashSet(StringComparer.Ordinal);
		foreach (var removedRow in Repository.Resources.GetChildren(held.ID)
			.Concat(Repository.Resources.GetChildren(held.PrimaryDataSourceID))
			.OfType<LocalNotionPage>()
			.Select(page => page.ID)
			.Distinct(StringComparer.Ordinal)
			.Where(id => !listedRows.Contains(id))
			.ToArray()) {
			Logger.Info($"Removing row '{removedRow}', which database '{held.Title}' no longer lists");
			Repository.Resources.Delete(removedRow, true);
			changed = true;
		}
		changed |= RecordDatabaseRows(held.ID, rows.Select(row => row.Id));

		// Dragging a row to another place changes neither the row nor the database, so the order of the first view is asked for.
		if (changed) {
			_viewsChanged.Add(held.ID);
			await MarkLinkedDatabasesAsync(held.PrimaryDataSourceID, climber, nodes);
		} else if (Notion.UsesPrivateApi || !await RefreshDatabaseViewsAsync(held.ID, false, cancellationToken, true)) {
			return;
		}
		AddChain(nodes, chain);
	}

	// Removes a database whose rows Notion refuses to list when it is in the trash or gone, and has the page that showed it read again.
	private async Task<bool> RemoveTrashedDatabaseAsync(string databaseID, CancellationToken cancellationToken) {
		Database notionDatabase = null;
		try {
			notionDatabase = await FetchDatabaseHeader(databaseID, cancellationToken);
			if (!notionDatabase.InTrash)
				return false;
		} catch (V1.NotionApiException error) when (error.StatusCode == HttpStatusCode.NotFound) {
			// A database that left the trash for good is no longer returned at all.
		}
		if (!RemoveTrashedDatabase(databaseID, notionDatabase, out var holderID))
			return false;
		_changed.Add(holderID);
		return true;
	}

	// Pulls a child database that is an ancestor of a change: all of it when it changed itself, else it is only rendered again, with its
	// views read again when one of them or one of its rows changed.
	private async Task<LocalNotionResource[]> PullDatabaseNodeAsync(PullNode node, DownloadOptions options, CancellationToken cancellationToken) {
		var notionDatabase = await FetchDatabaseHeader(node.ID, cancellationToken);

		// A database in the trash is removed with its rows. The page that showed it comes after it and is read again.
		if (notionDatabase.InTrash) {
			if (RemoveTrashedDatabase(node.ID, notionDatabase, out var holderID))
				_changed.Add(holderID);
			return [];
		}
		if (!IsKnownChanged(node.ID) && Repository.Resources.TryGetDatabase(node.ID, out var localDatabase)
			&& localDatabase.LastEditedOn == notionDatabase.LastEditedTime) {
			if (_viewsChanged.Contains(node.ID))
				await RefreshDatabaseViewsAsync(node.ID, true, cancellationToken);
			return [];
		}
		return await DownloadDatabaseAsync(node.ID, notionDatabase.LastEditedTime, DownloadOptions.WithoutRender(options), cancellationToken);
	}

	private void AddChain(IDictionary<string, PullNode> nodes, IReadOnlyList<ChainLink> chain) {
		// The chain runs from the nearest ancestor to the one below the database.
		if (chain is null)
			return;
		for (var i = 0; i < chain.Count; i++)
			AddNode(nodes, new PullNode(chain[i].ID, chain[i].IsDatabase, chain.Count - i, null, i == chain.Count - 1 || IsHeld(chain[i + 1])));
	}

	private static void AddNode(IDictionary<string, PullNode> nodes, PullNode node) {
		// An object reached twice keeps its greatest depth, and the edit time that the change or the listing gave.
		if (!nodes.TryGetValue(node.ID, out var existing)) {
			nodes[node.ID] = node;
			return;
		}
		nodes[node.ID] = existing with {
			Depth = Math.Max(existing.Depth, node.Depth),
			KnownLastEditTime = existing.KnownLastEditTime ?? node.KnownLastEditTime,
			ParentHeld = existing.ParentHeld || node.ParentHeld
		};
	}

	private bool IsHeld(ChainLink link) => Repository.Resources.Contains(link.ID);

	#region Inner Types

	/// <summary>A page or database between a changed object and the database, nearest first.</summary>
	private sealed record ChainLink(string ID, bool IsDatabase);

	/// <summary>A page or database to pull, with its depth below the database (a row is 1) and whether the one above it is held or is the database.</summary>
	private sealed record PullNode(string ID, bool IsDatabase, int Depth, DateTime? KnownLastEditTime, bool ParentHeld);

	/// <summary>
	/// Climbs from a Notion parent to the database through pages, blocks, data sources and databases. An object comes from the repository when it is
	/// held and from Notion otherwise, and each parent is climbed once in a pull.
	/// </summary>
	private sealed class ParentClimber {
		private readonly FastSyncOrchestrator _orchestrator;
		private readonly LocalNotionDatabase _root;
		private readonly CancellationToken _cancellationToken;
		private readonly Dictionary<string, IReadOnlyList<ChainLink>> _chains = new(StringComparer.Ordinal);
		private readonly HashSet<string> _climbing = new(StringComparer.Ordinal);
		private readonly Dictionary<string, string> _databasesByDataSource = new(StringComparer.Ordinal);
		private readonly Dictionary<string, IBlock> _retrievedBlocks = new(StringComparer.Ordinal);
		private readonly Dictionary<string, IObject> _fresh = new(StringComparer.Ordinal);

		public ParentClimber(FastSyncOrchestrator orchestrator, LocalNotionDatabase root, CancellationToken cancellationToken) {
			_orchestrator = orchestrator;
			_root = root;
			_cancellationToken = cancellationToken;
			foreach (var database in orchestrator.Repository.Resources.OfType<LocalNotionDatabase>()
				.Where(database => !string.IsNullOrWhiteSpace(database.PrimaryDataSourceID)))
				_databasesByDataSource[LocalNotionHelper.SanitizeObjectID(database.PrimaryDataSourceID)] = database.ID;
		}

		private ILocalNotionRepository Repository => _orchestrator.Repository;

		private INotionGateway Notion => _orchestrator.Notion;

		/// <summary>The data source of the database.</summary>
		public string RootDataSourceID => _root.PrimaryDataSourceID;

		/// <summary>The pages and databases from a database up to the database of the pull, that database first; null when it is outside.</summary>
		public Task<IReadOnlyList<ChainLink>> ClimbFromDatabaseAsync(string databaseID)
			=> ClimbAsync(ParentObject.ParentType.DatabaseId, databaseID);

		/// <summary>Whether a parent is the database or its data source.</summary>
		public bool IsRoot(ParentObject parent)
			=> parent.Type is ParentObject.ParentType.DatabaseId or ParentObject.ParentType.DatasourceId && IsRoot(parent.Id);

		/// <summary>Whether an identifier is the database's or its data source's.</summary>
		public bool IsRoot(string id)
			=> id is not null && (Same(id, _root.ID) || Same(id, _root.PrimaryDataSourceID));

		/// <summary>The pages and databases from a parent up to the database, nearest first; null when the parent is outside the database.</summary>
		public Task<IReadOnlyList<ChainLink>> ClimbAsync(ParentObject parent)
			=> parent is null || !parent.HasId ? Task.FromResult<IReadOnlyList<ChainLink>>(null) : ClimbAsync(parent.Type, parent.Id);

		/// <summary>Climbs through these objects, as Notion returned them now, instead of the ones that the repository holds.</summary>
		public void Remember(IEnumerable<IObject> objects) {
			foreach (var obj in objects)
				_fresh[LocalNotionHelper.SanitizeObjectID(obj.Id)] = obj;
		}

		/// <summary>Stores the blocks that the climbs read from Notion and that lie inside the database, so a new page below one finds its parent page.</summary>
		public void SaveRetrievedBlocks() {
			foreach (var (id, block) in _retrievedBlocks.ToArray()) {
				if (_chains.TryGetValue(id, out var chain) && chain is not null && !Repository.Objects.Contains(block.Id))
					Repository.Objects.Save(block);
			}
		}

		private async Task<IReadOnlyList<ChainLink>> ClimbAsync(ParentObject.ParentType type, string parentID) {
			if (type is ParentObject.ParentType.Workspace or ParentObject.ParentType.Unknown)
				return null;
			if (type is ParentObject.ParentType.DatabaseId or ParentObject.ParentType.DatasourceId && IsRoot(parentID))
				return [];
			var id = LocalNotionHelper.SanitizeObjectID(parentID);
			if (_chains.TryGetValue(id, out var known))
				return known;
			// A parent reached again while it is climbed is a loop, which no site has.
			if (!_climbing.Add(id))
				return null;
			try {
				var chain = await ClimbFromAsync(type, id);
				_chains[id] = chain;
				return chain;
			} finally {
				_climbing.Remove(id);
			}
		}

		private async Task<IReadOnlyList<ChainLink>> ClimbFromAsync(ParentObject.ParentType type, string id) {
			switch (type) {
				case ParentObject.ParentType.PageId: {
					var page = Known(id) ?? await Notion.Pages.FetchPageAsync(id, _cancellationToken);
					return Prepend(new ChainLink(id, false), page.TryGetParent(out var parent) ? await ClimbAsync(parent) : null);
				}
				case ParentObject.ParentType.DatabaseId: {
					var database = Known(id) ?? await Notion.Databases.FetchDatabaseAsync(id, _cancellationToken);
					return Prepend(new ChainLink(id, true), database.TryGetParent(out var parent) ? await ClimbAsync(parent) : null);
				}
				case ParentObject.ParentType.DatasourceId: {
					// A held data source stands for its database, and any other is climbed through the database that Notion names.
					if (_databasesByDataSource.TryGetValue(id, out var databaseID))
						return await ClimbAsync(ParentObject.ParentType.DatabaseId, databaseID);
					var dataSource = await Notion.DataSources.FetchDataSourceAsync(id, _cancellationToken);
					return dataSource.TryGetParent(out var parent) ? await ClimbAsync(parent) : null;
				}
				case ParentObject.ParentType.BlockId: {
					// A block is no resource: the climb goes on to the page or block that holds it.
					var block = Known(id);
					if (block is null) {
						var retrieved = await Notion.Pages.FetchBlockAsync(id, _cancellationToken);
						_retrievedBlocks[id] = retrieved;
						block = retrieved;
					}
					return block.TryGetParent(out var parent) ? await ClimbAsync(parent) : null;
				}
				default:
					return null;
			}
		}

		// An object as the changes returned it in this pull, else as the repository holds it, else null.
		private IObject Known(string id)
			=> _fresh.TryGetValue(id, out var fresh) ? fresh : Repository.Objects.TryGet(id, out var stored) ? stored : null;

		private static IReadOnlyList<ChainLink> Prepend(ChainLink link, IReadOnlyList<ChainLink> above)
			=> above is null ? null : new[] { link }.Concat(above).ToArray();

		private static bool Same(string left, string right)
			=> !string.IsNullOrWhiteSpace(right) && LocalNotionHelper.SanitizeObjectID(left) == LocalNotionHelper.SanitizeObjectID(right);
	}

	#endregion
}
