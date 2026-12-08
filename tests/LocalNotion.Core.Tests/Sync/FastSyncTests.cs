// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LocalNotion.Core;
using Newtonsoft.Json;
using Notion.Client;
using NUnit.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// The fast pull of a CMS database on an in-memory Notion workspace. The workspace holds the CMS database with two rows. The first row holds an
/// embedded page, which holds a deeper embedded page, a page inside a toggle and a child database with one row. The second row holds a paragraph
/// and a toggle. Each case first pulls everything, then changes the workspace as Notion would and pulls fast.
/// </summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class FastSyncTests {
	private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private readonly string _databaseID = Id();
	private readonly string _sourceID = Id();
	private readonly string _row1 = Id();
	private readonly string _row2 = Id();
	private readonly string _embedded = Id();
	private readonly string _deeper = Id();
	private readonly string _toggle = Id();
	private readonly string _inToggle = Id();
	private readonly string _childDatabase = Id();
	private readonly string _childSource = Id();
	private readonly string _childRow = Id();
	private readonly string _row2Toggle = Id();
	private DateTime _now;
	private string _root;
	private CMSLocalNotionRepository _repository;
	private FakeWorkspace _workspace;

	[SetUp]
	public async Task SetUp() {
		// A private repository and a workspace in memory, without credentials.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-fast-sync-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID);
		var utcNow = DateTime.UtcNow;
		_now = new DateTime(utcNow.Year, utcNow.Month, utcNow.Day, utcNow.Hour, utcNow.Minute, 0, DateTimeKind.Utc);
		_workspace = new FakeWorkspace();
		_workspace.AddDatabase(new Database {
			Id = _databaseID, Parent = new WorkspaceParent(), Title = [Text("CMS")], Description = [], CreatedTime = Old, LastEditedTime = Old,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = _sourceID }]
		}, _sourceID);
		_workspace.AddPage(Row(_row1, "Row one"));
		_workspace.AddPage(Row(_row2, "Row two"));
		_workspace.AddPage(Plain(_embedded, "Embedded", new PageParent { PageId = _row1 }));
		_workspace.AddPage(Plain(_deeper, "Deeper", new PageParent { PageId = _embedded }));
		_workspace.AddPage(Plain(_inToggle, "In toggle", new BlockParent { BlockId = _toggle }));
		_workspace.AddDatabase(new Database {
			Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, Title = [Text("Gallery")], Description = [], CreatedTime = Old,
			LastEditedTime = Old, DataSources = [new DataSourceReferenceResponse { DataSourceId = _childSource }]
		}, _childSource);
		_workspace.AddPage(Plain(_childRow, "Gallery row", new DatasourceParent { DatabaseId = _childDatabase, DataSourceId = _childSource }));
		_workspace.SetBody(_row1, ChildPage(_embedded, _row1, "Embedded"));
		_workspace.SetBody(_embedded, ChildPage(_deeper, _embedded, "Deeper"), Toggle(_toggle, new PageParent { PageId = _embedded }),
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" }, CreatedTime = Old, LastEditedTime = Old });
		_workspace.SetBody(_toggle, ChildPage(_inToggle, _toggle, "In toggle", new BlockParent { BlockId = _toggle }));
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }));
		_workspace.SetBody(_row2Toggle, Paragraph(_row2Toggle, "Toggle text."));

		// Everything is pulled once, which records the sync of the database.
		await Pull();
		_workspace.ClearRequests();
	}

	[TearDown]
	public void TearDown() {
		_repository?.Dispose();
		if (!Directory.Exists(_root))
			return;
		var path = Path.GetFullPath(_root);
		Assert.That(Path.GetFileName(path), Does.StartWith("localnotion-fast-sync-"));
		Directory.Delete(path, recursive: true);
	}

	/// <summary>A pull with no record of the last one pulls everything, searches nothing and records the sync of the database.</summary>
	[Test]
	public async Task WithoutRecordEverythingIsPulledAndTheSyncRecorded() {
		// A new repository of the same workspace.
		_repository.Dispose();
		Directory.Delete(_root, true);
		Directory.CreateDirectory(_root);
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID);
		var before = DateTime.UtcNow;
		await Pull();

		// Every page was read, no search was made, and the sync is recorded.
		Assert.That(_workspace.PageReads, Is.SupersetOf(new[] { _row1, _row2, _embedded, _deeper, _inToggle, _childRow }));
		Assert.That(_workspace.Searches, Is.Zero);
		Assert.That(_repository.GetDatabaseSyncTime(_databaseID), Is.GreaterThanOrEqualTo(before.AddSeconds(-1)));
		Assert.That(_repository.Resources.GetPage(_inToggle).ParentResourceID, Is.EqualTo(_embedded));
		Assert.That(_repository.Resources.GetPage(_childRow).ParentResourceID, Is.EqualTo(_childSource));
	}

	/// <summary>Nothing changed: the rows are listed and the search made, and no page is read.</summary>
	[Test]
	public async Task UnchangedWorkspaceReadsNoPage() {
		var recorded = _repository.GetDatabaseSyncTime(_databaseID);
		var downloads = await Pull();
		Assert.That(_workspace.PageReads, Is.Empty);
		Assert.That(_workspace.BodyReads, Is.Empty);
		Assert.That(_workspace.Queries, Is.EqualTo(new[] { _sourceID }));
		Assert.That(_workspace.Searches, Is.EqualTo(1));
		Assert.That(downloads, Is.Empty);
		Assert.That(_repository.GetDatabaseSyncTime(_databaseID), Is.GreaterThan(recorded), "Every completed sync of the database is recorded, changes or not.");
	}

	/// <summary>A row whose edit time changed is pulled, and no other page is read.</summary>
	[Test]
	public async Task ChangedRowIsPulledAlone() {
		_workspace.Edit(_row2, _now);
		_workspace.SetBody(_row2, Paragraph(_row2, "Changed text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }));
		await Pull();
		Assert.That(_workspace.PageReads, Is.EqualTo(new[] { _row2 }));
		Assert.That(_workspace.BodyReads, Does.Contain(_row2));
		Assert.That(_workspace.BodyReads, Does.Not.Contain(_row1));
	}

	/// <summary>
	/// Pages edited below a row, which leave the row's edit time as it was, are pulled, then each of their ancestors once, deepest first: the edited
	/// pages' bodies are read, the ancestors' only when they changed.
	/// </summary>
	[Test]
	public async Task EditedEmbeddedPagesPullTheirAncestorsOnceDeepestFirst() {
		_workspace.Edit(_deeper, _now);
		_workspace.Edit(_inToggle, _now);
		var downloads = await Pull();

		// The two edited pages first, then the embedded page that holds them, then the row, each once.
		var reads = _workspace.PageReads;
		Assert.That(reads.Count(id => id == _embedded), Is.EqualTo(1));
		Assert.That(reads.Count(id => id == _row1), Is.EqualTo(1));
		Assert.That(reads.Take(2), Is.EquivalentTo(new[] { _deeper, _inToggle }));
		Assert.That(reads.Skip(2), Is.EqualTo(new[] { _embedded, _row1 }));
		Assert.That(_workspace.BodyReads, Is.EquivalentTo(new[] { _deeper, _inToggle }));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _deeper, _inToggle, _embedded, _row1 }), "The ancestors are rendered again.");
		Assert.That(downloads.Select(resource => resource.ID), Does.Not.Contain(_row2));
	}

	/// <summary>An edited row of a child database is pulled, then the child database's header is compared, then the pages above it.</summary>
	[Test]
	public async Task EditedChildDatabaseRowPullsItsAncestors() {
		_workspace.Edit(_childRow, _now);
		var downloads = await Pull();
		Assert.That(_workspace.PageReads, Is.EqualTo(new[] { _childRow, _embedded, _row1 }));
		Assert.That(_workspace.Requests, Does.Contain("GET /v1/databases/" + _childDatabase));
		Assert.That(_workspace.Queries, Is.EqualTo(new[] { _sourceID }), "An unchanged child database is not listed again.");
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _childRow, _childDatabase, _embedded, _row1 }));
	}

	/// <summary>A page that the editor moved from one row to another gets its new parent, and the pages of both places are rendered again.</summary>
	[Test]
	public async Task PageMovedBetweenRowsGetsItsNewParent() {
		// The editor's Move to changes the edit times of the page and of both parents.
		_workspace.Move(_deeper, new PageParent { PageId = _row2 }, _now);
		_workspace.Edit(_embedded, _now);
		_workspace.SetBody(_embedded, Toggle(_toggle, new PageParent { PageId = _embedded }),
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" }, CreatedTime = Old, LastEditedTime = Old });
		_workspace.Edit(_row2, _now);
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }), ChildPage(_deeper, _row2, "Deeper"));
		var downloads = await Pull();

		Assert.That(_repository.Resources.GetPage(_deeper).ParentResourceID, Is.EqualTo(_row2));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _deeper, _embedded, _row1, _row2 }));
		Assert.That(_workspace.PageReads.Count(id => id == _deeper), Is.EqualTo(1));
	}

	/// <summary>A page that the editor moved out of the site is removed, and the pages that showed it are rendered again.</summary>
	[Test]
	public async Task PageMovedOutOfTheSiteIsRemoved() {
		var outside = Id();
		_workspace.AddPage(Plain(outside, "Outside", new WorkspaceParent()));
		_workspace.Move(_deeper, new PageParent { PageId = outside }, _now);
		_workspace.Edit(_embedded, _now);
		_workspace.SetBody(_embedded, Toggle(_toggle, new PageParent { PageId = _embedded }),
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" }, CreatedTime = Old, LastEditedTime = Old });
		var downloads = await Pull();
		Assert.That(_repository.Resources.Contains(_deeper), Is.False);
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _embedded, _row1 }));
	}

	/// <summary>A page moved into a row from outside the site is pulled under that row.</summary>
	[Test]
	public async Task PageMovedIntoTheSiteIsPulled() {
		var outside = Id();
		_workspace.AddPage(Plain(outside, "Arrived", new PageParent { PageId = _row2 }, _now));
		_workspace.Edit(_row2, _now);
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }), ChildPage(outside, _row2, "Arrived"));
		await Pull();
		Assert.That(_repository.Resources.GetPage(outside).ParentResourceID, Is.EqualTo(_row2));
		Assert.That(_workspace.PageReads.Count(id => id == outside), Is.EqualTo(1), "The new page is pulled once, not again from its row.");
	}

	/// <summary>An embedded page that became a row is pulled as a row although its edit time stayed, since the API moved it.</summary>
	[Test]
	public async Task PageMovedInAsRowIsPulled() {
		_workspace.Move(_deeper, new DatasourceParent { DatabaseId = _databaseID, DataSourceId = _sourceID }, null);
		await Pull();
		Assert.That(_repository.Resources.GetPage(_deeper).ParentResourceID, Is.EqualTo(_sourceID));
	}

	/// <summary>A new page inside a new toggle of a row is pulled under the row, through the toggle that the climb read from Notion.</summary>
	[Test]
	public async Task NewPageInsideNewToggleFindsItsRow() {
		var toggle = Id();
		var page = Id();
		_workspace.AddPage(Plain(page, "Toggled", new BlockParent { BlockId = toggle }, _now));
		_workspace.Edit(_row2, _now);
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }), Toggle(toggle, new PageParent { PageId = _row2 }));
		_workspace.SetBody(toggle, ChildPage(page, toggle, "Toggled", new BlockParent { BlockId = toggle }));
		await Pull();
		Assert.That(_repository.Resources.GetPage(page).ParentResourceID, Is.EqualTo(_row2));
		Assert.That(_workspace.Requests, Does.Contain("GET /v1/blocks/" + toggle));
	}

	/// <summary>A row that the database no longer lists is removed with the pages below it.</summary>
	[Test]
	public async Task DeletedRowIsRemoved() {
		_workspace.RemoveRow(_row1);
		await Pull();
		Assert.That(_repository.Resources.Contains(_row1), Is.False);
		Assert.That(_repository.Resources.Contains(_embedded), Is.False);
		Assert.That(_repository.Resources.Contains(_row2), Is.True);
	}

	/// <summary>An edit in the minute of the last pull is found again by the next pull, since Notion stamps edits to the minute.</summary>
	[Test]
	public async Task EditInTheMinuteOfThePullIsSeenAgain() {
		_workspace.Edit(_deeper, _now);
		await Pull();
		_workspace.ClearRequests();
		await Pull();
		Assert.That(_workspace.PageReads, Does.Contain(_deeper));
	}

	/// <summary>A page of another site that the integration sees is climbed to the workspace and left alone.</summary>
	[Test]
	public async Task PageOfAnotherSiteIsIgnored() {
		var otherDatabase = Id();
		var otherSource = Id();
		var otherRow = Id();
		_workspace.AddDatabase(new Database {
			Id = otherDatabase, Parent = new WorkspaceParent(), Title = [Text("Production")], Description = [], CreatedTime = Old, LastEditedTime = Old,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = otherSource }]
		}, otherSource);
		_workspace.AddPage(Plain(otherRow, "Production row", new DatasourceParent { DatabaseId = otherDatabase, DataSourceId = otherSource }, _now));
		await Pull();
		Assert.That(_repository.Resources.Contains(otherRow), Is.False);
		Assert.That(_workspace.PageReads, Is.Empty);
	}

	/// <summary>A change of the database itself pulls everything.</summary>
	[Test]
	public async Task ChangedDatabasePullsEverything() {
		_workspace.EditDatabase(_databaseID, _now);
		await Pull();
		Assert.That(_workspace.PageReads, Is.SupersetOf(new[] { _row1, _row2, _embedded, _deeper }));
		Assert.That(_workspace.Searches, Is.Zero);
	}

	/// <summary>A pull of a single page does not touch the record of the database's sync.</summary>
	[Test]
	public async Task SinglePagePullLeavesTheRecord() {
		var recorded = _repository.GetDatabaseSyncTime(_databaseID);
		await new FastSyncOrchestrator(_workspace.CreateClient(), _repository).DownloadPageAsync(_row1, null, new DownloadOptions { Render = false, FaultTolerant = false });
		Assert.That(_repository.GetDatabaseSyncTime(_databaseID), Is.EqualTo(recorded));
	}

	/// <summary>The record is kept in the LASTSYNC file, not the registry, and a reopened repository reads it from there.</summary>
	[Test]
	public async Task RecordIsKeptInTheLastSyncFile() {
		var recorded = _repository.GetDatabaseSyncTime(_databaseID);
		var file = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, DateTime>>>(await File.ReadAllTextAsync(LastSyncFile));
		Assert.That(file["databases"][LocalNotionHelper.SanitizeObjectID(_databaseID)], Is.EqualTo(recorded));
		Assert.That(await File.ReadAllTextAsync(RegistryFile), Does.Not.Contain("database_syncs"));
		await Reopen();
		Assert.That(_repository.GetDatabaseSyncTime(_databaseID), Is.EqualTo(recorded));
	}

	/// <summary>A pull that found nothing changed records its time in the LASTSYNC file and leaves the registry as it was, so git has nothing to commit.</summary>
	[Test]
	public async Task UnchangedPullLeavesTheRegistryAsItWas() {
		var registry = await File.ReadAllBytesAsync(RegistryFile);
		var lastSync = await File.ReadAllTextAsync(LastSyncFile);
		await Pull();
		Assert.That(await File.ReadAllBytesAsync(RegistryFile), Is.EqualTo(registry));
		Assert.That(await File.ReadAllTextAsync(LastSyncFile), Is.Not.EqualTo(lastSync));
	}

	/// <summary>Without a LASTSYNC file the repository has never been synced: an empty file is created and the next pull reads everything.</summary>
	[Test]
	public async Task WithoutLastSyncFileTheRepositoryWasNeverSynced() {
		_repository.Dispose();
		File.Delete(LastSyncFile);
		await Reopen();
		Assert.That(_repository.GetDatabaseSyncTime(_databaseID), Is.Null);
		Assert.That(File.Exists(LastSyncFile), Is.True);
		await Pull();
		Assert.That(_workspace.PageReads, Is.SupersetOf(new[] { _row1, _row2, _embedded, _deeper, _inToggle, _childRow }));
		Assert.That(_workspace.Searches, Is.Zero);
		Assert.That(_repository.GetDatabaseSyncTime(_databaseID), Is.Not.Null);
	}

	/// <summary>The record that builds of 8 December 2026 kept in the registry is not read, and the next save drops it.</summary>
	[Test]
	public async Task RecordInTheRegistryIsDropped() {
		_repository.Dispose();
		var registry = Newtonsoft.Json.Linq.JObject.Parse(await File.ReadAllTextAsync(RegistryFile));
		registry["database_syncs"] = new Newtonsoft.Json.Linq.JObject { [LocalNotionHelper.SanitizeObjectID(_databaseID)] = "2026-12-08T15:35:07Z" };
		await File.WriteAllTextAsync(RegistryFile, registry.ToString());
		File.Delete(LastSyncFile);
		await Reopen();
		Assert.That(_repository.GetDatabaseSyncTime(_databaseID), Is.Null);
		await Pull();
		Assert.That(await File.ReadAllTextAsync(RegistryFile), Does.Not.Contain("database_syncs"));
	}

	/// <summary>Notion's local edit time and the UTC sync time are compared as UTC, so a sync in the minute of the edit is noticed in any time zone.</summary>
	[Test]
	public void SyncInTheEditMinuteIsNoticedAcrossTimeZones() {
		var edited = new DateTime(2026, 12, 8, 9, 15, 0, DateTimeKind.Utc);
		var page = new LocalNotionPage { LastEditedOn = edited.ToLocalTime(), LastSyncedOn = edited.AddSeconds(40) };
		Assert.That(MinuteProbe.SyncedInEditMinute(page), Is.True);
		page.LastSyncedOn = edited.AddMinutes(5);
		Assert.That(MinuteProbe.SyncedInEditMinute(page), Is.False);
	}

	private async Task<LocalNotionResource[]> Pull() {
		var orchestrator = new FastSyncOrchestrator(_workspace.CreateClient(), _repository);
		var downloads = await orchestrator.DownloadDatabaseAsync(_databaseID, null, new DownloadOptions { Render = false, FaultTolerant = false });
		Assert.That(orchestrator.Failures, Is.Empty);
		await _repository.SaveAsync();
		return downloads;
	}

	private string RegistryFile => Path.Combine(_root, Constants.DefaultRegistryFolderName, Constants.DefaultRegistryFileName);

	private string LastSyncFile => Path.Combine(_root, Constants.DefaultRegistryFolderName, Constants.LastSyncFileName);

	private async Task Reopen() {
		_repository.Dispose();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.Open(_root);
	}

	private static string Id() => Guid.NewGuid().ToString();

	private Page Row(string id, string title) {
		var values = new Dictionary<string, PropertyValue> {
			[Constants.TitlePropertyName] = new TitlePropertyValue { Title = [Text(title)] },
			[Constants.PageTypePropertyName] = new SelectPropertyValue { Select = new() { Name = "Page" } },
			[Constants.StatusPropertyName] = new SelectPropertyValue { Select = new() { Name = "Published" } },
			[Constants.PublishOnPropertyName] = new DatePropertyValue(),
			[Constants.ThemesPropertyName] = new MultiSelectPropertyValue { MultiSelect = [] },
			[Constants.TagsPropertyName] = new MultiSelectPropertyValue { MultiSelect = [] },
			[Constants.SlugPropertyName] = Rich(""),
			[Constants.SequencePropertyName] = new NumberPropertyValue { Number = 1 },
			[Constants.RootCategoryPropertyName] = Rich("Articles"),
			[Constants.Category1PropertyName] = Rich(""),
			[Constants.Category2PropertyName] = Rich(""),
			[Constants.Category3PropertyName] = Rich(""),
			[Constants.Category4PropertyName] = Rich(""),
			[Constants.Category5PropertyName] = Rich(""),
			[Constants.SummaryPropertyName] = Rich("Summary."),
			[Constants.AuthenticationPropertyName] = Rich(""),
			[Constants.CreatedByPropertyName] = new CreatedByPropertyValue(),
			[Constants.CreatedOnPropertyName] = new CreatedTimePropertyValue(),
			[Constants.EditedByPropertyName] = new LastEditedByPropertyValue(),
			[Constants.EditedOnPropertyName] = new LastEditedTimePropertyValue()
		};
		return new Page {
			Id = id, Parent = new DatasourceParent { DatabaseId = _databaseID, DataSourceId = _sourceID }, CreatedTime = Old, LastEditedTime = Old, Properties = values
		};
	}

	private static Page Plain(string id, string title, IParentOfPage parent, DateTime? edited = null) => new() {
		Id = id, Parent = parent, CreatedTime = Old, LastEditedTime = edited ?? Old,
		Properties = new Dictionary<string, PropertyValue> { ["title"] = new TitlePropertyValue { Title = [Text(title)] } }
	};

	private static ChildPageBlock ChildPage(string id, string parentID, string title, IParentOfBlock parent = null) => new() {
		Id = id, Parent = parent ?? new PageParent { PageId = parentID }, ChildPage = new() { Title = title }, CreatedTime = Old, LastEditedTime = Old
	};

	private static ToggleBlock Toggle(string id, IParentOfBlock parent) => new() {
		Id = id, Parent = parent, HasChildren = true, Toggle = new() { RichText = [Text("Toggle")] }, CreatedTime = Old, LastEditedTime = Old
	};

	private static ParagraphBlock Paragraph(string parentID, string text) => new() {
		Id = Id(), Parent = new PageParent { PageId = parentID }, Paragraph = new() { RichText = [Text(text)] }, CreatedTime = Old, LastEditedTime = Old
	};

	private static RichTextText Text(string value) => new() { PlainText = value, Text = new() { Content = value } };

	private static RichTextPropertyValue Rich(string value) => new() { RichText = [Text(value)] };

	private static T Clone<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));

	#region Inner Types

	/// <summary>Reaches the protected rule of the orchestrators.</summary>
	private abstract class MinuteProbe : SyncOrchestratorBase {
		private MinuteProbe() : base(null, null) {
		}

		public static bool SyncedInEditMinute(LocalNotionEditableResource resource) => WasSyncedInEditMinute(resource);
	}

	/// <summary>A Notion workspace in memory that answers the requests of a pull and records them.</summary>
	private sealed class FakeWorkspace : Notion.Client.IRestClient {
		private readonly Dictionary<string, Page> _pages = new();
		private readonly Dictionary<string, Database> _databases = new();
		private readonly Dictionary<string, string> _databaseBySource = new();
		private readonly Dictionary<string, List<IBlock>> _bodies = new();
		private readonly List<string> _requests = new();

		public string[] Requests => _requests.ToArray();

		public string[] PageReads => _requests.Where(request => request.StartsWith("GET /v1/pages/")).Select(request => request["GET /v1/pages/".Length..]).ToArray();

		public string[] BodyReads => _requests
			.Where(request => request.StartsWith("GET /v1/blocks/") && request.EndsWith("/children"))
			.Select(request => request["GET /v1/blocks/".Length..^"/children".Length])
			.ToArray();

		public string[] Queries => _requests
			.Where(request => request.StartsWith("POST /v1/data_sources/"))
			.Select(request => request["POST /v1/data_sources/".Length..^"/query".Length])
			.ToArray();

		public int Searches => _requests.Count(request => request == "POST /v1/search");

		public INotionClient CreateClient()
			=> new NotionClient(
				this, null, new DatabasesClient(this), new PagesClient(this), new SearchClient(this), null, new BlocksClient(this), null, null, new DataSourcesClient(this),
				null, null
			);

		public void AddPage(Page page) => _pages[page.Id] = page;

		public void AddDatabase(Database database, string sourceID) {
			_databases[database.Id] = database;
			_databaseBySource[sourceID] = database.Id;
		}

		public void SetBody(string ownerID, params IBlock[] blocks) => _bodies[ownerID] = blocks.ToList();

		public void Edit(string pageID, DateTime edited) => _pages[pageID].LastEditedTime = edited;

		public void EditDatabase(string databaseID, DateTime edited) => _databases[databaseID].LastEditedTime = edited;

		public void Move(string pageID, IParentOfPage parent, DateTime? edited) {
			_pages[pageID].Parent = parent;
			if (edited.HasValue)
				_pages[pageID].LastEditedTime = edited.Value;
		}

		public void RemoveRow(string pageID) => _pages.Remove(pageID);

		public void ClearRequests() => _requests.Clear();

		public Task<T> GetAsync<T>(
			string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default
		) {
			cancellationToken.ThrowIfCancellationRequested();
			_requests.Add("GET " + uri);
			var id = uri.Split('/')[3];
			if (uri.StartsWith("/v1/pages/") && _pages.TryGetValue(id, out var page))
				return Result<T>(Clone(page));
			if (uri.StartsWith("/v1/databases/") && _databases.TryGetValue(id, out var database))
				return Result<T>(Clone(database));
			if (uri.StartsWith("/v1/data_sources/") && _databaseBySource.TryGetValue(id, out var databaseID))
				return Result<T>(new DataSource {
					Id = id, Parent = new DatabaseParent { DatabaseId = databaseID }, Title = [], Description = [],
					Properties = new Dictionary<string, DataSourcePropertyConfig>(), LastEditedTime = Old
				});
			if (uri.StartsWith("/v1/blocks/") && uri.EndsWith("/children"))
				return Result<T>(new RetrieveChildrenResponse { Results = _bodies.TryGetValue(id, out var body) ? body.ToList() : [], HasMore = false });
			if (uri.StartsWith("/v1/blocks/")) {
				var block = _bodies.Values.SelectMany(blocks => blocks).FirstOrDefault(candidate => candidate.Id == id);
				if (block != null)
					return Result<T>(block);
			}
			throw new InvalidOperationException("Unexpected fixture request: " + uri);
		}

		public Task<T> PostAsync<T>(
			string uri, object body, IEnumerable<KeyValuePair<string, string>> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, IBasicAuthenticationParameters basicAuthenticationParameters = null,
			CancellationToken cancellationToken = default
		) {
			cancellationToken.ThrowIfCancellationRequested();
			_requests.Add("POST " + uri);
			if (uri == "/v1/search") {
				// Everything the integration sees, newest first.
				var results = _pages.Values.Select(page => (ISearchResponseObject)Clone(page)).OrderByDescending(result => ((Page)result).LastEditedTime).ToList();
				return Result<T>(new SearchResponse { Results = results, HasMore = false });
			}
			if (uri.StartsWith("/v1/data_sources/") && uri.EndsWith("/query")) {
				var sourceID = uri.Split('/')[3];
				var rows = _pages.Values.Where(page => page.Parent is DatasourceParent parent && parent.DataSourceId == sourceID);
				return Result<T>(new QueryDataSourceResponse { Results = rows.Select(page => (IQueryDataSourceResponseObject)Clone(page)).ToList(), HasMore = false });
			}
			throw new InvalidOperationException("Unexpected fixture request: " + uri);
		}

		public Task<T> PostAsync<T>(
			string uri, ISendFileUploadFormDataParameters formData, IEnumerable<KeyValuePair<string, string>> queryParams = null,
			IDictionary<string, string> headers = null, JsonSerializerSettings serializerSettings = null,
			IBasicAuthenticationParameters basicAuthenticationParameters = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No upload expected.");

		public Task<T> PatchAsync<T>(
			string uri, object body, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No PATCH expected.");

		public Task<T> DeleteAsync<T>(
			string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No DELETE expected.");

		public Task DeleteAsync(
			string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No DELETE expected.");

		private static Task<T> Result<T>(object value) => Task.FromResult((T)value);
	}

	#endregion

}
