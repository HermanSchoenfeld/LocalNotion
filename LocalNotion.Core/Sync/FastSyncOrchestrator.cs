// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Notion.Client;

namespace LocalNotion.Core;

/// <summary>
/// Pulls only what changed in Notion since the last completed pull of a database. Every row of the database is listed, which finds changed, new,
/// moved and deleted rows. Pages and databases further down (child pages and the rows of child databases) are found by a Notion search for objects
/// edited since that pull, sorted newest first. Each one found is climbed through its Notion parents to the database; one outside it is ignored. The
/// changed objects are pulled first, then their ancestors, deepest first and each once, since an ancestor shows what lies below it.
/// </summary>
/// <remarks>
/// Notion stamps an edit to the minute, so the search goes back to the minute of the last pull, less <see cref="SearchMargin" /> for the delay of its
/// index. A pull with no record of the last one, a forced pull, or a change of the database itself pulls everything, as
/// <see cref="StandardSyncOrchestrator" /> does. A page that the API moved or deleted below a row keeps every edit time, so only such a pull finds it.
/// </remarks>
public class FastSyncOrchestrator : SyncOrchestratorBase {
	/// <summary>How far before the last pull the search starts, which covers the delay of Notion's search index and the clocks of the two sides.</summary>
	public static readonly TimeSpan SearchMargin = TimeSpan.FromMinutes(2);

	private bool _fast;

	public FastSyncOrchestrator(INotionClient notionClient, ILocalNotionRepository repository, IBookmarkBuilder bookmarkBuilder = null)
		: base(notionClient, repository, bookmarkBuilder) {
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
		}
	}

	/// <inheritdoc />
	protected override bool ShouldDownloadChild(string childID) => !_fast || !Repository.Resources.Contains(LocalNotionHelper.SanitizeObjectID(childID));

	private async Task<LocalNotionResource[]> PullChangesAsync(
		LocalNotionDatabase database, DateTime lastSync, DownloadOptions options, CancellationToken cancellationToken
	) {
		// One pull session and one batch of repository changes, like a full pull.
		using var pull = BeginPull();
		var downloads = new List<LocalNotionResource>();
		await using (Repository.Resources.EnterUpdateScope()) {
			var climber = new ParentClimber(this, database, cancellationToken);
			var nodes = new Dictionary<string, PullNode>(StringComparer.Ordinal);

			// The rows: a new, changed or moved-in row is pulled, and a row that Notion no longer lists is removed.
			Logger.Info($"Listing the rows of database '{database.Title}'");
			var rows = await FetchDatabasePagesAsync(database.PrimaryDataSourceID, null, cancellationToken).ToListAsync(cancellationToken);
			foreach (var row in rows) {
				var rowID = LocalNotionHelper.SanitizeObjectID(row.Id);
				if (IsChangedRow(rowID, row.LastEditedTime, climber))
					AddNode(nodes, new PullNode(rowID, false, 1, row.LastEditedTime, true));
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
			}

			// Everything edited below the rows since the last pull, with the ancestors that show it.
			var changedObjects = await SearchChangedAsync(lastSync, cancellationToken).ToListAsync(cancellationToken);
			climber.Remember(changedObjects.OfType<IObject>());
			foreach (var changed in changedObjects) {
				cancellationToken.ThrowIfCancellationRequested();
				await AddChangedAsync(changed, climber, nodes);
			}

			// Deepest first, so an ancestor is pulled after what lies below it.
			var rendered = new List<LocalNotionResource>();
			foreach (var node in nodes.Values.OrderByDescending(node => node.Depth).ToArray()) {
				cancellationToken.ThrowIfCancellationRequested();
				// A new object below another new one is pulled with it.
				if (!node.ParentHeld && !Repository.Resources.Contains(node.ID))
					continue;
				try {
					downloads.AddRange(node.IsDatabase
						? await PullDatabaseNodeAsync(node, options, cancellationToken)
						: await DownloadPageAsync(node.ID, node.KnownLastEditTime, DownloadOptions.WithoutRender(options), cancellationToken));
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

			// The ancestors are rendered again whether or not they changed, since what they show did.
			downloads.AddRange(rendered.Where(resource => !downloads.Any(download => download.ID == resource.ID)));
			if (options.Render)
				RenderDownloads(downloads, options, cancellationToken);
		}
		return downloads.ToArray();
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

	// The pages and data sources that Notion search finds edited since the minute of the last pull, less the margin, newest first.
	private async IAsyncEnumerable<ISearchResponseObject> SearchChangedAsync(DateTime lastSync, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken) {
		var utcLastSync = ToUtc(lastSync);
		var cutoff = new DateTime(utcLastSync.Year, utcLastSync.Month, utcLastSync.Day, utcLastSync.Hour, utcLastSync.Minute, 0, DateTimeKind.Utc) - SearchMargin;
		Logger.Info($"Searching Notion for objects edited since {cutoff:yyyy-MM-dd HH:mm} UTC");
		var request = new SearchRequest { Sort = new SearchSort { Direction = SearchDirection.Descending, Timestamp = "last_edited_time" } };
		await foreach (var result in NotionClient.Search.EnumerateAsync(request, cancellationToken)) {
			if (result is not IObject obj || obj.GetLastEditedDate() is not { } edited)
				continue;
			if (ToUtc(edited) < cutoff)
				yield break;
			yield return result;
		}
	}

	// Adds an object that search found, and the ancestors old and new that show it, to the objects to pull.
	private async Task AddChangedAsync(ISearchResponseObject changed, ParentClimber climber, IDictionary<string, PullNode> nodes) {
		switch (changed) {
			case Page page: {
				// A row is handled by the listing of the rows.
				var pageID = LocalNotionHelper.SanitizeObjectID(page.Id);
				if (!page.TryGetParent(out var parent) || climber.IsRoot(parent))
					return;
				var held = Repository.Resources.TryGetPage(pageID, out _);
				var chain = page.InTrash ? null : await climber.ClimbAsync(parent);
				// The chain that the repository held for the page, which is the new one unless the page moved.
				var oldChain = held && Repository.Objects.TryGet(pageID, out var stored) && stored.TryGetParent(out var oldParent)
					? await climber.ClimbAsync(oldParent)
					: null;
				if (chain is null && oldChain is null)
					return;
				if (chain is null) {
					// A held page that moved out of the site, or went to the trash, is removed, and what showed it is rendered again.
					if (held) {
						Logger.Info($"Removing page '{pageID}', which is no longer part of the site");
						Repository.Resources.Delete(pageID, true);
					}
					AddChain(nodes, oldChain);
					return;
				}
				AddNode(nodes, new PullNode(pageID, false, chain.Count + 1, page.LastEditedTime, chain.Count == 0 || IsHeld(chain[0])));
				AddChain(nodes, chain);
				AddChain(nodes, oldChain);
				break;
			}
			case DataSource dataSource: {
				// A child database whose schema or title changed is pulled as an ancestor is.
				if (!dataSource.TryGetParent(out var parent) || climber.IsRoot(parent))
					return;
				var chain = await climber.ClimbAsync(parent);
				AddChain(nodes, chain);
				break;
			}
		}
		climber.SaveRetrievedBlocks();
	}

	// Pulls a child database that is an ancestor of a change: all of it when it changed itself, else it is only rendered again.
	private async Task<LocalNotionResource[]> PullDatabaseNodeAsync(PullNode node, DownloadOptions options, CancellationToken cancellationToken) {
		var notionDatabase = await FetchDatabaseHeader(node.ID, cancellationToken);
		if (Repository.Resources.TryGetDatabase(node.ID, out var localDatabase) && localDatabase.LastEditedOn == notionDatabase.LastEditedTime)
			return [];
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
		// An object reached twice keeps its greatest depth, and the edit time that the search or the listing gave.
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

	private static DateTime ToUtc(DateTime time) => time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time.ToUniversalTime();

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
			foreach (var database in orchestrator.Repository.Resources.OfType<LocalNotionDatabase>().Where(database => !string.IsNullOrWhiteSpace(database.PrimaryDataSourceID)))
				_databasesByDataSource[LocalNotionHelper.SanitizeObjectID(database.PrimaryDataSourceID)] = database.ID;
		}

		private ILocalNotionRepository Repository => _orchestrator.Repository;

		private INotionClient NotionClient => _orchestrator.NotionClient;

		/// <summary>Whether a parent is the database or its data source.</summary>
		public bool IsRoot(ParentObject parent)
			=> parent.Type is ParentObject.ParentType.DatabaseId or ParentObject.ParentType.DatasourceId && IsRoot(parent.Id);

		/// <summary>Whether an identifier is the database's or its data source's.</summary>
		public bool IsRoot(string id)
			=> id is not null && (Same(id, _root.ID) || Same(id, _root.PrimaryDataSourceID));

		/// <summary>The pages and databases from a parent up to the database, nearest first; null when the parent is outside the database.</summary>
		public Task<IReadOnlyList<ChainLink>> ClimbAsync(ParentObject parent)
			=> parent is null || !parent.HasId ? Task.FromResult<IReadOnlyList<ChainLink>>(null) : ClimbAsync(parent.Type, parent.Id);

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

		private async Task<IReadOnlyList<ChainLink>> ClimbFromAsync(ParentObject.ParentType type, string id) {
			switch (type) {
				case ParentObject.ParentType.PageId: {
					var page = Known(id) ?? await NotionClient.Pages.RetrieveAsync(id, _cancellationToken);
					return Prepend(new ChainLink(id, false), page.TryGetParent(out var parent) ? await ClimbAsync(parent) : null);
				}
				case ParentObject.ParentType.DatabaseId: {
					var database = Known(id) ?? await NotionClient.Databases.RetrieveAsync(id, _cancellationToken);
					return Prepend(new ChainLink(id, true), database.TryGetParent(out var parent) ? await ClimbAsync(parent) : null);
				}
				case ParentObject.ParentType.DatasourceId: {
					// A held data source stands for its database, and any other is climbed through the database that Notion names.
					if (_databasesByDataSource.TryGetValue(id, out var databaseID))
						return await ClimbAsync(ParentObject.ParentType.DatabaseId, databaseID);
					var dataSource = await NotionClient.DataSources.RetrieveAsync(id, _cancellationToken);
					return dataSource.TryGetParent(out var parent) ? await ClimbAsync(parent) : null;
				}
				case ParentObject.ParentType.BlockId: {
					// A block is no resource: the climb goes on to the page or block that holds it.
					var block = Known(id);
					if (block is null) {
						var retrieved = await NotionClient.Blocks.RetrieveAsync(id, _cancellationToken);
						_retrievedBlocks[id] = retrieved;
						block = retrieved;
					}
					return block.TryGetParent(out var parent) ? await ClimbAsync(parent) : null;
				}
				default:
					return null;
			}
		}

		// An object as search returned it in this pull, else as the repository holds it, else null.
		private IObject Known(string id)
			=> _fresh.TryGetValue(id, out var fresh) ? fresh : Repository.Objects.TryGet(id, out var stored) ? stored : null;

		private static IReadOnlyList<ChainLink> Prepend(ChainLink link, IReadOnlyList<ChainLink> above)
			=> above is null ? null : new[] { link }.Concat(above).ToArray();

		private static bool Same(string left, string right)
			=> !string.IsNullOrWhiteSpace(right) && LocalNotionHelper.SanitizeObjectID(left) == LocalNotionHelper.SanitizeObjectID(right);
	}

}
