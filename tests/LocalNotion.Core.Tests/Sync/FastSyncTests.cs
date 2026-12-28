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
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;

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
public partial class FastSyncTests {
	// The members of the record of a page that its author made full width and whose cover the author moved, as Notion writes them.
	private const string FullWidthRecord =
		"""{ "space_id": "5b1d2c3e-0000-4000-8000-000000000001", "format": { "page_full_width": true, "page_cover_position": 0.4 } }""";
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
	private NotionWorkspaceFixture _workspace;

	[SetUp]
	public async Task SetUp() {
		// A private repository and a workspace in memory, without credentials.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-fast-sync-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID);
		var utcNow = DateTime.UtcNow;
		_now = new DateTime(utcNow.Year, utcNow.Month, utcNow.Day, utcNow.Hour, utcNow.Minute, 0, DateTimeKind.Utc);
		_workspace = new NotionWorkspaceFixture();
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
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" },
				CreatedTime = Old, LastEditedTime = Old });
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

	/// <summary>Nothing changed: the rows of the database and of the database that a page shows are listed and the search made, and no page is read.</summary>
	[Test]
	public async Task UnchangedWorkspaceReadsNoPage() {
		var recorded = _repository.GetDatabaseSyncTime(_databaseID);
		var downloads = await Pull();
		Assert.That(_workspace.PageReads, Is.Empty);
		Assert.That(_workspace.BodyReads, Is.Empty);
		Assert.That(_workspace.Queries, Is.EqualTo(new[] { _sourceID, _childSource }));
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
		Assert.That(_workspace.Queries, Is.EqualTo(new[] { _sourceID, _childSource }), "The rows of a child database are listed once.");
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _childRow, _childDatabase, _embedded, _row1 }));
	}

	/// <summary>A page that the editor moved from one row to another gets its new parent, and the pages of both places are rendered again.</summary>
	[Test]
	public async Task PageMovedBetweenRowsGetsItsNewParent() {
		// The editor's Move to changes the edit times of the page and of both parents.
		_workspace.Move(_deeper, new PageParent { PageId = _row2 }, _now);
		_workspace.Edit(_embedded, _now);
		_workspace.SetBody(_embedded, Toggle(_toggle, new PageParent { PageId = _embedded }),
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" },
				CreatedTime = Old, LastEditedTime = Old });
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
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" },
				CreatedTime = Old, LastEditedTime = Old });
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
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }),
			Toggle(toggle, new PageParent { PageId = _row2 }));
		_workspace.SetBody(toggle, ChildPage(page, toggle, "Toggled", new BlockParent { BlockId = toggle }));
		await Pull();
		Assert.That(_repository.Resources.GetPage(page).ParentResourceID, Is.EqualTo(_row2));
		Assert.That(_workspace.Requests, Does.Contain("GET /v1/blocks/" + toggle));
	}

	/// <summary>A row that the database no longer lists is removed with the pages below it.</summary>
	[Test]
	public async Task DeletedRowIsRemoved() {
		_workspace.Remove(_row1);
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

	/// <summary>
	/// The first fast pull with Notion's private API takes over the version of everything the repository holds below the database, and reads no page
	/// for it: without a recorded version an object counts as changed only when it was edited in the minute of the last pull or later.
	/// </summary>
	[Test]
	public async Task FirstPullWithThePrivateApiRecordsTheVersionsAndReadsNoPage() {
		await Pull(Records());
		Assert.That(_workspace.PageReads, Is.Empty);
		Assert.That(
			new[] { _row1, _row2, _embedded, _deeper, _inToggle, _childDatabase, _childSource, _childRow }.Select(id => _repository.GetObjectVersion(id)),
			Is.All.EqualTo(3)
		);
		Assert.That(_repository.GetObjectVersion(_databaseID), Is.Null, "The database of the pull is compared by its header, not by a version.");
	}

	/// <summary>
	/// An edit that Notion's search has not indexed yet is missed by a pull through the official API alone. The version of the page tells of it, and
	/// the page is pulled with the pages that show it.
	/// </summary>
	[Test]
	public async Task EditThatTheSearchMissedIsPulledByItsVersion() {
		// The versions are recorded, then a page is edited and the search does not find the edit.
		var records = Records();
		await Pull(records);
		_workspace.Edit(_deeper, _now);
		_workspace.SearchFindsEdits = false;
		records.SetBlock(_deeper, 4, _now);
		await Pull();
		Assert.That(_workspace.PageReads, Is.Empty, "The official API alone cannot tell of the edit.");

		// The pull that asks for the versions reads the page and its body, renders what shows it again, and records the new version.
		var downloads = await Pull(records);
		Assert.That(_workspace.BodyReads, Is.EqualTo(new[] { _deeper }));
		Assert.That(_workspace.PageReads, Is.SupersetOf(new[] { _deeper, _embedded, _row1 }));
		Assert.That(_workspace.PageReads, Does.Not.Contain(_row2));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _deeper, _embedded, _row1 }));
		Assert.That(_repository.GetObjectVersion(_deeper), Is.EqualTo(4));

		// With the version recorded, the next pull has nothing to read.
		_workspace.ClearRequests();
		await Pull(records);
		Assert.That(_workspace.PageReads, Is.Empty);
	}

	/// <summary>
	/// A row whose version changed is read again in full although the database lists it with the edit time that the repository holds. Notion
	/// stamps an edit to the minute, so a second edit in a minute leaves the time as it was.
	/// </summary>
	[Test]
	public async Task RowWhoseVersionChangedIsPulled() {
		var records = Records();
		await Pull(records);
		records.SetBlock(_row2, 4, Old);
		var downloads = await Pull(records);
		Assert.That(_workspace.BodyReads, Does.Contain(_row2));
		Assert.That(_workspace.BodyReads, Does.Not.Contain(_row1));
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_row2));
		Assert.That(downloads.Select(resource => resource.ID), Does.Not.Contain(_row1));
		Assert.That(_repository.GetObjectVersion(_row2), Is.EqualTo(4));
	}

	/// <summary>A page below a row whose version changed is read again in full although its edit time stayed, and the pages that show it are not.</summary>
	[Test]
	public async Task EmbeddedPageWhoseVersionChangedIsReadAgain() {
		var records = Records();
		await Pull(records);
		records.SetBlock(_deeper, 4, Old);
		await Pull(records);
		Assert.That(_workspace.BodyReads, Is.EqualTo(new[] { _deeper }));
		Assert.That(_repository.GetObjectVersion(_deeper), Is.EqualTo(4));
	}

	/// <summary>
	/// A child database is read and listed again when the version of its block changed, and when the version of its data source did, although its
	/// edit time stayed.
	/// </summary>
	[TestCase(true, TestName = "ChildDatabaseWhoseVersionChangedIsListedAgain")]
	[TestCase(false, TestName = "ChildDatabaseWhoseDataSourceVersionChangedIsListedAgain")]
	public async Task ChildDatabaseWhoseVersionChangedIsListedAgain(bool ofTheDatabase) {
		// The database gets another title and either record changes, and the edit times stay as they were.
		var records = Records();
		await Pull(records);
		_workspace.ClearRequests();
		_workspace.AddDatabase(new Database {
			Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, Title = [Text("Renamed")], Description = [], CreatedTime = Old,
			LastEditedTime = Old, DataSources = [new DataSourceReferenceResponse { DataSourceId = _childSource }]
		}, _childSource);
		if (ofTheDatabase)
			records.SetBlock(_childDatabase, 4, Old);
		else
			records.SetCollection(_childSource, 4);
		await Pull(records);

		// The rows of the child database are listed beside those of the database, the repository holds it as Notion has it now, and the new
		// version is recorded.
		Assert.That(_workspace.Queries, Is.EquivalentTo(new[] { _sourceID, _childSource }));
		Assert.That(_repository.Resources.TryGetDatabase(_childDatabase, out var held), Is.True);
		Assert.That(held.Title, Is.EqualTo("Renamed"));
		Assert.That(_repository.GetObjectVersion(ofTheDatabase ? _childDatabase : _childSource), Is.EqualTo(4));
	}

	/// <summary>
	/// A page that Notion's records put in the trash and that the official API no longer returns is removed, and the pages that showed it are
	/// rendered again. Nothing else tells of it: the page that held it kept its edit time.
	/// </summary>
	[Test]
	public async Task PageThatNotionNoLongerHasIsRemoved() {
		// The page is gone from the workspace and from the body of the page that held it, whose record and edit time stayed as they were.
		var records = Records();
		await Pull(records);
		_workspace.Remove(_deeper);
		_workspace.SetBody(_embedded, Toggle(_toggle, new PageParent { PageId = _embedded }),
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" },
				CreatedTime = Old, LastEditedTime = Old });
		records.SetBlock(_deeper, 4, _now, alive: false);
		var downloads = await Pull(records);

		// It leaves the repository, and the page that showed it is read again in full, which no longer leads to it.
		Assert.That(_repository.Resources.Contains(_deeper), Is.False);
		Assert.That(_repository.Resources.Contains(_embedded), Is.True);
		Assert.That(_workspace.BodyReads, Does.Contain(_embedded));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _embedded, _row1 }));
	}

	/// <summary>A page in Notion's trash that the official API still returns is removed as well, since it is no longer part of the site.</summary>
	[Test]
	public async Task PageInTheTrashIsRemoved() {
		// Notion no longer lists a page in the trash among the blocks of the page that held it.
		var records = Records();
		await Pull(records);
		_workspace.Trash(_deeper);
		_workspace.SetBody(_embedded, Toggle(_toggle, new PageParent { PageId = _embedded }),
			new ChildDatabaseBlock { Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, ChildDatabase = new() { Title = "Gallery" },
				CreatedTime = Old, LastEditedTime = Old });
		records.SetBlock(_deeper, 4, _now, alive: false);
		await Pull(records);
		Assert.That(_repository.Resources.Contains(_deeper), Is.False);
		Assert.That(_repository.Resources.Contains(_embedded), Is.True);
	}

	/// <summary>
	/// A row in Notion's trash whose version changed is left to the listing of the rows, which removes it. The official API still returns the row by
	/// its ID, and a pull of it would bring it back.
	/// </summary>
	[Test]
	public async Task RowInTheTrashWhoseVersionChangedIsRemoved() {
		// The row goes to the trash, which its record tells with a new version.
		var records = Records();
		await Pull(records);
		_workspace.ClearRequests();
		_workspace.Trash(_row2);
		records.SetBlock(_row2, 4, _now, alive: false);
		await Pull(records);

		// The database no longer lists the row, so it leaves the repository and its body is not read.
		Assert.That(_repository.Resources.Contains(_row2), Is.False);
		Assert.That(_workspace.BodyReads, Does.Not.Contain(_row2));
	}

	/// <summary>
	/// A changed page whose pull failed keeps the version that the repository recorded, so the next pull finds it changed again. The versions of
	/// everything else are recorded.
	/// </summary>
	[Test]
	public async Task ChangeWhosePullFailedKeepsItsRecordedVersion() {
		// Two pages changed. Notion returns one of them to the search for changes, and fails when the pull reads it.
		var records = Records();
		await Pull(records);
		_workspace.Edit(_deeper, _now);
		_workspace.Edit(_inToggle, _now);
		_workspace.SearchFindsEdits = false;
		records.SetBlock(_deeper, 4, _now);
		records.SetBlock(_inToggle, 5, _now);
		var reads = 0;
		_workspace.Requesting = request => {
			if (request == "GET /v1/pages/" + _deeper && ++reads == 2)
				throw new InvalidOperationException("Notion did not answer.");
		};
		var orchestrator = new FastSyncOrchestrator(new NotionGateway(_workspace.CreateClient(), records), _repository);
		await orchestrator.DownloadDatabaseAsync(_databaseID, null, new DownloadOptions { Render = false, FaultTolerant = true });
		await _repository.SaveAsync();

		// The failure is reported, the page that failed keeps its version and the other has its new one.
		Assert.That(orchestrator.Failures, Is.Not.Empty);
		Assert.That(_repository.GetObjectVersion(_deeper), Is.EqualTo(3));
		Assert.That(_repository.GetObjectVersion(_inToggle), Is.EqualTo(5));

		// Once Notion answers, the next pull reads the page that failed and records its version.
		_workspace.Requesting = _ => { };
		_workspace.ClearRequests();
		await Pull(records);
		Assert.That(_workspace.BodyReads, Is.EqualTo(new[] { _deeper }));
		Assert.That(_repository.GetObjectVersion(_deeper), Is.EqualTo(4));
	}

	/// <summary>
	/// A view of a child database tells an edit by its author through the version of its record alone. The views of that database are
	/// read again, its rows are left alone, and the pages that show the database are handed on for drawing.
	/// </summary>
	[Test]
	public async Task EditedViewOfAChildDatabaseReadsItsViewsAgain() {
		// The child database gets a view, which the pull of the changed database records at the version of its record.
		var view = ChildView();
		_workspace.AddView(_childDatabase, view, [_childRow]);
		var records = Records();
		records.SetBlock(_childDatabase, 3, Old, json: "{ \"view_ids\": [\"" + view.Id + "\"] }");
		records.SetView(view.Id, 4);
		_workspace.EditDatabase(_childDatabase, _now);
		_workspace.EditDataSource(_childSource, _now);
		await Pull(records);
		Assert.That(ChildViews().Single().Version, Is.EqualTo(4));

		// The author renames the view, which neither the search nor an edit time tells.
		view.Name = "Renamed";
		records.SetView(view.Id, 5);
		_workspace.SearchFindsEdits = false;
		_workspace.ClearRequests();
		var downloads = await Pull(records);

		// The view is recorded as it is now, without reading a page.
		Assert.That(ChildViews().Single().Name, Is.EqualTo("Renamed"));
		Assert.That(ChildViews().Single().Version, Is.EqualTo(5));
		Assert.That(_workspace.PageReads.Where(id => id == _childRow), Is.Empty);
		Assert.That(_workspace.BodyReads, Is.Empty);
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _childDatabase, _embedded, _row1 }));

		// The next pull finds nothing changed.
		_workspace.ClearRequests();
		Assert.That(await Pull(records), Is.Empty);
		Assert.That(_workspace.ViewRequests, Is.Empty);
	}

	/// <summary>A changed row of a child database can stand elsewhere in its views, so they are read again with the pull of the row.</summary>
	[Test]
	public async Task ChangedRowOfAChildDatabaseReadsItsViewsAgain() {
		// The child database has a view that shows its row. The row is edited, and the view's filter no longer lets it through.
		var view = ChildView();
		_workspace.AddView(_childDatabase, view, [_childRow]);
		_workspace.EditDatabase(_childDatabase, _now);
		_workspace.EditDataSource(_childSource, _now);
		await Pull();
		Assert.That(ChildViews().Single().Rows, Is.EqualTo(new[] { _childRow }));
		_workspace.Edit(_childRow, _now.AddMinutes(1));
		_workspace.SetViewRows(view.Id, []);
		await Pull();

		// The view is recorded without the row.
		Assert.That(ChildViews().Single().Rows, Is.Empty);
	}

	/// <summary>A private API that fails does not fail the pull, which goes on with what the official API tells and records no version.</summary>
	[Test]
	public async Task FailingPrivateApiPullsThroughTheOfficialApiAlone() {
		var records = Records();
		records.Failure = new InvalidOperationException("The token has expired.");
		_workspace.Edit(_row2, _now);
		await Pull(records);
		Assert.That(_workspace.PageReads, Is.EqualTo(new[] { _row2 }));
		Assert.That(_repository.GetObjectVersion(_row2), Is.Null);
	}

	/// <summary>What the private API tells of a block is stored with the block, and a reopened repository reads it back.</summary>
	[Test]
	public async Task WhatThePrivateApiTellsOfABlockIsStoredWithIt() {
		// A new repository pulls a row whose paragraph Notion shows at a width of its own.
		var paragraph = Paragraph(_row2, "Row two text.");
		_workspace.SetBody(_row2, paragraph, Toggle(_row2Toggle, new PageParent { PageId = _row2 }));
		var records = Records();
		records.SetBlock(paragraph.Id, 9, Old, json: """{ "space_id": "5b1d2c3e-0000-4000-8000-000000000001", "format": { "block_width": 480, "block_alignment": "center" } }""");
		_repository.Dispose();
		Directory.Delete(_root, true);
		Directory.CreateDirectory(_root);
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID);
		await Pull(records);
		await Reopen();

		// The stored block has its version, its workspace and its format.
		Assert.That(_repository.Objects.TryGet(LocalNotionHelper.SanitizeObjectID(paragraph.Id), out var stored), Is.True);
		var block = (ParagraphBlock)stored;
		Assert.That(block.Version, Is.EqualTo(9));
		Assert.That(block.SpaceId, Is.EqualTo("5b1d2c3e-0000-4000-8000-000000000001"));
		Assert.That(block.Format.Width, Is.EqualTo(480));
		Assert.That(block.Format.Alignment, Is.EqualTo("center"));
	}

	/// <summary>
	/// An author who changes the width of a page or moves its cover may change nothing that the official API tells. The version of the page's
	/// record tells of it, and the pull stores the page as Notion presents it now, also when the author took a setting back.
	/// </summary>
	[Test]
	public async Task FormatThatChangedAloneIsFoundByItsVersion() {
		// The versions are recorded, then the author makes a row full width and moves its cover. Its edit time stays.
		var records = Records();
		await Pull(records);
		records.SetBlock(_row2, 4, Old, json: FullWidthRecord);
		await Pull(records);

		// The row has both settings.
		var stored = (Page)_repository.Objects.Get(_row2);
		Assert.That(stored.Format.FullWidth, Is.True);
		Assert.That(stored.Format.CoverPosition, Is.EqualTo(0.4));

		// The author takes both back, after which the row has neither.
		records.SetBlock(_row2, 5, Old, json: """{ "space_id": "5b1d2c3e-0000-4000-8000-000000000001" }""");
		await Pull(records);
		stored = (Page)_repository.Objects.Get(_row2);
		Assert.That(stored.Format, Is.Null);
		Assert.That(stored.SpaceId, Is.EqualTo("5b1d2c3e-0000-4000-8000-000000000001"));
	}

	/// <summary>
	/// A column that joins or leaves the database changes every row and stamps none of them, and the change of the database has a fast pull go
	/// through everything. Each row takes its new properties and keeps how Notion presents it, whether or not the private API can be asked.
	/// </summary>
	[Test]
	public async Task RowKeepsItsFormatWhenTheColumnsOfTheDatabaseChange([Values] bool withPrivateApi) {
		// The row is full width with its cover moved.
		var records = Records();
		await Pull(records);
		records.SetBlock(_row2, 4, Old, json: FullWidthRecord);
		await Pull(records);

		// The database gets a column, which stamps the database alone.
		var row = Row(_row2, "Row two");
		row.Properties["Budget"] = Rich("");
		_workspace.AddPage(row);
		_workspace.EditDatabase(_databaseID, _now);
		_workspace.ClearRequests();
		await Pull(withPrivateApi ? records : null);

		// The row has the column without its body being read, and is presented as before.
		var stored = (Page)_repository.Objects.Get(_row2);
		Assert.That(stored.Properties.Keys, Does.Contain("Budget"));
		Assert.That(_workspace.BodyReads, Is.Empty);
		Assert.That(stored.SpaceId, Is.EqualTo("5b1d2c3e-0000-4000-8000-000000000001"));
		Assert.That(stored.Format?.FullWidth, Is.True);
		Assert.That(stored.Format?.CoverPosition, Is.EqualTo(0.4));
	}

	/// <summary>The versions are kept in the LASTSYNC file beside the sync times, not in the registry, and a reopened repository reads them from there.</summary>
	[Test]
	public async Task VersionsAreKeptInTheLastSyncFile() {
		await Pull(Records());
		var file = Newtonsoft.Json.Linq.JObject.Parse(await File.ReadAllTextAsync(LastSyncFile));
		Assert.That((long)file["versions"][LocalNotionHelper.SanitizeObjectID(_deeper)], Is.EqualTo(3));
		Assert.That(await File.ReadAllTextAsync(RegistryFile), Does.Not.Contain("versions"));
		await Reopen();
		Assert.That(_repository.GetObjectVersion(_deeper), Is.EqualTo(3));
	}

	/// <summary>A recorded version is found by the ID of its object however the ID is written, with dashes or without and in either case.</summary>
	[Test]
	public async Task VersionIsFoundHoweverTheIdIsWritten() {
		// Notion writes an ID with dashes in an object and without them in an address.
		await Pull(Records());
		Assert.That(_repository.GetObjectVersion(_deeper.Replace("-", "").ToUpperInvariant()), Is.EqualTo(3));
	}

	/// <summary>A repository that is pulled without the private API records no version, and its LASTSYNC file does not mention them.</summary>
	[Test]
	public async Task WithoutThePrivateApiNoVersionIsRecorded() {
		await Pull();
		Assert.That(_repository.GetObjectVersion(_deeper), Is.Null);
		Assert.That(await File.ReadAllTextAsync(LastSyncFile), Does.Not.Contain("versions"));
	}

	/// <summary>A pull of a single page does not touch the record of the database's sync.</summary>
	[Test]
	public async Task SinglePagePullLeavesTheRecord() {
		var recorded = _repository.GetDatabaseSyncTime(_databaseID);
		await new FastSyncOrchestrator(_workspace.CreateGateway(), _repository)
			.DownloadPageAsync(_row1, null, new DownloadOptions { Render = false, FaultTolerant = false });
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

	// Pulls the database fast, through the official API alone or with the records of the private API as well.
	private async Task<LocalNotionResource[]> Pull(PrivateNotionFixture records = null) {
		var orchestrator = new FastSyncOrchestrator(records is null ? _workspace.CreateGateway() : new NotionGateway(_workspace.CreateClient(), records), _repository);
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

	// The records of the private API for everything below the database, each at version 3 and as old as the workspace.
	private PrivateNotionFixture Records() {
		var records = new PrivateNotionFixture();
		foreach (var id in new[] { _row1, _row2, _embedded, _deeper, _inToggle, _childDatabase, _childRow })
			records.SetBlock(id, 3, Old);
		records.SetCollection(_childSource, 3);
		return records;
	}

	// A gallery view of the child database, as Notion returns it.
	private View ChildView() => new() {
		Id = Id(), Name = "Cards", Type = ViewType.Gallery, DataSourceId = _childSource, Parent = new DatabaseParent { DatabaseId = _childDatabase },
		CreatedTime = Old, LastEditedTime = Old
	};

	// The views that the repository recorded of the child database.
	private View[] ChildViews()
		=> ((Database)_repository.Objects.Get(_childDatabase)).Views;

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

	#region Inner Types

	/// <summary>Reaches the protected rule of the orchestrators.</summary>
	private abstract class MinuteProbe : SyncOrchestratorBase {
		private MinuteProbe() : base(null, null) {
		}

		public static bool SyncedInEditMinute(LocalNotionEditableResource resource) => WasSyncedInEditMinute(resource);
	}

	#endregion

}
