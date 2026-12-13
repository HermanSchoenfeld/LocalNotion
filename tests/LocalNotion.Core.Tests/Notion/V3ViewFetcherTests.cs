// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// The views of a database as a gateway reads them. The official API reads each view and the pages it shows. A gateway with a client of
/// Notion's private API adds what only its records tell: the version and workspace of a view, the order its author gave its groups with
/// the groups the author hid, the order rows were dragged into, and the order of the tabs of the database.
/// </summary>
[TestFixture]
[Category("Unit")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.All)]
public class V3ViewFetcherTests {
	private const string Space = "5b1d2c3e-0000-4000-8000-000000000001";
	private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private readonly NotionWorkspaceFixture _workspace = new();
	private readonly PrivateNotionFixture _records = new();
	private readonly List<string> _warnings = new();
	private readonly string _database = Id();
	private readonly string _source = Id();
	private readonly string _row1 = Id();
	private readonly string _row2 = Id();
	private View _table;
	private View _board;

	[SetUp]
	public void SetUp() {
		// A database whose official listing tells a table first and a board second.
		_workspace.AddDatabase(
			new Database {
				Id = _database, Parent = new WorkspaceParent(), Title = [], Description = [], CreatedTime = Old, LastEditedTime = Old,
				DataSources = [new DataSourceReferenceResponse { DataSourceId = _source }]
			},
			_source
		);
		_table = NewView("All", ViewType.Table);
		_board = NewView("By status", ViewType.Board);
		_workspace.AddView(_database, _table, [_row1, _row2]);
		_workspace.AddView(_database, _board, [_row2, _row1]);
	}

	/// <summary>A view takes its version, its workspace and how its author arranged it from its record.</summary>
	[Test]
	public async Task AViewTellsHowItsAuthorArrangedIt() {
		// The author put the board's columns in an order of their own, hid one, and dragged the rows of the table.
		_records.SetBlock(_database, 9, Old, json: Tabs(_table.Id, _board.Id));
		_records.SetView(_table.Id, 4, json: "{ \"type\": \"table\", \"space_id\": \"" + Space + "\", \"page_sort\": [\"" + _row2 + "\", \"" + _row1 + "\"] }");
		_records.SetView(
			_board.Id, 7,
			json: """
			{ "type": "board", "format": { "board_columns": [
				{ "property": "st", "value": { "type": "select", "value": "Done" } },
				{ "property": "st", "hidden": true, "value": { "type": "select" } },
				{ "property": "st", "value": { "type": "select", "value": "Doing" } },
				{ "property": "st", "value": { "type": "number", "value": { "range": { "start": 0, "end": 10 } } } }
			] } }
			"""
		);
		var views = await CreateGateway().Views.FetchViewsAsync(_database);

		// The table has its version, workspace and dragged order, and no groups.
		Assert.That(views.Select(view => view.Id), Is.EqualTo(new[] { _table.Id, _board.Id }));
		Assert.That(views[0].Version, Is.EqualTo(4));
		Assert.That(views[0].SpaceId, Is.EqualTo(Space));
		Assert.That(views[0].Format.ManualOrder, Is.EqualTo(new[] { _row2, _row1 }));
		Assert.That(views[0].Format.Groups, Is.Empty);

		// The board has its columns in the author's order, the hidden one marked. A column of a range is left to the grouping itself.
		Assert.That(views[1].Version, Is.EqualTo(7));
		Assert.That(views[1].Format.Groups.Select(group => group.Value), Is.EqualTo(new[] { "Done", null, "Doing" }));
		Assert.That(views[1].Format.Groups.Select(group => group.Hidden), Is.EqualTo(new[] { false, true, false }));
		Assert.That(views[1].Format.Groups[0].Type, Is.EqualTo("select"));
		Assert.That(_warnings, Is.Empty);
	}

	/// <summary>The views follow the tabs of the database, which its block names. A view the block does not name comes after those it names.</summary>
	[Test]
	public async Task TheViewsFollowTheTabsOfTheDatabase() {
		// The author moved the board in front of the table and a third view is too new for the block that was read.
		var late = NewView("Calendar", ViewType.Calendar);
		_workspace.AddView(_database, late, null);
		_records.SetBlock(_database, 9, Old, json: Tabs(_board.Id, _table.Id));
		_records.SetView(_table.Id, 4);
		_records.SetView(_board.Id, 7);
		var views = await CreateGateway().Views.FetchViewsAsync(_database);

		// The board is first. The view without a record keeps what the official API told and has no version.
		Assert.That(views.Select(view => view.Id), Is.EqualTo(new[] { _board.Id, _table.Id, late.Id }));
		Assert.That(views[2].Version, Is.Null);
		Assert.That(views[2].Format, Is.Null);
	}

	/// <summary>The records are read before the views, so the version of a view never claims more than the view read after it.</summary>
	[Test]
	public async Task TheRecordsAreReadBeforeTheViews() {
		// Every call and request is noted in the order it arrives.
		_records.SetBlock(_database, 9, Old, json: Tabs(_table.Id, _board.Id));
		_records.SetView(_table.Id, 4);
		_records.SetView(_board.Id, 7);
		var order = new List<string>();
		_records.Calling = order.Add;
		_workspace.Requesting = order.Add;
		await CreateGateway().Views.FetchViewsAsync(_database);

		// The block of the database, then the records of its views in one call, then the official API.
		Assert.That(order.Take(2), Is.EqualTo(new[] { nameof(PrivateNotionFixture.GetBlocksAsync), nameof(PrivateNotionFixture.GetCollectionViewsAsync) }));
		Assert.That(order.Skip(2), Has.All.Contains("/v1/views"));
		Assert.That(_records.BlockRequests, Is.EqualTo(new[] { new[] { _database } }));
		Assert.That(_records.ViewRequests, Is.EqualTo(new[] { new[] { _table.Id, _board.Id } }));
	}

	/// <summary>One view read by itself is decorated from its own record.</summary>
	[Test]
	public async Task OneViewIsReadWithItsRecord() {
		_records.SetView(_board.Id, 7, json: """{ "type": "board", "format": { "board_groups2": [{ "value": { "type": "status", "value": "Shipped" } }] } }""");
		var view = await CreateGateway().Views.FetchViewAsync(_board.Id);

		// The view is the official one, with the version and the group of its record.
		Assert.That(view.Name, Is.EqualTo("By status"));
		Assert.That(view.Version, Is.EqualTo(7));
		Assert.That(view.Format.Groups.Single().Value, Is.EqualTo("Shipped"));
		Assert.That(_records.ViewRequests, Is.EqualTo(new[] { new[] { _board.Id } }));
	}

	/// <summary>The pages of a view come from the official API alone, which applies the filter and sorts of the view.</summary>
	[Test]
	public async Task ThePagesOfAViewComeFromTheOfficialApi() {
		var rows = await CreateGateway().Views.FetchViewRowsAsync(_board.Id);
		Assert.That(rows, Is.EqualTo(new[] { _row2, _row1 }));
		Assert.That(_records.Calls, Is.Zero);
	}

	/// <summary>A private API that fails is reported, and the views are read as the official API returns them.</summary>
	[Test]
	public async Task AFailingPrivateApiStillReadsTheViews() {
		// The token of the private API has expired.
		_records.SetBlock(_database, 9, Old, json: Tabs(_board.Id, _table.Id));
		_records.SetView(_table.Id, 4);
		_records.Failure = new InvalidOperationException("The token has expired.");
		var views = await CreateGateway().Views.FetchViewsAsync(_database);

		// The views stand in the official order without a version, and the failure is a warning that names the database.
		Assert.That(views.Select(view => view.Id), Is.EqualTo(new[] { _table.Id, _board.Id }));
		Assert.That(views.Select(view => view.Version), Has.All.Null);
		Assert.That(_warnings, Has.Count.EqualTo(1));
		Assert.That(_warnings[0], Does.Contain(_database).And.Contain("The token has expired."));
	}

	/// <summary>A gateway without a client of the private API reads the views through the official API alone.</summary>
	[Test]
	public async Task WithoutAPrivateClientTheViewsAreReadThroughTheOfficialApiAlone() {
		var views = await _workspace.CreateGateway().Views.FetchViewsAsync(_database);
		Assert.That(views.Select(view => view.Name), Is.EqualTo(new[] { "All", "By status" }));
		Assert.That(views.Select(view => view.Format), Has.All.Null);
		Assert.That(_records.Calls, Is.Zero);
	}

	/// <summary>Notion lists a dashboard without the views it places. They are read by the IDs its rows name, once each, after the listed views.</summary>
	[Test]
	public async Task ADashboardBringsTheViewsItPlaces() {
		// A dashboard with two charts, one of them placed twice, a place that names no view and one whose view Notion no longer has.
		var first = NewView("Count", ViewType.Chart);
		var second = NewView("Total", ViewType.Chart);
		var dashboard = new View {
			Id = Id(), Name = "Overview", Type = ViewType.Dashboard, Parent = new DatabaseParent { DatabaseId = _database }, CreatedTime = Old, LastEditedTime = Old,
			Configuration = new DashboardViewConfiguration {
				Rows = [
					new ViewDashboardRow { Widgets = [new ViewDashboardWidget { ViewId = first.Id }, new ViewDashboardWidget { ViewId = second.Id }] },
					new ViewDashboardRow { Widgets = [new ViewDashboardWidget { ViewId = first.Id }, new ViewDashboardWidget { ViewId = null }] },
					new ViewDashboardRow { Widgets = [new ViewDashboardWidget { ViewId = Id() }] }
				]
			}
		};
		first.DashboardViewId = second.DashboardViewId = dashboard.Id;
		_workspace.AddView(_database, dashboard, null);
		_workspace.AddView(_database, first, [_row1]);
		_workspace.AddView(_database, second, [_row2]);
		var views = await _workspace.CreateGateway().Views.FetchViewsAsync(_database);

		// The tabs come first, then each placed view once, marked with the dashboard that places it.
		Assert.That(views.Select(view => view.Name), Is.EqualTo(new[] { "All", "By status", "Overview", "Count", "Total" }));
		Assert.That(views.Skip(3).Select(view => view.DashboardViewId), Has.All.EqualTo(dashboard.Id));
		Assert.That(_workspace.ViewRequests.Count(request => request.EndsWith("/v1/views/" + first.Id)), Is.EqualTo(1));
	}

	// A gateway over both fixtures, whose warnings are kept.
	private NotionGateway CreateGateway()
		=> new(_workspace.CreateClient(), _records, new ActionLogger(_ => { }, _ => { }, _warnings.Add, _ => { }));

	// A view of the database's data source, as the official API returns it.
	private View NewView(string name, ViewType type) => new() {
		Id = Id(), Name = name, Type = type, DataSourceId = _source, Parent = new DatabaseParent { DatabaseId = _database },
		CreatedTime = Old, LastEditedTime = Old
	};

	// The members of the record of a database block that names its views, as Notion writes them.
	private static string Tabs(params string[] viewIDs)
		=> "{ \"type\": \"collection_view_page\", \"view_ids\": [" + viewIDs.Select(id => "\"" + id + "\"").ToDelimittedString(", ") + "] }";

	private static string Id()
		=> Guid.NewGuid().ToString();
}
