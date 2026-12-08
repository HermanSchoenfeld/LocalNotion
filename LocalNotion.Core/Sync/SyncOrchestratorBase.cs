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
using Sphere10.Framework;
using Sphere10.Framework.Application;
using Notion.Client;

namespace LocalNotion.Core;

/// <summary>
/// Brings pages and databases of a repository up to date with Notion: downloads their objects, files and child pages, and renders what was downloaded.
/// Which rows and child pages a pull visits is decided by the subclass: <see cref="StandardSyncOrchestrator" /> visits all of them,
/// <see cref="FastSyncOrchestrator" /> only what changed since the last pull of the database.
/// </summary>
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
	private int _databaseDepth;

	protected SyncOrchestratorBase(INotionClient notionClient, ILocalNotionRepository repository, IBookmarkBuilder bookmarkBuilder = null) {
		Guard.ArgumentNotNull(notionClient, nameof(notionClient));
		Guard.ArgumentNotNull(repository, nameof(repository));
		NotionClient = notionClient;
		Repository = repository;
		Logger = Repository.Logger ?? new NoOpLogger();
		_bookmarkBuilder = bookmarkBuilder ?? new WebBookmarkBuilder();
	}

	/// <summary>What could not be downloaded or rendered so far, in the order it failed.</summary>
	public PullFailure[] Failures => _failures.ToArray();

	protected ILogger Logger { get; }

	protected INotionClient NotionClient { get; }

	protected ILocalNotionRepository Repository { get; }

	/// <summary>Shares fetched bookmark metadata across the sequential roots of one pull; disposal discards it.</summary>
	public ActionScope BeginPull() {
		if (_pullBookmarks != null)
			return new ActionScope(() => { });
		_pullBookmarks = new Dictionary<string, LocalNotionBookmark>(StringComparer.Ordinal);
		return new ActionScope(() => _pullBookmarks = null);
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
	/// Downloads a database's header and all of its rows, removes the rows that Notion no longer holds, and renders what was downloaded when the
	/// options ask for that.
	/// </summary>
	protected async Task<LocalNotionResource[]> DownloadDatabaseContentAsync(
		string databaseID, DateTime? knownNotionLastEditTime, DownloadOptions options, CancellationToken cancellationToken
	) {
		// A download that no pull session spans is a pull session of its own, and everything it changes in the repository is one batch.
		using var pull = BeginPull();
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

			// Compare the database that the repository holds with the edit time that Notion reports, to decide whether to download it.
			var containsDatabase = Repository.Resources.TryGetDatabase(databaseID, out var localDatabase);
			// Only adopt the locally recorded data source: a registry entry written without one must
			// not clobber an id we just resolved from Notion, or the row query below runs with null.
			if (containsDatabase && !string.IsNullOrWhiteSpace(localDatabase.PrimaryDataSourceID))
				datasourceID = localDatabase.PrimaryDataSourceID;
			var databaseDifferent = containsDatabase && localDatabase.LastEditedOn != knownNotionLastEditTime;
			var wasPrematurelySynced = containsDatabase && !databaseDifferent && knownNotionLastEditTime.HasValue
				&& WasSyncedInEditMinute(localDatabase);
			var shouldDownload = !containsDatabase || databaseDifferent || options.ForceRefresh || wasPrematurelySynced;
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

			// Row pages retain native data-source parents. Reconcile only the queried source and
			// legacy database parents; this operation cannot establish deletions in sibling sources.
			var preDownloadLocalRows = string.IsNullOrWhiteSpace(datasourceID)
				? Array.Empty<LocalNotionPage>()
				: Repository.Resources.GetChildren(databaseID)
					.Concat(Repository.Resources.GetChildren(datasourceID))
					.OfType<LocalNotionPage>()
					.DistinctBy(resource => resource.ID)
					.ToArray();

			// The rows that the data source holds in Notion now.
			if (!string.IsNullOrWhiteSpace(datasourceID)) {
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

					// Hydrate the fetched database from notion
					localDatabase = LocalNotionHelper.ParseDatabase(notionDatabase, notionPrimaryDataSource);

					// Ensure page name is unique (resolve conflicts)
					localDatabase.Name = CalculateUniqueResourceName(localDatabase.Name);

					// Fetch page graph from notion
					Logger.Info($"Fetching database graph for '{notionDatabase.GetTextTitle()}' ({notionDatabase.Id})");

					// Determine the parent page. Its parent, if it has one, will be in the Repository at this point.
					localDatabase.ParentResourceID = CalculateResourceParent(localDatabase.ID);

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

			// Fetch updated database pages
			var postDownloadRows = new List<Page>();
			// Download
			var pageSequence = 0;
			foreach (var page in notionChildPages) {
				cancellationToken.ThrowIfCancellationRequested();
				try {
					postDownloadRows.Add(page);
					// rendering deferred to below
					var downloads = await DownloadPageAsync(page.Id, page.LastEditedTime, DownloadOptions.WithoutRender(options), cancellationToken: cancellationToken);
					downloadedResources.AddRange(downloads);
					processedPages.Add(page);
					pageSequence++;
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					ReportFailure($"Failed to process page '{page.Id}'.", error);
					if (!options.FaultTolerant)
						throw;
				}
			}

			// Locally delete rows that were removed in Notion
			foreach (var oldResource in preDownloadLocalRows.Select(x => x.ID).Except(postDownloadRows.Select(x => x.Id)))
				Repository.Resources.Delete(oldResource, true);

			// Render
			if (options.Render)
				RenderDownloads(downloadedResources, options, cancellationToken);
			return downloadedResources.ToArray();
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
				notionPage = await NotionClient.Pages.RetrieveAsync(pageID, cancellationToken);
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
			var shouldDownloadBody = !containsPage || pageDifferent || options.ForceRefresh || wasPrematurelySynced || clearedKeywordsNeedBody;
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

				// Ensure page name is unique (resolve conflicts)
				localPage.Name = metadataOnly && previousPage.Title == localPage.Title
					? previousPage.Name
					: CalculateUniqueResourceName(localPage.Name);

				// A change of metadata keeps the body that the repository holds. Anything else fetches the blocks of the page.
				if (metadataOnly) {
					// Keep the cached body, localized file links, render paths and media resources intact.
					pageGraph = Repository.Graphs.Get(pageID);
					pageObjects = Repository.Objects.Load(pageGraph);
					pageObjects[notionPage.Id] = notionPage;
					localPage.Renders = previousPage.Renders;
				} else {
					Logger.Info($"Fetching page graph for '{notionPage.GetTextTitle()}' ({notionPage.Id})");
					pageObjects = new Dictionary<string, IObject>();
					pageObjects.Add(notionPage.Id, notionPage);    // optimization: pre-add Page root object to avoid expensive fetch
					pageGraph = await NotionClient.Blocks.GetObjectGraphAsync(notionPage.Id, pageObjects, cancellationToken);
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
					} else if (localPage.ParentResourceID != null && Repository.Resources.TryGetPage(localPage.ParentResourceID, out var parentPage)
						&& parentPage.CMSProperties != null) {
						// Page has a CMSDatabase page ancestor, so propagate CMS properties down
						localPage.CMSProperties = CMSHelper.ParseCMSPropertiesAsChildPage(localPage.Name, notionPage, parentPage);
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

				// Case: the page is unchanged but it was moved within the table, thus sequence is different
				// TODO: uncomment this when Notion return table records in correct order
				//if (localPage.Sequence != sequence && sequence != null) {
				//	localPage.Sequence = sequence; 
				//	Repository.Resources.Update(localPage);
				//}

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
			foreach (var childDatabase in childDatabases.Where(child => ShouldDownloadChild(child.Item1))) {
				// We download child database but with rendering off, only top-level will ever render itself and all children
				var subPageDownloads = await DownloadDatabaseAsync(childDatabase.Item1, childDatabase.Item2, DownloadOptions.WithoutRender(options), cancellationToken);
				downloadedResources.AddRange(subPageDownloads);
			}

			// If page was not changed but a child page was changed, then we add it to renderable
			// set because links and other things may be changed
			if (!downloadedResources.Contains(localPage) &&
			    downloadedResources.Any(x => x is LocalNotionPage && childPages.Any(y => x.ID == y.Item1)))
				downloadedResources.Add(localPage);

			#endregion

			#region Remove old child resources

			// A resource that was a child of the page before the download and is none after it is removed from the repository.
			foreach (var childResource in oldChildResources.Except(
				Repository.Resources.GetChildren(pageID),
				EqualityComparerBuilder.For<LocalNotionResource>().By(r => r.ID)
			)) {
				Logger.Info($"Removing '{childResource.Title}' ({childResource.ID})");
				Repository.Resources.Delete(childResource.ID, true);
			}

			#endregion

			#region Render page and child-pages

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

	public async Task<Database> FetchDatabaseHeader(string databaseID, CancellationToken cancellationToken = default) {
		return await NotionClient.Databases.RetrieveAsync(databaseID, cancellationToken);
	}

	public async Task<DataSource> FetchDatasourceHeader(string datasourceID, CancellationToken cancellationToken = default) {
		return await NotionClient.DataSources.RetrieveAsync(datasourceID, cancellationToken);
	}

	public IAsyncEnumerable<Page> FetchDatabasePagesAsync(string dataSourceID, DateTime? updatedOnOrAfter = null, CancellationToken cancellationToken = default) {
		Logger.Info(
			$"Fetching updated pages from datasource {dataSourceID} " +
			$"{(updatedOnOrAfter.HasValue ? $" (updated on or after {updatedOnOrAfter:yyyy-MM-dd HH:mm:ss.fff}" : string.Empty)}"
		);
		return NotionClient.DataSources.EnumerateAsync(
			dataSourceID,
			new QueryDataSourceRequest { Filter = updatedOnOrAfter.HasValue ? new TimestampLastEditedTimeFilter(onOrAfter: updatedOnOrAfter) : null, },
			cancellationToken
		);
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
					Logger.Warning("Unable to retrieve bookmark preview; using its authored URL.");
					Logger.Exception(error);
					bookmark = new LocalNotionBookmark { Url = url, Title = url };
				}
				_pullBookmarks.Add(url, bookmark);
			}
			bookmarks.Add(bookmark);
		}
		return bookmarks.ToArray();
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
