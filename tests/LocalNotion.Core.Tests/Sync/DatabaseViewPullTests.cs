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
using System.Threading.Tasks;
using LocalNotion.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// A pull records the views of a database with the database: their layout and configuration, and the pages each shows in its own
/// order. The workspace in memory holds a database with three rows and the views a case gives it. Views are an addition, so a
/// workspace that tells none leaves the pull as it was. A fast pull reads the views again when a row changed, and with Notion's
/// private API also when the author changed, added or removed a view, which only the versions of its records tell.
/// </summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class DatabaseViewPullTests {
	private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private readonly string _databaseID = Id();
	private readonly string _sourceID = Id();
	private readonly string _row1 = Id();
	private readonly string _row2 = Id();
	private readonly string _row3 = Id();
	private string _root;
	private ILocalNotionRepository _repository;
	private NotionWorkspaceFixture _workspace;

	/// <summary>Creates a private repository and the workspace in memory, without credentials.</summary>
	[SetUp]
	public async Task SetUp() {
		// The repository starts empty.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-view-pull-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		_repository = await LocalNotionRepository.CreateNew(_root);

		// The workspace holds one database with three rows.
		_workspace = new NotionWorkspaceFixture();
		_workspace.AddDatabase(new Database {
			Id = _databaseID, Parent = new WorkspaceParent(), Title = [Text("Tasks")], Description = [], CreatedTime = Old, LastEditedTime = Old,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = _sourceID }]
		}, _sourceID);
		foreach (var (id, title) in new[] { (_row1, "One"), (_row2, "Two"), (_row3, "Three") })
			_workspace.AddPage(new Page {
				Id = id, Parent = new DatasourceParent { DatabaseId = _databaseID, DataSourceId = _sourceID }, CreatedTime = Old, LastEditedTime = Old,
				Properties = new Dictionary<string, PropertyValue> { ["Name"] = new TitlePropertyValue { Title = [Text(title)] } }
			});
	}

	/// <summary>Removes the repository's folder.</summary>
	[TearDown]
	public void TearDown() {
		// Only a folder this fixture created is deleted.
		_repository?.Dispose();
		if (!Directory.Exists(_root))
			return;
		var path = Path.GetFullPath(_root);
		Assert.That(Path.GetFileName(path), Does.StartWith("localnotion-view-pull-"));
		Directory.Delete(path, recursive: true);
	}

	/// <summary>The views are recorded with the database in the order of its tabs, each with its configuration and the pages it shows.</summary>
	[Test]
	public async Task ViewsAreRecordedInTabOrderWithTheirPages() {
		// A table that shows every row in its own order with one sized column, and a gallery that shows one row.
		var table = View("All", ViewType.Table, new TableViewConfiguration {
			Properties = [new ViewPropertyConfiguration { PropertyId = "title", PropertyName = "Name", Visible = true, Width = 320 }], WrapCells = true
		});
		table.Filter = JToken.Parse("""{ "property": "Done", "checkbox": { "equals": false } }""");
		table.Sorts = [new ViewSort { Property = "Name", Direction = "descending" }];
		var gallery = View("Cards", ViewType.Gallery, new GalleryViewConfiguration { Cover = new ViewCover { Type = "page_cover" }, CoverSize = "large" });
		_workspace.AddView(_databaseID, table, [_row2, _row1, _row3]);
		_workspace.AddView(_databaseID, gallery, [_row3]);
		await Pull();

		// Both views are on the stored database, in order, with the pages each shows.
		var views = StoredViews();
		Assert.That(views.Select(view => view.Name), Is.EqualTo(new[] { "All", "Cards" }));
		Assert.That(views[0].Rows, Is.EqualTo(new[] { _row2, _row1, _row3 }));
		Assert.That(views[1].Rows, Is.EqualTo(new[] { _row3 }));

		// What a view says beyond its look is kept as well: its data source, its filter and its sorts.
		Assert.That(views[0].DataSourceId, Is.EqualTo(_sourceID));
		Assert.That((string)views[0].Filter["property"], Is.EqualTo("Done"));
		Assert.That(views[0].Sorts.Single().Direction, Is.EqualTo("descending"));

		// The configuration has the class of the layout and its members.
		var tableConfiguration = (TableViewConfiguration)views[0].Configuration;
		Assert.That(tableConfiguration.Properties.Single().Width, Is.EqualTo(320));
		Assert.That(tableConfiguration.WrapCells, Is.True);
		var galleryConfiguration = (GalleryViewConfiguration)views[1].Configuration;
		Assert.That(galleryConfiguration.Cover.Type, Is.EqualTo("page_cover"));
		Assert.That(galleryConfiguration.CoverSize, Is.EqualTo("large"));
	}

	/// <summary>A repository that is opened again reads the views back as they were recorded.</summary>
	[Test]
	public async Task RecordedViewsSurviveReopeningTheRepository() {
		// Pull a board grouped by a status, then open the repository again.
		var board = View("Board", ViewType.Board, new BoardViewConfiguration {
			GroupBy = new ViewGroupBy { Type = "status", PropertyId = "s%3At", PropertyName = "State", Sort = new ViewGroupSort { Type = "manual" } },
			CardLayout = "compact"
		});
		_workspace.AddView(_databaseID, board, [_row3, _row1]);
		await Pull();
		_repository.Dispose();
		_repository = await LocalNotionRepository.Open(_root);

		// The view, its typed configuration and its pages are read from the files.
		var view = StoredViews().Single();
		Assert.That(view.Type, Is.EqualTo(ViewType.Board));
		Assert.That(view.Rows, Is.EqualTo(new[] { _row3, _row1 }));
		var configuration = (BoardViewConfiguration)view.Configuration;
		Assert.That(configuration.GroupBy.PropertyName, Is.EqualTo("State"));
		Assert.That(configuration.GroupBy.Sort.Type, Is.EqualTo("manual"));
		Assert.That(configuration.CardLayout, Is.EqualTo("compact"));
	}

	/// <summary>The pages of a view are read part by part, and the query Notion kept for them is deleted afterwards.</summary>
	[Test]
	public async Task ThePagesOfAViewAreReadInPartsAndTheQueryIsDeleted() {
		// Notion returns two pages a part, so three pages take two parts.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row3, _row2, _row1]);
		_workspace.ViewQueryPartSize = 2;
		await Pull();

		// Every page is recorded in order. The view was listed, read and queried, the second part fetched and the query deleted.
		Assert.That(StoredViews().Single().Rows, Is.EqualTo(new[] { _row3, _row2, _row1 }));
		Assert.That(_workspace.ViewRequests, Is.EqualTo(new[] {
			"GET /v1/views",
			"GET /v1/views/" + view.Id,
			"POST /v1/views/" + view.Id + "/queries",
			"GET /v1/views/" + view.Id + "/queries/query-1",
			"DELETE /v1/views/" + view.Id + "/queries/query-1"
		}));
	}

	/// <summary>A dashboard shows other views and has no data source, so no pages are asked for it.</summary>
	[Test]
	public async Task ADashboardIsRecordedWithoutPages() {
		// A dashboard with one widget.
		var dashboard = View("Overview", ViewType.Dashboard, new DashboardViewConfiguration {
			Rows = [new ViewDashboardRow { Id = "row-1", Widgets = [new ViewDashboardWidget { Id = "widget-1", ViewId = "view-9", Width = 12 }] }]
		});
		dashboard.DataSourceId = null;
		_workspace.AddView(_databaseID, dashboard, null);
		await Pull();

		// The dashboard is recorded with its widget, and no query was made.
		var view = StoredViews().Single();
		Assert.That(view.Rows, Is.Null);
		Assert.That(((DashboardViewConfiguration)view.Configuration).Rows.Single().Widgets.Single().ViewId, Is.EqualTo("view-9"));
		Assert.That(_workspace.ViewRequests, Has.None.Contains("/queries"));
	}

	/// <summary>A view whose pages Notion does not tell is recorded without them, and the other views keep theirs.</summary>
	[Test]
	public async Task AViewWhosePagesCannotBeReadIsRecordedWithoutThem() {
		// Notion answers "not found" to the query of the first view.
		_workspace.AddView(_databaseID, View("Broken", ViewType.Table, null), null);
		_workspace.AddView(_databaseID, View("Working", ViewType.List, null), [_row1]);
		await Pull();

		// Both views are recorded, the first without pages.
		var views = StoredViews();
		Assert.That(views.Select(view => view.Name), Is.EqualTo(new[] { "Broken", "Working" }));
		Assert.That(views[0].Rows, Is.Null);
		Assert.That(views[1].Rows, Is.EqualTo(new[] { _row1 }));
	}

	/// <summary>A database without views is recorded as having none, which is not the same as views that were never read.</summary>
	[Test]
	public async Task ADatabaseWithoutViewsIsRecordedAsHavingNone() {
		// The workspace lists no view for the database.
		await Pull();

		// The stored database says that it has no views.
		Assert.That(StoredViews(), Is.Empty);
	}

	/// <summary>
	/// A pull in which neither the database nor a row changed does not read the views again. It asks only for the pages of the first
	/// view, whose order is the order of the rows and can change without anything else changing.
	/// </summary>
	[Test]
	public async Task AnUnchangedDatabaseIsAskedOnlyForTheOrderOfItsFirstView() {
		// Pull once, then again with nothing changed.
		var first = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, first, [_row1, _row2, _row3]);
		_workspace.AddView(_databaseID, View("Cards", ViewType.Gallery, null), [_row3, _row2, _row1]);
		await Pull();
		_workspace.ClearRequests();
		var downloads = await Pull();

		// Every view request is of the query of the first view, the database is not handed on for drawing again, and the recorded views are still there.
		Assert.That(_workspace.ViewRequests, Is.Not.Empty);
		Assert.That(_workspace.ViewRequests, Has.All.Contain($"/v1/views/{first.Id}/queries"));
		Assert.That(downloads.Select(resource => resource.ID), Has.None.EqualTo(_databaseID));
		Assert.That(StoredViews().Select(view => view.Rows), Is.EqualTo(new[] { new[] { _row1, _row2, _row3 }, new[] { _row3, _row2, _row1 } }));
	}

	/// <summary>A row that changed can stand elsewhere in a view, so the views are read again and the database is drawn again.</summary>
	[Test]
	public async Task AChangedRowReadsTheViewsAgain() {
		// Pull once, then edit a row, which moves it to the front of the view.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row1, _row2, _row3]);
		await Pull();
		_workspace.Edit(_row3, Old.AddDays(1));
		_workspace.SetViewRows(view.Id, [_row3, _row1, _row2]);
		var downloads = await Pull();

		// The new order is recorded, and the database is among what the pull hands on for drawing.
		Assert.That(StoredViews().Single().Rows, Is.EqualTo(new[] { _row3, _row1, _row2 }));
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_databaseID));
	}

	/// <summary>Each row takes its place among the rows of the database from the first view, whatever the other views show.</summary>
	[Test]
	public async Task RowsTakeTheirPlacesFromTheFirstView() {
		// The first view orders the rows, and a second one shows them otherwise.
		_workspace.AddView(_databaseID, View("All", ViewType.Table, null), [_row2, _row1, _row3]);
		_workspace.AddView(_databaseID, View("Cards", ViewType.Gallery, null), [_row3, _row2, _row1]);
		await Pull();

		// The places are counted from one.
		Assert.That(Sequence(_row2), Is.EqualTo(1));
		Assert.That(Sequence(_row1), Is.EqualTo(2));
		Assert.That(Sequence(_row3), Is.EqualTo(3));
	}

	/// <summary>A row that the first view leaves out has no place.</summary>
	[Test]
	public async Task ARowTheFirstViewLeavesOutHasNoPlace() {
		// The first view filters a row away.
		_workspace.AddView(_databaseID, View("Some", ViewType.Table, null), [_row3, _row1]);
		await Pull();

		// The rows it shows are counted, the other is not.
		Assert.That(Sequence(_row3), Is.EqualTo(1));
		Assert.That(Sequence(_row1), Is.EqualTo(2));
		Assert.That(Sequence(_row2), Is.Null);
	}

	/// <summary>Dragging a row changes neither the row nor the database, so a pull asks for the order of the first view every time.</summary>
	[Test]
	public async Task ADraggedRowTakesItsNewPlaceThoughNothingElseChanged() {
		// Pull once, then drag the last row to the front.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row1, _row2, _row3]);
		await Pull();
		_workspace.SetViewRows(view.Id, [_row3, _row1, _row2]);
		var downloads = await Pull();

		// The rows have their new places, the order is recorded, and the database is handed on for drawing again.
		Assert.That(Sequence(_row3), Is.EqualTo(1));
		Assert.That(Sequence(_row1), Is.EqualTo(2));
		Assert.That(Sequence(_row2), Is.EqualTo(3));
		Assert.That(StoredViews().Single().Rows, Is.EqualTo(new[] { _row3, _row1, _row2 }));
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_databaseID));
	}

	/// <summary>A row that is pulled again keeps its place.</summary>
	[Test]
	public async Task ARowPulledAgainKeepsItsPlace() {
		// Pull once, then edit a row that stays where it is.
		_workspace.AddView(_databaseID, View("All", ViewType.Table, null), [_row1, _row2, _row3]);
		await Pull();
		_workspace.Edit(_row2, Old.AddDays(1));
		await Pull();

		// The edited row is still the second.
		Assert.That(Sequence(_row2), Is.EqualTo(2));
	}

	/// <summary>A row that Notion no longer holds leaves the views, so they are read again.</summary>
	[Test]
	public async Task ARemovedRowReadsTheViewsAgain() {
		// Pull once, then remove a row from the workspace and from the view.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row1, _row2, _row3]);
		await Pull();
		_workspace.Remove(_row2);
		_workspace.SetViewRows(view.Id, [_row1, _row3]);
		await Pull();

		// The view no longer shows the removed row.
		Assert.That(StoredViews().Single().Rows, Is.EqualTo(new[] { _row1, _row3 }));
	}

	/// <summary>A fast pull in which a row changed reads the views again, since the row can stand elsewhere in them.</summary>
	[Test]
	public async Task AFastPullReadsTheViewsAgainWhenARowChanged() {
		// Pull once, then edit a row, which moves it to the front of the view.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row1, _row2, _row3]);
		await Pull();
		_workspace.Edit(_row3, Old.AddDays(1));
		_workspace.SetViewRows(view.Id, [_row3, _row1, _row2]);
		var downloads = await FastPull();

		// The new order is recorded, and the database is among what the pull hands on for drawing.
		Assert.That(StoredViews().Single().Rows, Is.EqualTo(new[] { _row3, _row1, _row2 }));
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_databaseID));
	}

	/// <summary>
	/// A fast pull in which nothing changed hands nothing on for drawing. With the private API it asks for no view, since a view tells its
	/// changes through its version. Without it, it asks for the order of the first view, which is all that dragging a row changes.
	/// </summary>
	[Test]
	public async Task AFastPullWithNothingChangedAsksForTheOrderAlone([Values] bool withPrivateApi) {
		// Pull once, which records the view at the version of its record.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row1, _row2, _row3]);
		var records = withPrivateApi ? Records(4, view) : null;
		await Pull(records);
		_workspace.ClearRequests();
		var downloads = await FastPull(records);

		// Only the pages of the first view were asked for, and nothing is handed on for drawing.
		Assert.That(_workspace.ViewRequests.Where(request => !request.Contains("/queries")), Is.Empty);
		Assert.That(_workspace.ViewRequests.Any(), Is.EqualTo(!withPrivateApi));
		Assert.That(downloads, Is.Empty);
	}

	/// <summary>Dragging a row of the database to another place is seen by a fast pull without the private API, which draws the database again.</summary>
	[Test]
	public async Task AFastPullSeesRowsDraggedToAnotherPlace() {
		// Pull once, then drag the third row to the front, which stamps nothing.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row1, _row2, _row3]);
		await Pull();
		_workspace.SetViewRows(view.Id, [_row3, _row1, _row2]);
		var downloads = await FastPull();

		// The rows have their new places, and the database is handed on for drawing.
		Assert.That(StoredViews().Single().Rows, Is.EqualTo(new[] { _row3, _row1, _row2 }));
		Assert.That(_repository.Resources.GetPage(_row3).Sequence, Is.EqualTo(1));
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_databaseID));
	}

	/// <summary>
	/// An author's edit of a view changes neither the database nor a row as the official API tells them. The version of the view's
	/// record tells it, and the views of the database are read again without reading a row.
	/// </summary>
	[Test]
	public async Task AFastPullFindsAnEditedViewByItsVersion() {
		// Pull once, then rename the view and narrow its filter to one row.
		var view = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, view, [_row1, _row2, _row3]);
		var records = Records(4, view);
		await Pull(records);
		Assert.That(StoredViews().Single().Version, Is.EqualTo(4));
		view.Name = "Mine";
		_workspace.SetViewRows(view.Id, [_row2]);
		records.SetView(view.Id, 5);
		_workspace.ClearRequests();
		var downloads = await FastPull(records);

		// The view is recorded as it is now with its new version, and the database is handed on for drawing. No row was read.
		var stored = StoredViews().Single();
		Assert.That(stored.Name, Is.EqualTo("Mine"));
		Assert.That(stored.Rows, Is.EqualTo(new[] { _row2 }));
		Assert.That(stored.Version, Is.EqualTo(5));
		Assert.That(downloads.Select(resource => resource.ID), Is.EqualTo(new[] { _databaseID }));
		Assert.That(_workspace.PageReads, Is.Empty);

		// The next pull finds nothing changed.
		_workspace.ClearRequests();
		Assert.That(await FastPull(records), Is.Empty);
		Assert.That(_workspace.ViewRequests, Is.Empty);
	}

	/// <summary>A view that its author deleted goes to the trash, which its record tells, and it leaves the recorded views.</summary>
	[Test]
	public async Task AFastPullDropsAViewInTheTrash() {
		// Pull two views, then delete the second.
		var kept = View("All", ViewType.Table, null);
		var deleted = View("Board", ViewType.Board, null);
		_workspace.AddView(_databaseID, kept, [_row1, _row2, _row3]);
		_workspace.AddView(_databaseID, deleted, [_row1]);
		var records = Records(4, kept, deleted);
		await Pull(records);
		_workspace.RemoveView(_databaseID, deleted.Id);
		records.SetView(deleted.Id, 5, alive: false);
		records.SetBlock(_databaseID, 3, Old, json: Tabs(kept));
		var downloads = await FastPull(records);

		// Only the first view is recorded, and the database is handed on for drawing.
		Assert.That(StoredViews().Select(view => view.Name), Is.EqualTo(new[] { "All" }));
		Assert.That(downloads.Select(resource => resource.ID), Is.EqualTo(new[] { _databaseID }));
	}

	/// <summary>
	/// A new tab, or tabs in another order, change the block of the database and nothing else. Its version tells it, and the views are
	/// read again in the order of the tabs.
	/// </summary>
	[Test]
	public async Task AFastPullFindsANewTabByTheVersionOfTheDatabase() {
		// Two fast pulls record the version of the database. Then the author adds a board in front of the table.
		var table = View("All", ViewType.Table, null);
		_workspace.AddView(_databaseID, table, [_row1, _row2, _row3]);
		var records = Records(4, table);
		await Pull(records);
		await FastPull(records);
		var board = View("Board", ViewType.Board, null);
		_workspace.AddView(_databaseID, board, [_row3]);
		records.SetView(board.Id, 1);
		records.SetBlock(_databaseID, 4, Old, json: Tabs(board, table));
		var downloads = await FastPull(records);

		// Both views are recorded, the new one first as its tab stands, and the database is handed on for drawing.
		Assert.That(StoredViews().Select(view => view.Name), Is.EqualTo(new[] { "Board", "All" }));
		Assert.That(StoredViews()[0].Rows, Is.EqualTo(new[] { _row3 }));
		Assert.That(downloads.Select(resource => resource.ID), Is.EqualTo(new[] { _databaseID }));
	}

	/// <summary>A repository pulled before views were recorded gets them at its next fast pull, although nothing changed.</summary>
	[Test]
	public async Task AFastPullRecordsViewsThatWereNeverRecorded() {
		// Pull, then forget the views as a repository of an earlier version would hold the database.
		_workspace.AddView(_databaseID, View("All", ViewType.Table, null), [_row1, _row2, _row3]);
		await Pull();
		var database = (Database)_repository.Objects.Get(_databaseID);
		database.Views = null;
		_repository.Objects.Delete(_databaseID);
		_repository.Objects.Save(database);
		var downloads = await FastPull();

		// The view is recorded and the database is handed on for drawing.
		Assert.That(StoredViews().Single().Name, Is.EqualTo("All"));
		Assert.That(downloads.Select(resource => resource.ID), Is.EqualTo(new[] { _databaseID }));
	}

	/// <summary>Pulls the database through the official API, or with the records of the private API as well, and expects no failure.</summary>
	private async Task<LocalNotionResource[]> Pull(PrivateNotionFixture records = null) {
		// Nothing is rendered, so that the case concerns the pull alone.
		var orchestrator = new StandardSyncOrchestrator(Gateway(records), _repository);
		var downloads = await orchestrator.DownloadDatabaseAsync(_databaseID, null, new DownloadOptions { Render = false, FaultTolerant = false });
		Assert.That(orchestrator.Failures, Is.Empty);
		await _repository.SaveAsync();
		return downloads;
	}

	/// <summary>Pulls only what changed since the last pull, and expects no failure.</summary>
	private async Task<LocalNotionResource[]> FastPull(PrivateNotionFixture records = null) {
		var orchestrator = new FastSyncOrchestrator(Gateway(records), _repository);
		var downloads = await orchestrator.DownloadDatabaseAsync(_databaseID, null, new DownloadOptions { Render = false, FaultTolerant = false });
		Assert.That(orchestrator.Failures, Is.Empty);
		await _repository.SaveAsync();
		return downloads;
	}

	/// <summary>A gateway over the workspace, which reads the private API as well when given its records.</summary>
	private INotionGateway Gateway(PrivateNotionFixture records)
		=> records is null ? _workspace.CreateGateway() : new NotionGateway(_workspace.CreateClient(), records);

	/// <summary>The records of the private API for the database, whose block names the views as its tabs, each view at one version.</summary>
	private PrivateNotionFixture Records(long viewVersion, params View[] views) {
		var records = new PrivateNotionFixture();
		records.SetBlock(_databaseID, 3, Old, json: Tabs(views));
		foreach (var id in new[] { _row1, _row2, _row3 })
			records.SetBlock(id, 3, Old);
		foreach (var view in views)
			records.SetView(view.Id, viewVersion);
		return records;
	}

	/// <summary>The members of the record of a database block that names its views, as Notion writes them.</summary>
	private static string Tabs(params View[] views)
		=> "{ \"type\": \"collection_view_page\", \"view_ids\": [" + views.Select(view => "\"" + view.Id + "\"").ToDelimittedString(", ") + "] }";

	/// <summary>The views recorded on the database that the repository holds, or null when none were recorded.</summary>
	private View[] StoredViews()
		=> ((Database)_repository.Objects.Get(_databaseID)).Views;

	/// <summary>A view of the database's data source, as Notion returns it.</summary>
	/// <param name="name">The name of the view.</param>
	/// <param name="type">The layout.</param>
	/// <param name="configuration">The configuration of the layout, or null for a view that keeps the defaults.</param>
	private View View(string name, ViewType type, ViewConfiguration configuration) => new() {
		Id = Id(), Name = name, Type = type, DataSourceId = _sourceID, Parent = new DatabaseParent { DatabaseId = _databaseID },
		CreatedTime = Old, LastEditedTime = Old, Configuration = configuration
	};

	// The place that the repository holds for a row.
	private int? Sequence(string rowID)
		=> _repository.Resources.TryGetPage(rowID, out var page) ? page.Sequence : throw new InvalidOperationException($"Row '{rowID}' is not held.");

	private static string Id() => Guid.NewGuid().ToString();

	private static RichTextText Text(string value) => new() { PlainText = value, Text = new() { Content = value } };
}
