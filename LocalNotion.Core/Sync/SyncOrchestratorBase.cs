// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

#pragma warning disable CS8618

using System.Text;
using System.Xml.Schema;
using Newtonsoft.Json.Linq;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using Sphere10.Framework.Application;

namespace LocalNotion.Core;

/// <summary>
/// Brings pages and databases of a repository up to date with Notion: downloads their objects, files and child pages, and renders what was downloaded.
/// Which rows and child pages a pull visits is decided by the subclass: <see cref="StandardSyncOrchestrator" /> visits all of them,
/// <see cref="FastSyncOrchestrator" /> only what changed since the last pull of the database.
/// </summary>
/// <remarks>Everything is read from Notion through an <see cref="INotionGateway" />, so a pull names neither of Notion's APIs.</remarks>
public abstract class SyncOrchestratorBase {
	/// <summary>The longest name that the file of an external download keeps from its address.</summary>
	public const int MaximumExternalFileNameLength = 80;

	// The extension of the content types that a page shows or links, for an external download whose address has none.
	private static readonly Dictionary<string, string> _externalFileExtensions = new(StringComparer.Ordinal) {
		["image/png"] = ".png",
		["image/jpeg"] = ".jpg",
		["image/gif"] = ".gif",
		["image/webp"] = ".webp",
		["image/avif"] = ".avif",
		["image/bmp"] = ".bmp",
		["image/svg+xml"] = ".svg",
		["image/x-icon"] = ".ico",
		["image/vnd.microsoft.icon"] = ".ico",
		["application/pdf"] = ".pdf",
		["video/mp4"] = ".mp4",
		["video/webm"] = ".webm",
		["audio/mpeg"] = ".mp3"
	};

	private readonly IBookmarkBuilder _bookmarkBuilder;
	private readonly List<PullFailure> _failures = new();
	private Dictionary<string, LocalNotionBookmark> _pullBookmarks;
	private readonly List<string> _unheldSources = new();
	private readonly HashSet<string> _adopting = new(StringComparer.Ordinal);
	private int _databaseDepth;
	private int _downloadDepth;

	protected SyncOrchestratorBase(INotionGateway notion, ILocalNotionRepository repository, IBookmarkBuilder bookmarkBuilder = null) {
		Guard.ArgumentNotNull(notion, nameof(notion));
		Guard.ArgumentNotNull(repository, nameof(repository));
		Notion = notion;
		Repository = repository;
		Logger = Repository.Logger ?? new NoOpLogger();
		_bookmarkBuilder = bookmarkBuilder ?? new WebBookmarkBuilder();
	}

	/// <summary>What could not be downloaded or rendered so far, in the order it failed.</summary>
	public PullFailure[] Failures => _failures.ToArray();

	protected ILogger Logger { get; }

	/// <summary>Reads pages, databases and data sources from Notion, and finds what changed there.</summary>
	protected INotionGateway Notion { get; }

	protected ILocalNotionRepository Repository { get; }

	/// <summary>Shares fetched bookmark metadata across the sequential roots of one pull; disposal discards it.</summary>
	public ActionScope BeginPull() {
		if (_pullBookmarks != null)
			return new ActionScope(() => { });
		_pullBookmarks = new Dictionary<string, LocalNotionBookmark>(StringComparer.Ordinal);
		return new ActionScope(() => _pullBookmarks = null);
	}

	/// <summary>
	/// Spans a download together with every download that it starts beneath it. What concerns the whole of them, such as the addresses
	/// that pages take from what holds them, is done once, by the outermost.
	/// </summary>
	protected ActionScope EnterDownload() {
		_downloadDepth++;
		return new ActionScope(() => _downloadDepth--);
	}

	/// <summary>Logs something that could not be downloaded or rendered, and adds it to <see cref="Failures" />.</summary>
	/// <param name="description">What failed, as a sentence.</param>
	/// <param name="error">Why it failed.</param>
	public void ReportFailure(string description, Exception error) {
		// The description comes before the error it belongs to.
		Logger.Error(description);
		Logger.Exception(error);
		_failures.Add(new PullFailure(description, error));
	}

	/// <summary>
	/// Downloads and renders pages from a CMSDatabase Database.
	/// </summary>
	/// <param name="databaseID">Notion ID of database to download</param>
	/// <param name="knownNotionLastEditTime">
	/// The last edited time of database as currently on notion. Only specify IF KNOWN and leave null otherwise. This can help speed-up sync in many items
	/// scenarios.
	/// </param>
	/// <param name="options">The options for downloading database.</param>
	/// <param name="cancellationToken">Task cancellation token</param>
	/// <returns>All updated resources. Will be empty if nothing was synced.</returns>
	public async Task<LocalNotionResource[]> DownloadDatabaseAsync(
		string databaseID, DateTime? knownNotionLastEditTime = null, DownloadOptions options = null, CancellationToken cancellationToken = default
	) {
		// The pull of a database that a page holds is part of the pull of that page, so only the outermost pull records the time of the database's sync.
		Guard.ArgumentNotNull(databaseID, nameof(databaseID));
		options ??= DownloadOptions.Default;
		databaseID = LocalNotionHelper.SanitizeObjectID(databaseID);
		var outermost = _databaseDepth == 0;
		_databaseDepth++;
		try {
			if (!outermost)
				return await DownloadDatabaseContentAsync(databaseID, knownNotionLastEditTime, options, cancellationToken);

			// A pull that failed in part may have missed changes, so the next pull starts from the last one that completed.
			var startedOn = DateTime.UtcNow;
			var failuresBefore = _failures.Count;
			var downloads = await PullDatabaseAsync(databaseID, knownNotionLastEditTime, options, cancellationToken);
			if (_failures.Count == failuresBefore && Repository.Resources.TryGetDatabase(databaseID, out _))
				Repository.RecordDatabaseSync(databaseID, startedOn);
			return downloads;
		} finally {
			_databaseDepth--;
		}
	}

	/// <summary>
	/// Brings a page of the repository up to date with Notion, together with its files, child pages and child databases, and renders what was
	/// downloaded when the options ask for that.
	/// </summary>
	/// <param name="pageID">The Notion ID of the page.</param>
	/// <param name="knownNotionLastEditTime">When the page was last edited in Notion, if the caller already knows it.</param>
	/// <param name="options">The options of the download.</param>
	/// <param name="cancellationToken">Cancels the download.</param>
	/// <returns>The resources that were downloaded or have to be rendered again.</returns>
	public Task<LocalNotionResource[]> DownloadPageAsync(
		string pageID, DateTime? knownNotionLastEditTime = null, DownloadOptions options = null, CancellationToken cancellationToken = default
	) => DownloadPageContentAsync(pageID, knownNotionLastEditTime, options, cancellationToken);

	/// <summary>Pulls a database that no page pull spans, which the subclass does in full or only where it changed.</summary>
	protected abstract Task<LocalNotionResource[]> PullDatabaseAsync(
		string databaseID, DateTime? knownNotionLastEditTime, DownloadOptions options, CancellationToken cancellationToken
	);

	/// <summary>Whether the pull of a page goes on to a child page or child database that the page holds.</summary>
	/// <param name="childID">The Notion ID of the child page or child database.</param>
	protected abstract bool ShouldDownloadChild(string childID);

	/// <summary>
	/// Whether a page or database is known to have changed in Notion, whatever its edit time says. Notion stamps an edit to the minute, so a
	/// subclass that learns of a change another way has the object downloaded in full although its edit time is the one the repository holds.
	/// </summary>
	/// <param name="objectID">The ID of the page or database, as the repository writes it.</param>
	protected virtual bool IsKnownChanged(string objectID) => false;

	/// <summary>
	/// Downloads a database's header and all of its rows, removes the rows that Notion no longer holds, and renders what was downloaded when the
	/// options ask for that.
	/// </summary>
	protected async Task<LocalNotionResource[]> DownloadDatabaseContentAsync(
		string databaseID, DateTime? knownNotionLastEditTime, DownloadOptions options, CancellationToken cancellationToken
	) {
		// A download that no pull session spans is a pull session of its own, and everything it changes in the repository is one batch.
		using var pull = BeginPull();
		using var download = EnterDownload();
		string datasourceID = null;
		var downloadedResources = new List<LocalNotionResource>();
		var processedPages = new List<Page>();
		await using (Repository.Resources.EnterUpdateScope()) {
			// Track the database objects
			Database notionDatabase = null;
			DataSource notionPrimaryDataSource = null;
			IList<Page> notionChildPages = null;
			var needHeader = false;

			// Nested method used to fetch notion page (if required, the logic herein
			// tries to avoid calling this)
			async Task FetchNotionDatabase() {
				Logger.Info($"Fetching database header: {databaseID}");
				notionDatabase = await FetchDatabaseHeader(databaseID, cancellationToken);
				datasourceID = notionDatabase.DataSources.FirstOrDefault()?.DataSourceId;
				if (datasourceID is not null) {
					Logger.Info($"Fetching datasource header: {datasourceID}");
					notionPrimaryDataSource = await FetchDatasourceHeader(datasourceID, cancellationToken);
				} else {
					Logger.Info($"No datasource identified");
				}
			
				//if (notionDatabase.Id == Repository.CMSDataSourceID)
				//	Repository.IdentifyPrimaryDataSourceID( notionDatabase.DataSources.FirstOrDefault()?.DataSourceId);
				knownNotionLastEditTime = notionDatabase.LastEditedTime;
				needHeader = false;
			}

			// Fetch page, we need to know last edit tie on notion
			if (knownNotionLastEditTime == null)
				await FetchNotionDatabase();

			// A database that a page showed and that is in the trash is removed with its rows, and nothing of it is pulled. The stored blocks
			// of an unchanged page can name it for a while yet, so one that was removed before is passed over as well
			if (notionDatabase is { InTrash: true } && (RemoveTrashedDatabase(databaseID, notionDatabase, out _) || !Repository.Resources.Contains(databaseID))) {
				Logger.Info($"Database '{databaseID}' is in the trash and is not pulled");
				return [];
			}

			// Compare the database that the repository holds with the edit time that Notion reports, to decide whether to download it.
			var containsDatabase = Repository.Resources.TryGetDatabase(databaseID, out var localDatabase);
			// Only adopt the locally recorded data source: a registry entry written without one must
			// not clobber an id we just resolved from Notion, or the row query below runs with null.
			if (containsDatabase && !string.IsNullOrWhiteSpace(localDatabase.PrimaryDataSourceID))
				datasourceID = localDatabase.PrimaryDataSourceID;
			else if (containsDatabase && localDatabase.IsLinked)
				datasourceID = localDatabase.LinkedDataSourceID;
			var databaseDifferent = containsDatabase && localDatabase.LastEditedOn != knownNotionLastEditTime;
			var wasPrematurelySynced = containsDatabase && !databaseDifferent && knownNotionLastEditTime.HasValue
				&& WasSyncedInEditMinute(localDatabase);
			// A linked database whose data source no database holds any more finds out again whose rows it shows, and so does one that takes them.
			var lostHolder = containsDatabase && localDatabase.IsLinked && !TryGetHolder(localDatabase.LinkedDataSourceID, databaseID, out _);
			var shouldDownload = !containsDatabase || databaseDifferent || options.ForceRefresh || wasPrematurelySynced || IsKnownChanged(databaseID)
				|| lostHolder || _adopting.Contains(databaseID);
			var lastKnownParent = localDatabase?.ParentResourceID;
			needHeader = shouldDownload || !containsDatabase;

			// If we need the dataosourceid, fetch it
			if (needHeader)
				await FetchNotionDatabase();

			// Fetch child page headers (always needed). The data source id may still be unknown here
			// when the database was already local and its registry entry carries none, so resolve it
			// from Notion before querying rather than passing null into the request.
			if (string.IsNullOrWhiteSpace(datasourceID))
				await FetchNotionDatabase();

			// A linked database shows the rows of a data source that another database holds. Those rows are pulled with that database and
			// stay with it, so a linked database has its views read and nothing else. Where no database holds them, the outermost download
			// has this one take them once everything else was pulled, since the database that holds them may be pulled after this one.
			var unheld = false;
			var linked = shouldDownload ? IsLinkedDatabase(databaseID, notionPrimaryDataSource, out unheld) : containsDatabase && localDatabase.IsLinked;

			// Row pages retain native data-source parents. Reconcile only the queried source and
			// legacy database parents; this operation cannot establish deletions in sibling sources.
			var preDownloadLocalRows = linked || string.IsNullOrWhiteSpace(datasourceID)
				? Array.Empty<LocalNotionPage>()
				: Repository.Resources.GetChildren(databaseID)
					.Concat(Repository.Resources.GetChildren(datasourceID))
					.OfType<LocalNotionPage>()
					.DistinctBy(resource => resource.ID)
					.ToArray();

			// The rows that the data source holds in Notion now.
			if (linked) {
				Logger.Info($"Database '{databaseID}' is a linked database, whose rows are pulled with the database that holds them");
				notionChildPages = new List<Page>();
			} else if (!string.IsNullOrWhiteSpace(datasourceID)) {
				notionChildPages = await FetchDatabasePagesAsync(datasourceID, null, cancellationToken).ToListAsync(cancellationToken);
			} else {
				Logger.Warning($"Database '{databaseID}' exposes no data source - skipping its rows.");
				notionChildPages = new List<Page>();
			}

			// Replace the database that the repository holds with the one that Notion holds.
			if (shouldDownload) {
				// fetch database/datasource if not already
				if (needHeader)
					await FetchNotionDatabase();

				// A database without a data source is skipped.
				if (datasourceID != null) {
					// Remove local database (if applicable)				
					if (containsDatabase)  
						Repository.Resources.Delete(databaseID, false);  // dangling child resources removed when fetching rows below

					// The database that Notion made the data source in holds its rows from now on, whichever database held them before
					if (!linked)
						ReleaseDataSource(datasourceID, databaseID);

					// Hydrate the fetched database from notion
					localDatabase = LocalNotionHelper.ParseDatabase(notionDatabase, notionPrimaryDataSource);

					// A linked database names the data source that it shows, and takes its name when it was given none of its own
					if (linked) {
						localDatabase.LinkedDataSourceID = datasourceID;
						localDatabase.PrimaryDataSourceID = null;
					}
					if (notionPrimaryDataSource?.Parent is DatabaseParent { DatabaseId: { Length: > 0 } madeIn } && !SameID(madeIn, databaseID) &&
						notionDatabase.GetTextTitle().ToNullWhenWhitespace() is null or Constants.DefaultResourceTitle) {
						localDatabase.Title = notionPrimaryDataSource.Title.ToPlainText().ToValueWhenNullOrWhitespace(localDatabase.Title);
						localDatabase.Name = LocalNotionHelper.CalculatePageName(notionDatabase.Id, localDatabase.Title);
					}

					// Ensure page name is unique (resolve conflicts)
					localDatabase.Name = CalculateUniqueResourceName(localDatabase.Name);

					// Fetch page graph from notion
					Logger.Info($"Fetching database graph for '{notionDatabase.GetTextTitle()}' ({notionDatabase.Id})");

					// Determine the parent page. Its parent, if it has one, will be in the Repository at this point. The database itself is saved
					// only below, so the climb starts from the one fetched: a new database is not stored yet and would otherwise have no parent.
					localDatabase.ParentResourceID = CalculateResourceParent(localDatabase.ID, new Dictionary<string, IObject> { [localDatabase.ID] = notionDatabase });

					// Save notion objects
					if (Repository.Objects.Contains(notionDatabase.Id))
						Repository.Objects.Delete(notionDatabase.Id);
					Repository.Objects.Save(notionDatabase);

					// Save the page graph (json file describing the object graph)
					var databaseGraph = new NotionObjectGraph {
						ObjectID = databaseID,
						Children = notionChildPages.Select(x => new NotionObjectGraph { ObjectID = x.Id }).Reverse().ToArray()
					};

					// Determine feature image
					localDatabase.FeatureImageID = LocalNotionHelper.CalculateFeatureImageID(localDatabase, notionDatabase, databaseGraph);

					// Store the graph in the repository.
					Repository.Graphs.Save(databaseGraph);

					// Save local notion page resource 
					Repository.Resources.Create(localDatabase);

					// Track this resource for rendering below
					downloadedResources.Add(localDatabase);

					// In order to support cyclic references between parent -> child pages in the case where
					// no object-id folders are used, we generate blank stub at download time. This is because trying to predict
					// the render as ILinkGenerator's do is unreliable due to potential for conflicting filenames.
					// Search for 646870E8-FEDC-45F0-9CF5-B8945C4A2F9E in source code for code support relating to this
					// issue.
					if (!Repository.Paths.UsesObjectIDSubFolders(LocalNotionResourceType.Database))
						Repository.Resources.ImportBlankRender(notionDatabase.Id, options.RenderType);

					// The cover and the icon become links to the files that are downloaded for them.
					var linkGenerator = LinkGeneratorFactory.Create(Repository);
					// Download cover
					if (localDatabase.Cover != null && ShouldDownloadFile(localDatabase.Cover)) {
						// Cover is a Notion file
						var file = await DownloadFileAsync(localDatabase.Cover, notionDatabase.Id, options.ForceRefresh, cancellationToken);
						if (file != null) {
							localDatabase.Cover = linkGenerator.Generate(localDatabase, file.ID, RenderType.File, out _);
							// update notion object with url (this is a component object and saved with page)
							notionDatabase.Cover.SetUrl(LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File));

							// track new file
							downloadedResources.Add(file);
						}
					}

					// Download thumbnail
					if (localDatabase.Thumbnail.Type == ThumbnailType.Image && ShouldDownloadFile(localDatabase.Thumbnail.Data)) {
						// Thumbnail is a Notion file
						var file = await DownloadFileAsync(localDatabase.Thumbnail.Data, notionDatabase.Id, options.ForceRefresh, cancellationToken);
						if (file != null) {
							localDatabase.Thumbnail.Data = linkGenerator.Generate(localDatabase, file.ID, RenderType.File, out _);
							// update notion object with url (this is a component object and saved with page)
							// update the locally stored NotionObject with local url
							notionDatabase.Icon.SetUrl(LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File));

							// track new file
							downloadedResources.Add(file);
						}
					}
				} else {
					Logger.Info($"Database had no datasources, skipped");
				}
			}

			// When each held row was last downloaded, which afterwards tells a row that was downloaded again from one that was only looked at.
			var rowSyncTimes = preDownloadLocalRows.ToDictionary(row => row.ID, row => row.LastSyncedOn);

			// Fetch updated database pages
			var postDownloadRows = new List<Page>();
			// Download
			foreach (var page in notionChildPages) {
				cancellationToken.ThrowIfCancellationRequested();
				try {
					postDownloadRows.Add(page);
					// rendering deferred to below
					var downloads = await DownloadPageAsync(page.Id, page.LastEditedTime, DownloadOptions.WithoutRender(options), cancellationToken: cancellationToken);
					downloadedResources.AddRange(downloads);
					processedPages.Add(page);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					ReportFailure($"Failed to process page '{page.Id}'.", error);
					if (!options.FaultTolerant)
						throw;
				}
			}

			// Locally delete rows that were removed in Notion
			var removedRows = preDownloadLocalRows.Select(x => x.ID).Except(postDownloadRows.Select(x => x.Id)).ToArray();
			foreach (var oldResource in removedRows)
				Repository.Resources.Delete(oldResource, true);

			// Notion tells nothing about a view with the database or with its rows. The views, and the pages each shows, are read again
			// when the database was downloaded and when a row was added, changed or removed, and once for a database pulled before
			// views were recorded. A database that was not downloaded but whose views were read is drawn again with them.
			var rowsChanged = removedRows.Length > 0 || postDownloadRows.Any(
				row => !rowSyncTimes.TryGetValue(row.Id, out var syncedOn) || !Repository.Resources.TryGetPage(row.Id, out var held) || held.LastSyncedOn != syncedOn
			);
			// A linked database cannot tell whether the rows that it shows changed, so its views are read with every pull of it.
			var rowsRecorded = !shouldDownload && !linked && RecordDatabaseRows(databaseID, notionChildPages.Select(row => row.Id));
			var viewsRecorded = await RefreshDatabaseViewsAsync(databaseID, shouldDownload || rowsChanged || linked, cancellationToken, true);
			if ((viewsRecorded || rowsRecorded) && !shouldDownload && Repository.Resources.TryGetDatabase(databaseID, out var redrawnDatabase))
				downloadedResources.Add(redrawnDatabase);
			if (unheld)
				_unheldSources.Add(databaseID);

			// What concerns everything that was pulled is done once it all was
			await CompleteDownloadAsync(downloadedResources, options, cancellationToken);

			// Render
			if (options.Render)
				RenderDownloads(downloadedResources, options, cancellationToken);
			return downloadedResources.ToArray();
		}
	}

	/// <summary>
	/// Reads the views of a database, with the pages each shows, and records them on the database object that the repository holds.
	/// Views are an addition to a database: one whose views cannot be read keeps the views recorded before and the pull goes on.
	/// </summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <remarks>
	/// The rows of the database then take their <see cref="LocalNotionPage.Sequence" /> from the first view. Dragging a row to another
	/// place changes neither the row nor the database, so a caller that has no other way of telling asks for the order of the first
	/// view to be read again with <paramref name="orderMayHaveChanged" />.
	/// </remarks>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="changed">Whether the database or its rows changed. Otherwise the views are read only when none were ever recorded.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <param name="orderMayHaveChanged">Whether the pages of the first view are read again when the views themselves are not.</param>
	/// <returns>Whether views, or the order of the first of them, were read and recorded.</returns>
	protected async Task<bool> RefreshDatabaseViewsAsync(string databaseID, bool changed, CancellationToken cancellationToken, bool orderMayHaveChanged = false) {
		// The views are recorded on the database object. A database that the repository does not hold has nowhere to record them.
		if (!Repository.Objects.TryGet(databaseID, out var stored) || stored is not Database database)
			return false;
		if (!changed && database.Views != null) {
			// Only the order of the first view is asked for again, which is one query.
			var reordered = orderMayHaveChanged && await RefreshFirstViewOrderAsync(database, cancellationToken);
			if (reordered) {
				Repository.Objects.Delete(databaseID);
				Repository.Objects.Save(database);
			}

			// A row pulled since the views were read has no place yet, so the rows take their places either way.
			ApplyRowSequences(database);
			return reordered;
		}

		// Read the views, then the pages of each. A dashboard shows other views and has no pages of its own.
		try {
			Logger.Info($"Fetching database views: {databaseID}");
			var views = await Notion.Views.FetchViewsAsync(databaseID, cancellationToken);
			foreach (var view in views.Where(view => !string.IsNullOrWhiteSpace(view.DataSourceId))) {
				cancellationToken.ThrowIfCancellationRequested();
				view.Rows = await FetchViewRowsOrNullAsync(view, cancellationToken);
			}
			database.Views = views;
		} catch (OperationCanceledException) {
			throw;
		} catch (Exception error) {
			// Without views the database is drawn as its plain table. Nothing is recorded, so the next pull asks again.
			Logger.Warning($"Unable to read the views of database '{databaseID}' - continuing without them. {error.ToDisplayString()}");
			return false;
		}

		// Record the database with its views, and give its rows their places in the first of them.
		Repository.Objects.Delete(databaseID);
		Repository.Objects.Save(database);
		ApplyRowSequences(database);
		return true;
	}

	/// <summary>The view whose order is the order of the rows of a database: its first tab that shows a data source.</summary>
	/// <param name="database">The database with the views recorded for it.</param>
	/// <returns>The view, or null when the database has no such view.</returns>
	public static View FirstRowView(Database database)
		=> database?.Views?.FirstOrDefault(view => !string.IsNullOrWhiteSpace(view.DataSourceId) && string.IsNullOrWhiteSpace(view.DashboardViewId));

	// Reads the pages of the first view again and records them on the view. Whether their order or number differs from what was recorded.
	private async Task<bool> RefreshFirstViewOrderAsync(Database database, CancellationToken cancellationToken) {
		if (FirstRowView(database) is not { } first)
			return false;
		var rows = await FetchViewRowsOrNullAsync(first, cancellationToken);
		if (rows is null || (first.Rows != null && rows.SequenceEqual(first.Rows, StringComparer.OrdinalIgnoreCase)))
			return false;
		Logger.Info($"The rows of database '{database.Id}' changed places in its first view '{first.Name}'");
		first.Rows = rows;
		return true;
	}

	/// <summary>
	/// Gives each row of a database that the repository holds its place in the first view of the database, counted from one. A row
	/// that the view leaves out has no place. Nothing changes while the pages of the view are not known.
	/// </summary>
	/// <param name="database">The database with the views recorded for it.</param>
	protected void ApplyRowSequences(Database database) {
		if (FirstRowView(database)?.Rows is not { } ordered)
			return;

		// A linked database shows rows in an order of its own, and they keep the places that the database which holds them gives.
		if (Repository.Resources.TryGetDatabase(database.Id, out var shown) && shown.IsLinked)
			return;
		var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (var row in ordered)
			places.TryAdd(LocalNotionHelper.SanitizeObjectID(row), places.Count + 1);

		// The rows sit under the database, or under its data sources.
		var sources = database.DataSources.ToEmptyIfNull().Select(source => source.DataSourceId);
		if (Repository.Resources.TryGetDatabase(database.Id, out var held))
			sources = sources.Append(held.PrimaryDataSourceID);
		var rows = Repository.Resources.GetChildren(database.Id)
			.Concat(sources.Where(source => !string.IsNullOrWhiteSpace(source)).Distinct().SelectMany(source => Repository.Resources.GetChildren(source)))
			.OfType<LocalNotionPage>()
			.DistinctBy(row => row.ID)
			.ToArray();
		foreach (var row in rows) {
			int? place = places.TryGetValue(row.ID, out var found) ? found : null;
			if (row.Sequence == place)
				continue;

			// Keep repository change notifications detached from the stored instance.
			var moved = Tools.Object.Clone(row);
			moved.Sequence = place;
			Repository.Resources.Update(moved);
		}
	}

	// The website properties that a page takes from the page that holds it, or from the page that shows the database whose row it is. Two pages
	// of one name in one place would have one address, so the second of them has the end of its ID added to its own.
	private CMSProperties InheritCMSProperties(LocalNotionPage page) {
		var properties = CMSHelper.InheritCMSProperties(Repository, page);
		if (properties?.CustomSlug != null && Repository.Resources.GetChildren(page.ParentResourceID).OfType<LocalNotionPage>().Any(other =>
			!string.Equals(other.ID, page.ID, StringComparison.OrdinalIgnoreCase) &&
			string.Equals(other.CMSProperties?.CustomSlug, properties.CustomSlug, StringComparison.OrdinalIgnoreCase)))
			properties.CustomSlug += "-" + page.ID[^6..];
		return properties;
	}

	/// <summary>
	/// Finishes the outermost download once everything beneath it was pulled: a linked database whose data source no database holds takes its
	/// rows, and the pages whose address changed with the name of what holds them are rendered with the rest. A download beneath another
	/// leaves this to the outermost.
	/// </summary>
	/// <param name="downloads">What the download renders.</param>
	/// <param name="options">The options of the download.</param>
	/// <param name="cancellationToken">Cancels the download.</param>
	protected async Task CompleteDownloadAsync(List<LocalNotionResource> downloads, DownloadOptions options, CancellationToken cancellationToken) {
		if (_downloadDepth != 1)
			return;

		// A database that takes rows can show a linked database in turn, so the list is worked off until it is empty.
		while (_unheldSources.Count > 0) {
			cancellationToken.ThrowIfCancellationRequested();
			var databaseID = _unheldSources[0];
			_unheldSources.RemoveAt(0);
			if (!Repository.Resources.TryGetDatabase(databaseID, out var linked) || !linked.IsLinked || TryGetHolder(linked.LinkedDataSourceID, databaseID, out _))
				continue;
			Logger.Info($"No database of the repository holds the rows that '{linked.Title}' shows, so it takes them");
			_adopting.Add(databaseID);
			try {
				downloads.AddRange(await DownloadDatabaseContentAsync(databaseID, null, DownloadOptions.WithoutRender(options), cancellationToken));
			} finally {
				_adopting.Remove(databaseID);
			}
		}
		AddMovedPages(downloads);
	}

	/// <summary>
	/// Removes a database that a page showed and that went to the trash, with its rows. Notion stamps neither the database nor its page
	/// then, takes the database off the blocks of the page and refuses to list its rows, so the trash flag is the only sign. The stored
	/// database keeps the flag, which leaves it undrawn on a page whose stored blocks still name it. The database of the website and a
	/// database that no held page shows are never removed this way.
	/// </summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="notionDatabase">The database as Notion returned it, or null when Notion no longer returns it.</param>
	/// <param name="holderID">The ID of the page that showed the database.</param>
	/// <returns>Whether the database was removed.</returns>
	protected bool RemoveTrashedDatabase(string databaseID, Database notionDatabase, out string holderID) {
		holderID = null;
		databaseID = LocalNotionHelper.SanitizeObjectID(databaseID);
		if (!Repository.Resources.TryGetDatabase(databaseID, out var held) || SameID(databaseID, Repository.CMSDatabaseID) ||
			string.IsNullOrWhiteSpace(held.ParentResourceID) || !Repository.Resources.TryGetPage(held.ParentResourceID, out _))
			return false;
		holderID = held.ParentResourceID;
		Logger.Info($"Removing database '{held.Title}' ({databaseID}), which is in the trash");
		if (notionDatabase is null && Repository.Objects.TryGet(databaseID, out var stored) && stored is Database storedDatabase) {
			storedDatabase.InTrash = true;
			notionDatabase = storedDatabase;
		}
		if (notionDatabase is not null)
			Repository.Objects.Save(notionDatabase);
		Repository.Resources.Delete(databaseID, true);
		return true;
	}

	// Whether a database shows the rows of a data source that another database holds. Notion makes a data source in one database, and a
	// linked database is another database that shows it.
	private bool IsLinkedDatabase(string databaseID, DataSource dataSource, out bool unheld) {
		// The database that Notion made the data source in holds its rows.
		unheld = false;
		if (dataSource?.Parent is not DatabaseParent { DatabaseId: { Length: > 0 } madeIn } || SameID(madeIn, databaseID))
			return false;

		// Another database of the repository holds them: the one Notion made the data source in, or one that took them.
		if (TryGetHolder(dataSource.Id, databaseID, out _))
			return true;

		// This database holds them itself, because it took them in an earlier pull or takes them now.
		if (_adopting.Contains(databaseID) || Repository.Resources.TryGetDatabase(databaseID, out var held) && SameID(held.PrimaryDataSourceID, dataSource.Id))
			return false;

		// No database holds them. The rows of a data source in the trash cannot be listed, so nothing takes those.
		unheld = !dataSource.InTrash;
		return true;
	}

	// Finds the database of the repository that holds the rows of a data source, other than the given one.
	private bool TryGetHolder(string dataSourceID, string exceptDatabaseID, out LocalNotionDatabase holder) {
		holder = !string.IsNullOrWhiteSpace(dataSourceID) && Repository.Resources.TryGet(dataSourceID, out var resource) ? resource as LocalNotionDatabase : null;
		if (holder != null && SameID(holder.ID, exceptDatabaseID))
			holder = null;
		return holder != null;
	}

	// Has every database but the given one that holds the rows of a data source show them as a linked database instead.
	private void ReleaseDataSource(string dataSourceID, string exceptDatabaseID) {
		foreach (var other in Repository.Resources.OfType<LocalNotionDatabase>()
			.Where(other => !SameID(other.ID, exceptDatabaseID) && SameID(other.PrimaryDataSourceID, dataSourceID)).ToArray()) {
			// Keep repository change notifications detached from the stored instance.
			Logger.Info($"Database '{other.Title}' ({other.ID}) no longer holds the rows that it shows, which belong to '{exceptDatabaseID}'");
			var shown = Tools.Object.Clone(other);
			shown.PrimaryDataSourceID = null;
			shown.LinkedDataSourceID = dataSourceID;
			Repository.Resources.Update(shown);
		}
	}

	/// <summary>
	/// Records the rows of a database that was not downloaded again. The database is drawn from the rows that its graph names, and Notion
	/// adds and removes a row without stamping the database.
	/// </summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="rowIDs">The IDs of its rows, in the order Notion lists them.</param>
	/// <returns>Whether the rows differ from the ones recorded.</returns>
	protected bool RecordDatabaseRows(string databaseID, IEnumerable<string> rowIDs) {
		// The graph names the rows last first, as a download of the database writes it.
		var rows = rowIDs.Reverse().ToArray();
		if (Repository.Graphs.TryGet(databaseID, out var graph) &&
			(graph.Children ?? []).Select(node => LocalNotionHelper.SanitizeObjectID(node.ObjectID)).SequenceEqual(rows.Select(LocalNotionHelper.SanitizeObjectID)))
			return false;
		Logger.Info($"The rows of database '{databaseID}' changed");
		if (Repository.Graphs.Contains(databaseID))
			Repository.Graphs.Delete(databaseID);
		Repository.Graphs.Save(new NotionObjectGraph { ObjectID = databaseID, Children = rows.Select(row => new NotionObjectGraph { ObjectID = row }).ToArray() });
		return true;
	}

	private static bool SameID(string left, string right)
		=> !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right) &&
			string.Equals(LocalNotionHelper.SanitizeObjectID(left), LocalNotionHelper.SanitizeObjectID(right), StringComparison.OrdinalIgnoreCase);

	// Adds the pages whose address changed with the name of what holds them to what the outermost download renders.
	private void AddMovedPages(List<LocalNotionResource> downloads) {
		foreach (var moved in RefreshInheritedCMSProperties()) {
			downloads.RemoveAll(download => download.ID == moved.ID);
			downloads.Add(moved);
		}
	}

	/// <summary>
	/// Gives every page that takes its website properties from what holds it those properties again. The name of a page and the name of a
	/// database are parts of the addresses of what they hold, so renaming one changes those addresses without an edit to the pages beneath
	/// it, and a repository that an earlier version pulled holds rows that have no address yet. Nothing is read from Notion.
	/// </summary>
	/// <returns>The pages whose properties changed, which have to be rendered again.</returns>
	private LocalNotionPage[] RefreshInheritedCMSProperties() {
		if (Repository.CMSDatabaseID is null)
			return [];

		// A page is worked out after the pages above it, whose properties it takes. A row of the CMS database has its own, and so has a row
		// of any database that has the properties of one.
		var changed = new List<LocalNotionPage>();
		var pages = Repository.Resources.OfType<LocalNotionPage>()
			.Where(page => page.ParentResourceID != null && Repository.Resources.TryGet(page.ParentResourceID, out var parent) &&
				!string.Equals(parent.ID, Repository.CMSDatabaseID, StringComparison.OrdinalIgnoreCase) &&
				!(parent is LocalNotionDatabase database && CMSHelper.IsCMSDatabase(database)))
			.OrderBy(page => Repository.Resources.GetAncestry(page).Count())
			.ThenBy(page => page.ID, StringComparer.Ordinal)
			.ToArray();
		foreach (var held in pages) {
			// The page is read again, because a pass over a page above may have replaced what the list holds.
			var page = Repository.Resources.GetPage(held.ID);
			var properties = InheritCMSProperties(page);

			// The summary comes from the text of the page and not from what holds it. A page that had no properties gets it from the text
			// that the repository holds.
			if (properties != null && page.CMSProperties != null)
				properties.Summary = page.CMSProperties.Summary;
			if (JToken.DeepEquals(ToToken(page.CMSProperties), ToToken(properties)))
				continue;
			if (properties != null && page.CMSProperties == null && Repository.Graphs.TryGet(page.ID, out var pageGraph)) {
				try {
					properties.Summary = LocalNotionHelper.ExtractDefaultPageSummary(pageGraph, Repository.Objects.Load(pageGraph));
				} catch (Exception error) {
					Logger.Warning($"Failed to summarise '{page.Title}' ({page.ID}) - continuing without a summary. {error.ToDisplayString()}");
				}
			}

			// Keep repository change notifications detached from the stored instance.
			Logger.Info($"Page '{page.Title}' ({page.ID}) is now at '{properties?.CustomSlug}'");
			var moved = Tools.Object.Clone(page);
			moved.CMSProperties = properties;
			Repository.Resources.Update(moved);
			changed.Add(moved);
		}
		return changed.ToArray();

		JToken ToToken(CMSProperties properties) => properties is null ? JValue.CreateNull() : JToken.FromObject(properties);
	}

	// The pages a view shows, or null when Notion does not tell, which leaves the view with every page of its data source.
	private async Task<string[]> FetchViewRowsOrNullAsync(View view, CancellationToken cancellationToken) {
		try {
			return await Notion.Views.FetchViewRowsAsync(view.Id, cancellationToken);
		} catch (OperationCanceledException) {
			throw;
		} catch (Exception error) {
			Logger.Warning($"Unable to read the pages of view '{view.Name}' ({view.Id}) - it will show every page. {error.ToDisplayString()}");
			return null;
		}
	}

	/// <summary>
	/// Renders the renderable resources among those downloaded, then every CMS item that names one of them or whose framing changed.
	/// </summary>
	protected void RenderDownloads(IEnumerable<LocalNotionResource> downloadedResources, DownloadOptions options, CancellationToken cancellationToken) {
		var renderer = new RenderingManager(Repository, Logger);
		using var renderBatch = renderer.BeginBatch();
		var renderableResources = LocalNotionHelper.FilterRenderableResources(downloadedResources).ToArray();
		var pendingIds = renderableResources.Select(resource => resource.ID).ToHashSet();
		var pendingCms = Repository.CMSItems.Where(item => item.ReferencesAnyResources(pendingIds)).ToArray();
		renderer.PrepareRenderPaths(pendingIds, options.RenderType, pendingCms, options.FaultTolerant, cancellationToken);
		foreach (var resource in renderableResources) {
			cancellationToken.ThrowIfCancellationRequested();
			try {
				renderer.RenderLocalResource(resource.ID, options.RenderType, options.RenderMode);
			} catch (OperationCanceledException) {
				throw;
			} catch (Exception error) {
				ReportFailure($"Failed to render resource '{resource.Title}' ({resource.ID}).", error);
				if (!options.FaultTolerant)
					throw;
			}
		}

		// Render CMS items
		var renderedResources = renderableResources.Select(x => x.ID).ToHashSet();
		foreach (var cmsItem in Repository.CMSItems) {
			cancellationToken.ThrowIfCancellationRequested();
			// An item whose framing changed is rendered again too.
			if (cmsItem.Dirty || cmsItem.ReferencesAnyResources(renderedResources)) {
				try {
					renderer.RenderCMSItem(cmsItem);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					ReportFailure($"Failed to render CMS item '{cmsItem.Slug}'.", error);
					if (!options.FaultTolerant)
						throw;
				}
			}
		}
	}

	/// <summary>Downloads a page, its files and the child pages and child databases that <see cref="ShouldDownloadChild" /> selects.</summary>
	protected async Task<LocalNotionResource[]> DownloadPageContentAsync(
		string pageID, DateTime? knownNotionLastEditTime, DownloadOptions options, CancellationToken cancellationToken
	) {
		// A download that no pull session spans is a pull session of its own.
		using var pull = BeginPull();
		using var download = EnterDownload();
		Guard.ArgumentNotNull(pageID, nameof(pageID));
		options ??= DownloadOptions.Default;
		var downloadedResources = new List<LocalNotionResource>();

		// ensure correct
		pageID = LocalNotionHelper.SanitizeObjectID(pageID);

		// Everything that the download changes in the repository is one batch.
		await using (Repository.Resources.EnterUpdateScope()) {
			// Track the page objects. 
			Page notionPage = null;
			LocalNotionPage localPage = null;
			IDictionary<string, IObject> pageObjects;
			NotionObjectGraph pageGraph = default;
			List<(string, DateTime?)> childPages = default;
			List<(string, DateTime?)> childDatabases = default;

			// Nested method used to fetch notion page (if required, the logic herein
			// tries to avoid calling this)
			async Task FetchNotionPage() {
				Logger.Info($"Fetching page '{pageID}'");
				notionPage = await Notion.Pages.FetchPageAsync(pageID, cancellationToken);
				knownNotionLastEditTime = notionPage.LastEditedTime;
			}

			#region Determine if Page should be fetched

			// Read what the repository holds of the page, and what Notion reports of it.
			var containsPage = Repository.Resources.TryGetPage(pageID, out localPage);
			// A move or property change can retain the edit time supplied by a parent query.
			// Read the Page header, but keep the unchanged body/media fast path independent.
			if (knownNotionLastEditTime == null || containsPage)
				await FetchNotionPage();

			// Decide whether the body of the page, or only its metadata, has to be downloaded.
			var oldChildResources = Repository.Resources.GetChildren(pageID).ToArray();
			var pageDifferent = containsPage && localPage.LastEditedOn != knownNotionLastEditTime;
			var wasPrematurelySynced = containsPage && !pageDifferent && knownNotionLastEditTime.HasValue
				&& WasSyncedInEditMinute(localPage);
			// A cleared authored override needs the body for automatic derivation, even if
			// its former cached graph is unavailable. Other cache decisions stay unchanged.
			var clearedKeywordsNeedBody = containsPage && localPage.CMSProperties?.Keywords is { Length: > 0 } && notionPage != null &&
				CMSHelper.ParseAuthoredKeywords(notionPage) is not { Length: > 0 } && !Repository.Graphs.Contains(pageID);
			var shouldDownloadBody = !containsPage || pageDifferent || options.ForceRefresh || wasPrematurelySynced || clearedKeywordsNeedBody
				|| IsKnownChanged(pageID);
			var metadataDifferent = containsPage && notionPage != null &&
				(!Repository.Objects.TryGet(pageID, out var cachedRoot) || cachedRoot is not Page cachedPage ||
				 !JToken.DeepEquals(PageMetadata(cachedPage), PageMetadata(notionPage)));
			var shouldDownload = shouldDownloadBody || metadataDifferent;
			var metadataOnly = shouldDownload && !shouldDownloadBody;
			var previousPage = localPage;

			#endregion

			// Hydrate into a LocalNotion page
			if (shouldDownload) { 

				#region Download page from Notion

				// Fetch page if not already
				if (notionPage == null)
					await FetchNotionPage();

				// Remove local page (if applicable)				
				if (containsPage && !metadataOnly)
					Repository.Resources.Delete(pageID, false);  // dangling child resources removed below

				// Hydrate the fetched page from notion
				localPage = LocalNotionHelper.ParsePage(notionPage);

				// The place of a row among the rows of its database comes with the views of the database, so the page keeps the place it had.
				localPage.Sequence = previousPage?.Sequence;

				// Ensure page name is unique (resolve conflicts)
				localPage.Name = metadataOnly && previousPage.Title == localPage.Title
					? previousPage.Name
					: CalculateUniqueResourceName(localPage.Name);

				// A change of metadata keeps the body that the repository holds. Anything else fetches the blocks of the page.
				if (metadataOnly) {
					// Keep the cached body, localized file links, render paths and media resources intact.
					pageGraph = Repository.Graphs.Get(pageID);
					pageObjects = Repository.Objects.Load(pageGraph);
					localPage.Renders = previousPage.Renders;

					// Only the private API tells the workspace and the format of a page, and it is read together with the body. The page keeps what
					// the repository holds of them, as it keeps its body.
					if (pageObjects.TryGetValue(notionPage.Id, out var held) && held is Page heldPage) {
						notionPage.SpaceId = heldPage.SpaceId;
						notionPage.Format = heldPage.Format;
					}
					pageObjects[notionPage.Id] = notionPage;
				} else {
					Logger.Info($"Fetching page graph for '{notionPage.GetTextTitle()}' ({notionPage.Id})");
					var content = await Notion.Pages.FetchContentAsync(notionPage, cancellationToken);
					pageObjects = content.Objects;
					pageGraph = content.Graph;
				}

				// Determine the parent page
				localPage.ParentResourceID = CalculateResourceParent(localPage.ID, pageObjects);

				// Determine feature image
				localPage.FeatureImageID = LocalNotionHelper.CalculateFeatureImageID(localPage, notionPage, pageObjects, pageGraph);

				// A change of metadata starts from the keywords that the repository holds, which the keyword step further down may replace.
				localPage.Keywords = metadataOnly ? previousPage.Keywords : [];

				// Determine child resources
				childPages =
					pageObjects
					.Values
					.Where(x => x is ChildPageBlock)
					.Cast<ChildPageBlock>()
					.Select(x => (x.Id, new DateTime?(x.LastEditedTime)))
					.Union(pageObjects.Values.OfType<Page>().Where(page => page.Id != pageID).Select(page => (page.Id, new DateTime?(page.LastEditedTime))))
					.ToList();
				childDatabases =
					pageObjects
						.Values
						.Where(x => x is ChildDatabaseBlock)
						.Cast<ChildDatabaseBlock>()
						.Select(x => (x.Id, new DateTime?(x.LastEditedTime)))
						.ToList();

				// Hydrate a Notion CMS summaries (and future plugins)
				if (Repository.CMSDatabaseID is not null) {
					if (CMSHelper.IsCMSPage(notionPage)) {
						// Page is a CMSDatabase page
						localPage.CMSProperties = CMSHelper.ParseCMSProperties(localPage.Name, notionPage);
					} else {
						// A page inside a page of the website, or a row of a database that such a page shows, takes its properties from that page
						localPage.CMSProperties = InheritCMSProperties(localPage);
					}
				}

				// If no summary was provided, generate one
				if (localPage.CMSProperties?.Keywords is { Length: > 0 } authoredKeywords) {
					localPage.Keywords = authoredKeywords;
				} else if (!metadataOnly || previousPage.CMSProperties?.Keywords is { Length: > 0 }) {
					// Clearing an authored override derives from the already available body. Other
					// metadata-only updates retain the existing cached-keyword fast path exactly.
					localPage.Keywords = [];
					try {
						localPage.Keywords = LocalNotionHelper.ExtractDefaultPageKeywords(pageGraph, pageObjects);
					} catch (OperationCanceledException) {
						throw;
					} catch (Exception error) {
						Logger.Warning($"Failed to extract keywords for '{localPage.Title}' ({localPage.ID}) - continuing without them.");
						Logger.Exception(error);
					}
				}
				LocalNotionHelper.PopulateDefaultPageSummary(localPage, pageGraph, pageObjects);

				#endregion

				#region Download attached files

				// The cover and the icon become links to the files that are downloaded for them.
				var linkGenerator = LinkGeneratorFactory.Create(Repository);
				// Download cover
				if (localPage.Cover != null && ShouldDownloadFile(localPage.Cover)) {
					// Cover is a Notion file
					var file = await DownloadFileAsync(localPage.Cover, notionPage.Id, options.ForceRefresh, cancellationToken);
					if (file != null) {
						localPage.Cover = linkGenerator.Generate(localPage, file.ID, RenderType.File, out _);
						// update notion object with url (this is a component object and saved with page)
						notionPage.Cover.SetUrl(LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File));

						// track new file
						downloadedResources.Add(file);
					}
				}

				// Download thumbnail
				if (localPage.Thumbnail.Type == ThumbnailType.Image && ShouldDownloadFile(localPage.Thumbnail.Data)) {
					// Thumbnail is a Notion file
					var file = await DownloadFileAsync(localPage.Thumbnail.Data, notionPage.Id, options.ForceRefresh, cancellationToken);
					if (file != null) {
						localPage.Thumbnail.Data = linkGenerator.Generate(localPage, file.ID, RenderType.File, out _);
						// update notion object with url (this is a component object and saved with page)
						notionPage.Icon.SetUrl(LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File)); // update the locally stored NotionObject with local url

						// track new file
						downloadedResources.Add(file);
					}
				}

				// Download uploaded files (and external files if applicable)
				var uploadedFiles =
					pageGraph
						.VisitAll()
						.Where(x => pageObjects[x.ObjectID].HasFileAttachment())
						.Select(x => pageObjects[x.ObjectID].GetFileAttachment())
						//.Where(LocalNotionHelper.IsNotionFileObject)
						//.Select(x => new WrappedNotionFile(x))
						.Union(
							notionPage
								.Properties
								.Values
								.Where(y => y is FilesPropertyValue)
								.Cast<FilesPropertyValue>()
								.SelectMany(y => y.Files)
								.Select(y => new WrappedNotionFile(y))
						).ToArray();
				foreach (var file in uploadedFiles) {
					var url = file.GetUrl();
					if (ShouldDownloadFile(url)) {
						var downloadedFile = await DownloadFileAsync(url, notionPage.Id, options.ForceRefresh, cancellationToken);
						if (downloadedFile != null) {
							file.SetUrl(LocalNotionRenderLink.GenerateUrl(downloadedFile.ID, RenderType.File));
							downloadedResources.Add(downloadedFile);
						}
					}
				}

				#endregion

				#region Save Local Notion objects and resources

				// Save notion objects (note: this saves Page object)
				foreach (var obj in metadataOnly ? new IObject[] { notionPage } : pageObjects.Values) {
					// since ChildPageBlock and Page share same ID, we avoid overwriting child page
					if (obj is ChildPageBlock && Repository.Objects.Contains(obj.Id))
						continue;

					// A child database block and its database share one ID as well. The page is drawn from the database, with its views, so
					// the block must not replace it when the page is read again and the database is not
					if (obj is ChildDatabaseBlock && Repository.Objects.TryGet(obj.Id, out var heldObject) && heldObject is Database)
						continue;
					Repository.Objects.Save(obj);
				}

				// Save the page graph (json file describing the object graph)
				if (!metadataOnly)
					Repository.Graphs.Save(pageGraph);

				// Save local notion page resource 
				if (metadataOnly)
					Repository.Resources.Update(localPage);
				else
					Repository.Resources.Create(localPage);
				downloadedResources.Add(localPage);

				// In order to support cyclic references between parent -> child pages in the case where
				// no object-id folders are used, we generate blank stub at download time. This is because trying to predict
				// the render as ILinkGenerator's do is unreliable due to potential for conflicting filenames.
				// Search for 646870E8-FEDC-45F0-9CF5-B8945C4A2F9E in source code for code support relating to this
				// issue.
				if (!metadataOnly && !Repository.Paths.UsesObjectIDSubFolders(LocalNotionResourceType.Page))
					Repository.Resources.ImportBlankRender(notionPage.Id, options.RenderType);

				#endregion
			} else {
				#region CASE: Page already downloaded and is unchanged

				// Fetch local versions of page objcets and graph
				// since we still need to downlaod  child pages (and if
				// any are changed, this page needs re-rendering)
				Guard.Ensure(localPage != null);
				Logger.Info($"No changes detected for `{localPage.Title}`");
				pageGraph = Repository.Graphs.Get(pageID);
				pageObjects = Repository.Objects.Load(pageGraph);

				// Note: in this case LocalNotion doesn't store ChildPage objects, it stores them as Page 
				// objects. Also, we need to ignore the current page to avoid infinite recursive loops.
				childPages =
					pageObjects
					.Values
					.Where(x => x is ChildPageBlock childPage && childPage.Id != pageID)
					.Cast<ChildPageBlock>()
					.Select(x => (x.Id, null as DateTime?))
					.Union(
						pageObjects
							.Values
							.Where(x => x is Page page && page.Id != pageID)
							.Cast<Page>()
							.Select(x => (x.Id, null as DateTime?))
					)
					.ToList();
				childDatabases =
					pageObjects
						.Values
						.Where(x => x is ChildDatabaseBlock)
						.Cast<ChildDatabaseBlock>()
						.Select(x => (x.Id, null as DateTime?))
						.Union(
							pageObjects
								.Values
								.Where(x => x is Database)
								.Cast<Database>()
								.Select(x => (x.Id, null as DateTime?))
						)
						.ToList();

				// Render the unchanged page if no render exists
				if (!localPage.TryGetRender(options.RenderType, out _))
					downloadedResources.Add(localPage);

				#endregion
			}

			// Destination metadata can change without a Notion edit. Refresh once per URL in this pull,
			// then persist the data on the page so a subsequent render needs neither a cache nor HTTP.
			var bookmarks = await FetchBookmarks(pageObjects.Values, options, cancellationToken);
			if (Repository.Paths.ForceDownloadExternalContent)
				bookmarks = await DownloadBookmarkFiles(bookmarks, notionPage.Id, options, cancellationToken);
			if (!JToken.DeepEquals(JToken.FromObject(localPage.Bookmarks ?? []), JToken.FromObject(bookmarks))) {
				// Keep repository change notifications detached from the stored instance.
				var updatedPage = Tools.Object.Clone(localPage);
				updatedPage.Bookmarks = bookmarks;
				Repository.Resources.Update(updatedPage);
				localPage = updatedPage;
				if (!downloadedResources.Any(resource => resource.ID == localPage.ID))
					downloadedResources.Add(localPage);
			}

			#region Download any child pages

			// Bring the child pages up to date that the subclass selects.
			foreach (var childPage in childPages.Where(child => ShouldDownloadChild(child.Item1))) {
				// We call download to sub-pages but with rendering off, only top-level will ever render itself and all children
				var subPageDownloads = await DownloadPageAsync(childPage.Item1, childPage.Item2, DownloadOptions.WithoutRender(options), cancellationToken);
				downloadedResources.AddRange(subPageDownloads);
			}

			// If page was not changed but a child page was changed, then we add it to renderable
			// set because links and other things may be changed
			if (!downloadedResources.Contains(localPage) &&
				downloadedResources.Any(x => x is LocalNotionPage && childPages.Any(y => x.ID == y.Item1)))
				downloadedResources.Add(localPage);

			#endregion

			#region Download any child databases

			// Bring the child databases up to date that the subclass selects.
			var databaseChanged = false;
			foreach (var childDatabase in childDatabases.Where(child => ShouldDownloadChild(child.Item1))) {
				// We download child database but with rendering off, only top-level will ever render itself and all children
				var wasHeld = Repository.Resources.Contains(LocalNotionHelper.SanitizeObjectID(childDatabase.Item1));
				var subPageDownloads = await DownloadDatabaseAsync(childDatabase.Item1, childDatabase.Item2, DownloadOptions.WithoutRender(options), cancellationToken);
				downloadedResources.AddRange(subPageDownloads);
				databaseChanged |= subPageDownloads.Length > 0;

				// A database that went to the trash is gone from the page as well
				databaseChanged |= wasHeld && !Repository.Resources.Contains(LocalNotionHelper.SanitizeObjectID(childDatabase.Item1));
			}

			// A page shows the rows and views of its databases itself, so it is rendered again when one of them changed
			if (databaseChanged && !downloadedResources.Contains(localPage))
				downloadedResources.Add(localPage);

			#endregion

			#region Remove old child resources

			// A resource that was a child of the page before the download and is none after it is removed from the repository.
			foreach (var childResource in oldChildResources.Except(
				Repository.Resources.GetChildren(pageID),
				EqualityComparerBuilder.For<LocalNotionResource>().By(r => r.ID)
			)) {
				// A database that was found in the trash is gone already
				if (!Repository.Resources.Contains(childResource.ID))
					continue;
				Logger.Info($"Removing '{childResource.Title}' ({childResource.ID})");
				Repository.Resources.Delete(childResource.ID, true);
			}

			// A page or database that the page held and that its blocks, as Notion returned them now, no longer name has left the page. It
			// went to the trash, or to a place that this pull has not reached yet, where it is pulled again.
			if (shouldDownload && !metadataOnly) {
				var named = childPages.Select(child => child.Item1).Concat(childDatabases.Select(child => child.Item1))
					.Select(LocalNotionHelper.SanitizeObjectID).ToHashSet(StringComparer.Ordinal);
				foreach (var left in Repository.Resources.GetChildren(pageID)
					.Where(child => child is LocalNotionPage or LocalNotionDatabase && !named.Contains(LocalNotionHelper.SanitizeObjectID(child.ID))).ToArray()) {
					if (!Repository.Resources.Contains(left.ID))
						continue;
					Logger.Info($"Removing '{left.Title}' ({left.ID}), which the page no longer holds");
					Repository.Resources.Delete(left.ID, true);
				}
			}

			#endregion

			#region Render page and child-pages

			// What concerns everything that was pulled is done once it all was
			await CompleteDownloadAsync(downloadedResources, options, cancellationToken);

			// The downloads of children are started without rendering, so the download above them renders their pages with its own.
			if (options.Render)
				RenderDownloads(downloadedResources, options, cancellationToken);

			#endregion
		}
		return downloadedResources.ToArray();
	}

	/// <summary>
	/// Downloads a single file, or returns null when it cannot be downloaded. Every caller tolerates
	/// a null return. Failures are reported rather than thrown on purpose. With external content
	/// enabled this walks arbitrary third-party urls, where dead links, 404s, DNS failures and
	/// timeouts are routine, and one of them must not abort an entire unattended pull.
	/// </summary>
	public async Task<LocalNotionFile> DownloadFileAsync(string url, string parentResourceID, bool force = false, CancellationToken cancellationToken = default) {
		// Only the caller's cancellation leaves this method as an exception.
		try {
			return await DownloadFileInternalAsync(url, parentResourceID, force, cancellationToken);
		} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
			// A download that takes too long ends as a cancellation as well, and is a failure like any other.
			throw;
		} catch (Exception error) {
			ReportFailure($"Failed to download file from '{url}' (parent: {parentResourceID}) - skipping it.", error);
			return null;
		}
	}

	/// <summary>
	/// Remove articles and folders from file system that no longer link to a page in Notion
	/// </summary>
	/// <returns></returns>
	public async Task PruneDeletedDatabasePagesAsync(CancellationToken cancellationToken = default) {
		// TODO: implement this
		throw new NotImplementedException();
	}

	public Task<Database> FetchDatabaseHeader(string databaseID, CancellationToken cancellationToken = default)
		=> Notion.Databases.FetchDatabaseAsync(databaseID, cancellationToken);

	public Task<DataSource> FetchDatasourceHeader(string datasourceID, CancellationToken cancellationToken = default)
		=> Notion.DataSources.FetchDataSourceAsync(datasourceID, cancellationToken);

	public IAsyncEnumerable<Page> FetchDatabasePagesAsync(string dataSourceID, DateTime? updatedOnOrAfter = null, CancellationToken cancellationToken = default) {
		Logger.Info(
			$"Fetching updated pages from datasource {dataSourceID} " +
			$"{(updatedOnOrAfter.HasValue ? $" (updated on or after {updatedOnOrAfter:yyyy-MM-dd HH:mm:ss.fff}" : string.Empty)}"
		);
		return Notion.DataSources.FetchRowsAsync(dataSourceID, updatedOnOrAfter, cancellationToken);
	}

	private async Task<LocalNotionBookmark[]> FetchBookmarks(IEnumerable<IObject> objects, DownloadOptions options, CancellationToken cancellationToken) {
		var bookmarks = new List<LocalNotionBookmark>();
		foreach (var url in objects.OfType<BookmarkBlock>()
			.Select(block => block.Bookmark?.Url)
			.Where(url => !string.IsNullOrWhiteSpace(url))
			.Distinct(StringComparer.Ordinal)) {
			cancellationToken.ThrowIfCancellationRequested();
			if (!_pullBookmarks.TryGetValue(url, out var bookmark)) {
				try {
					bookmark = await _bookmarkBuilder.Build(url, cancellationToken);
				} catch (Exception error) when (!cancellationToken.IsCancellationRequested && options.FaultTolerant) {
					// The preview that Notion itself shows stands in when the gateway read one, and the bare address when it did not.
					Logger.Warning("Unable to retrieve bookmark preview; using what Notion holds of it.");
					Logger.Exception(error);
					bookmark = CreateFallbackBookmark(url, objects);
				}
				_pullBookmarks.Add(url, bookmark);
			}
			bookmarks.Add(bookmark);
		}
		return bookmarks.ToArray();
	}

	// The bookmark of an address whose own page could not be read: Notion's preview of it, which only the private API tells, else the address alone.
	private static LocalNotionBookmark CreateFallbackBookmark(string url, IEnumerable<IObject> objects) {
		var preview = objects.OfType<BookmarkBlock>()
			.Select(block => block.Bookmark)
			.FirstOrDefault(bookmark => bookmark?.Url == url && !string.IsNullOrWhiteSpace(bookmark.Title));
		return preview is null
			? new LocalNotionBookmark { Url = url, Title = url }
			: new LocalNotionBookmark { Url = url, Title = preview.Title, Summary = preview.Description, ImageUrl = preview.CoverUrl, IconUrl = preview.IconUrl };
	}

	// The preview image and the site icon of each bookmark become files of the repository, so a page that shows the bookmark needs no network.
	// A file that cannot be downloaded keeps its address. The bookmarks of the pull are shared between pages and stay as they were fetched.
	private async Task<LocalNotionBookmark[]> DownloadBookmarkFiles(
		LocalNotionBookmark[] bookmarks, string pageID, DownloadOptions options, CancellationToken cancellationToken
	) {
		// A bookmark whose two addresses stay as they are is passed on as it is. Any other is copied with its new addresses.
		var stored = new List<LocalNotionBookmark>();
		foreach (var bookmark in bookmarks) {
			var (image, icon) = (await Store(bookmark.ImageUrl), await Store(bookmark.IconUrl));
			stored.Add(image == bookmark.ImageUrl && icon == bookmark.IconUrl
				? bookmark
				: new LocalNotionBookmark {
					Title = bookmark.Title,
					Summary = bookmark.Summary,
					Url = bookmark.Url,
					ImageUrl = image,
					IconUrl = icon,
					Thumbnail = bookmark.Thumbnail
				});
		}
		return stored.ToArray();

		// Downloads what an address names and gives the address of the stored file, or the address itself when nothing was stored.
		async Task<string> Store(string address) {
			if (!ShouldDownloadFile(address))
				return address;
			var file = await DownloadFileAsync(address, pageID, options.ForceRefresh, cancellationToken);
			return file is null ? address : LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File);
		}
	}

	/// <summary>
	/// The name that the file of an external download gets. The last part of an address can be text that no file should be named after: a
	/// PlantUML diagram address ends in the encoded diagram, some two hundred characters without an extension. A name longer than 80 characters
	/// is replaced by one made of the file's ID, and a name without an extension gets the one of its content type, without which a browser that
	/// opens a page from disk cannot tell an SVG image from a download.
	/// </summary>
	public static string NameExternalFile(string filename, string mimeType, string resourceID) {
		// Keep a name that already works.
		Guard.ArgumentNotNullOrEmpty(filename, nameof(filename));
		var extension = Path.GetExtension(filename);
		if (filename.Length <= MaximumExternalFileNameLength && extension.Length is > 1 and <= 6)
			return filename;

		// Shorten what is too long, then add the extension of the content type when there is none.
		var name = filename.Length > MaximumExternalFileNameLength ? "LN_" + Guid.Parse(resourceID).ToStrictAlphaString() : filename;
		var mediaType = (mimeType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
		return Path.GetExtension(name).Length is > 1 and <= 6 || !_externalFileExtensions.TryGetValue(mediaType, out var known) ? name : name + known;
	}

	// Downloads a file into the repository, unless the repository already holds it. Null means that the address answered with an HTML page instead of the file.
	private async Task<LocalNotionFile> DownloadFileInternalAsync(string url, string parentResourceID, bool force, CancellationToken cancellationToken) {
		// A Notion upload is identified by its address. Any other address is downloaded only when the repository takes external content.
		Guard.ArgumentNotNull(url, nameof(url));
		await using (Repository.Resources.EnterUpdateScope()) {
			var external = false;
			if (!LocalNotionHelper.TryParseNotionFileUrl(url, out var resourceID, out var filename)) {
				external = true;
				if (Repository.Paths.ForceDownloadExternalContent) {
					resourceID = CalculateExternalResourceFileID(url);
					filename = Tools.Web.Downloader.ParseFilenameFromUrl(url);
					if (!Tools.FileSystem.IsWellFormedFileName(filename))
						filename = "LN_" + Guid.Parse(resourceID).ToStrictAlphaString();
				} else
					throw new InvalidOperationException($"Url is not a recognized notion file url and downloading external content is not enabled. Url: '{url}'");
			}

			// An upload whose content the repository holds is not downloaded again. Its file can be one that another upload with the same content stored.
			if (!force && Repository.Resources.TryGetFileBySource(resourceID, out var file) && Repository.Resources.ContainsRender(file.ID, RenderType.File)) {
				Logger.Info($"Skipped downloading already existing file '{file.ID}/{filename}'");
				if (parentResourceID != null)
					Repository.Resources.AddFileReference(file.ID, parentResourceID);
				return file;
			}

			// Download to a temporary file, which the repository imports and which is deleted whatever happens.
			Logger.Info($"Downloading: {filename} (resource: {resourceID})");
			var tmpFile = Tools.FileSystem.GetTempFileName();
			try {
				var mimeType = await Tools.Web.Downloader.DownloadFileAsync(url, tmpFile, verifySSLCert: false, cancellationToken);
				// A server that takes the request for a bot answers with an HTML page (a sign-in or cookie banner) instead of the file.
				// That page is not the file, so the original url is kept.
				if (IsUnexpectedHtml(filename, mimeType)) {
					Logger.Warning($"'{url}' returned an HTML page ({mimeType}) instead of the file '{filename}'; keeping its original url.");
					return null;
				}

				// The repository stores content once, so the file can be one that it holds for another upload already.
				if (external)
					filename = NameExternalFile(filename, mimeType, resourceID);
				file = Repository.Resources.ImportFile(resourceID, filename, mimeType, tmpFile, parentResourceID);
				if (file.ID != resourceID)
					Logger.Info($"'{filename}' has the content of the stored file '{file.ID}', which serves it as well");
			} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
				Logger.Info($"Downloading Cancelled: {filename} (resource: {resourceID})");
				throw;
			} finally {
				File.Delete(tmpFile);
			}
			return file;
		}
	}

	/// <summary>True when a download answered with an HTML page although the file is not an HTML document.</summary>
	public static bool IsUnexpectedHtml(string filename, string mimeType) {
		// Only an HTML content type can be unexpected, and only for a file whose name does not say that it is an HTML document.
		var mediaType = (mimeType ?? string.Empty).Split(';')[0].Trim();
		if (!mediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase) && !mediaType.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase))
			return false;
		var extension = Path.GetExtension(filename ?? string.Empty);
		return !(extension.Equals(".html", StringComparison.OrdinalIgnoreCase) || extension.Equals(".htm", StringComparison.OrdinalIgnoreCase)
			|| extension.Equals(".xhtml", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>The parts of a page that a pull compares to notice a move or an edit that kept the page's edit time.</summary>
	/// <param name="page">The page as Notion returned it, or as the repository stored it.</param>
	/// <returns>The parent, properties, icon, cover and trash flag of the page, with each signed or local file address reduced to its file.</returns>
	/// <remarks>The members are named one by one, in this order, because a native build cannot read an anonymous type by reflection.</remarks>
	public static JToken PageMetadata(Page page) {
		// Ignore signed-file transport renewal and the equivalent localized file link.
		// Parent and authored properties still detect moves and edits with an unchanged timestamp.
		var metadata = new JObject {
			["Parent"] = MetadataToken(page.Parent),
			["Properties"] = MetadataToken(page.Properties),
			["Icon"] = MetadataToken(page.Icon),
			["Cover"] = MetadataToken(page.Cover),
			["InTrash"] = page.InTrash
		};
		foreach (var property in metadata.Descendants().OfType<JProperty>().ToArray()) {
			if (property.Name == "expiry_time") {
				property.Remove();
				continue;
			}
			if (property.Name != "url" || property.Value.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)property.Value))
				continue;
			var url = (string)property.Value;
			if (LocalNotionRenderLink.TryParse(url, out var link) && link.RenderType == RenderType.File)
				property.Value = "notion-file:" + link.ResourceID.ToLowerInvariant();
			else if (LocalNotionHelper.TryParseNotionFileUrl(url, out var fileID, out _))
				property.Value = "notion-file:" + fileID.ToLowerInvariant();
		}
		return metadata;

		// A member without a value stays in the text as null, as it did when an anonymous type carried the members.
		static JToken MetadataToken(object value) => value is null ? JValue.CreateNull() : JToken.FromObject(value);
	}

	private bool ShouldDownloadFile(string url)
		// We only download user files uploaded to notion (or everything is force download is on).
		// A blank or relative url is never downloadable: under the offline/website profiles the
		// force-download clause would otherwise return true for the empty string, and for the
		// relative paths Notion uses for its built-in app-package icons
		// (e.g. '/images/app-packages/projects-icon.svg'), both of which fail deeper in.
		// Note the scheme test: on Unix, Uri.TryCreate(UriKind.Absolute) accepts a leading-slash
		// path as a 'file:' uri, so an absolute-uri check alone does not reject these.
		=> !string.IsNullOrWhiteSpace(url) &&
		   Uri.TryCreate(url, UriKind.Absolute, out var parsedUrl) &&
		   (parsedUrl.Scheme == Uri.UriSchemeHttp || parsedUrl.Scheme == Uri.UriSchemeHttps) &&
		   ((Repository.Paths.ForceDownloadExternalContent && !Tools.Url.IsVideoSharingUrl(url)) ||
		    LocalNotionHelper.TryParseNotionFileUrl(url, out _, out _));

	/// <summary>
	/// This calculates a notion-like FileID for a file which is not part of notion but downloaded to Local Notion.
	/// </summary>
	/// <remarks>The algorithm used is: Guid.Parse( Blake2b_128( ToGuidBytes(ToAsciiBytes(url) ) ) ) </remarks>
	/// <param name="url">The URL of the page</param>
	/// <returns>A globally unique ID for the property.</returns>
	private string CalculateExternalResourceFileID(string url) {
		Guard.ArgumentNotNull(url, nameof(url));
		if (LocalNotionHelper.TryParseNotionFileUrl(url, out var resourceID, out _))
			return resourceID;
		var urlBytes = Encoding.ASCII.GetBytes(url);
		var result = LocalNotionHelper.ObjectGuidToId(new Guid(Hashers.Hash(CHF.Blake2b_128, urlBytes)));
		return result;
	}

	/// <summary>
	/// Calculates the parent resource of the given object. A "resource" is something that is rendered by Local Notion.
	/// </summary>
	protected string CalculateResourceParent(string objectID, IDictionary<string, IObject> nonPersistedObjects = null) {
		// Climb through the parents until one is a database, a data source, a page or the workspace. An object that was seen before ends the climb.
		nonPersistedObjects ??= new Dictionary<string, IObject>();
		var visited = new HashSet<string>();
		while (!visited.Contains(objectID) && (nonPersistedObjects.TryGetValue(objectID, out var obj) || Repository.Objects.TryGet(objectID, out obj))) {
			visited.Add(objectID);
			if (obj.TryGetParent(out var parent)) {
				switch (parent.Type) {
					case ParentObject.ParentType.DatabaseId:
					case ParentObject.ParentType.PageId:
					case ParentObject.ParentType.Workspace:
					case ParentObject.ParentType.DatasourceId:
						return parent.Id;
					case ParentObject.ParentType.Unknown:
					case ParentObject.ParentType.BlockId:
					default:
						// Parent is a block, so search for that block's parent until we find DB, WS or Page
						objectID = parent.Id;
						break;
				}
			}
		}
		return null;
	}

	/// <summary>
	/// Whether a page or database was synced within <see cref="Constants.PrematureSyncThreshholdSec" /> of its last edit. Notion stamps edits to the
	/// minute, so an edit later in that minute keeps the same time and only this tells that the stored copy may be older than Notion's.
	/// </summary>
	/// <remarks>The sync time is UTC and Notion's edit time is local, so both are compared as UTC.</remarks>
	protected static bool WasSyncedInEditMinute(LocalNotionEditableResource resource)
		=> Math.Abs((resource.LastSyncedOn.ToUniversalTime() - resource.LastEditedOn.ToUniversalTime()).TotalSeconds) <= Constants.PrematureSyncThreshholdSec;

	/// <summary>Gives a name that no resource of the repository has, which is the given name or that name followed by a number.</summary>
	protected string CalculateUniqueResourceName(string resourceName) {
		// The numbers start at two.
		var nameCandidate = resourceName;
		var attempt = 2;
		while (Repository.Resources.ContainsName(nameCandidate))
			nameCandidate = $"{resourceName}-{attempt++}";
		return nameCandidate;
	}

}
