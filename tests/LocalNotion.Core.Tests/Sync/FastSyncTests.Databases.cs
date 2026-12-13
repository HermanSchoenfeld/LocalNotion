// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>
/// The fast pull of the databases that the pages of a website show: the addresses of their rows, the rows that are added, changed, removed
/// and dragged to another place without a stamp on anything above them, and the linked databases that show rows another database holds.
/// </summary>
public partial class FastSyncTests {
	private static readonly DateTime Later = Old.AddDays(1);

	/// <summary>A row of a database that a page shows has an address below that page: the page, the name of the database, the name of the row.</summary>
	[Test]
	public void RowOfAShownDatabaseHasAnAddressBelowItsPage() {
		var row = _repository.Resources.GetPage(_childRow);
		Assert.That(row.CMSProperties, Is.Not.Null);
		Assert.That(row.CMSProperties.CustomSlug, Is.EqualTo(Slug(_embedded) + "/gallery/gallery-row"));
		Assert.That(row.CMSProperties.PageType, Is.EqualTo(CMSPageType.Page));
	}

	/// <summary>A row that was given another name has another address, and its old address leads to the new one.</summary>
	[Test]
	public async Task RenamedRowOfAShownDatabaseMoves() {
		var before = Slug(_childRow);
		_workspace.AddPage(Plain(_childRow, "Renamed row", new DatasourceParent { DatabaseId = _childDatabase, DataSourceId = _childSource }, Later));
		await Pull();
		Assert.That(Slug(_childRow), Is.EqualTo(Slug(_embedded) + "/gallery/renamed-row"));
		Assert.That(_repository.Redirects.Select(redirect => (redirect.From, redirect.To)), Does.Contain((before, Slug(_childRow))));
	}

	/// <summary>The name of a database is part of the addresses of its rows, so they move with a new name though no row was edited.</summary>
	[Test]
	public async Task RenamedDatabaseMovesItsRows() {
		_workspace.AddDatabase(new Database {
			Id = _childDatabase, Parent = new PageParent { PageId = _embedded }, Title = [Text("Photos")], Description = [], CreatedTime = Old,
			LastEditedTime = _now, DataSources = [new DataSourceReferenceResponse { DataSourceId = _childSource }]
		}, _childSource);
		_workspace.EditDataSource(_childSource, _now);
		var downloads = await Pull();
		Assert.That(Slug(_childRow), Is.EqualTo(Slug(_embedded) + "/photos/gallery-row"));
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_childRow), "The row is rendered at its new address.");
	}

	/// <summary>The pages and rows below a page move with its new name though none of them was edited.</summary>
	[Test]
	public async Task RenamedPageMovesWhatItHolds() {
		_workspace.AddPage(Plain(_embedded, "Renamed", new PageParent { PageId = _row1 }, _now));
		var downloads = await Pull();
		Assert.That(Slug(_embedded), Does.EndWith("/renamed"));
		Assert.That(Slug(_deeper), Is.EqualTo(Slug(_embedded) + "/deeper"));
		Assert.That(Slug(_childRow), Is.EqualTo(Slug(_embedded) + "/gallery/gallery-row"));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _deeper, _childRow }));
	}

	/// <summary>
	/// A page whose text was edited is read again, and the database that it shows is not. The database stays what the page is drawn from:
	/// the block that names it on the page must not take its place, or the page would show a link where the database was.
	/// </summary>
	[Test]
	public async Task EditedPageKeepsTheDatabaseThatItShows() {
		var views = Views(_childDatabase).Select(view => view.Id).ToArray();
		_workspace.Edit(_embedded, _now);
		var downloads = await Pull();
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_embedded));
		Assert.That(_workspace.Requests, Has.Some.Contains("/v1/blocks/" + _embedded), "the page was read again");
		Assert.That(_repository.Objects.Get(_childDatabase), Is.InstanceOf<Database>());
		Assert.That(Views(_childDatabase).Select(view => view.Id), Is.EqualTo(views));
		Assert.That(Rows(_childDatabase), Is.EqualTo(new[] { _childRow }));
	}

	/// <summary>Two rows of one name in one database have different addresses.</summary>
	[Test]
	public async Task RowsOfOneNameHaveDifferentAddresses() {
		var twin = Id();
		_workspace.AddPage(Plain(twin, "Gallery row", new DatasourceParent { DatabaseId = _childDatabase, DataSourceId = _childSource }, Later));
		await Pull();
		Assert.That(Slug(twin), Is.Not.EqualTo(Slug(_childRow)));
		Assert.That(new[] { Slug(twin), Slug(_childRow) }, Does.Contain(Slug(_embedded) + "/gallery/gallery-row"));

		// The addresses stay as they are with the next pull.
		var addresses = new[] { Slug(twin), Slug(_childRow) };
		await Pull();
		Assert.That(new[] { Slug(twin), Slug(_childRow) }, Is.EqualTo(addresses));
	}

	/// <summary>
	/// Notion stamps neither a database nor the page that shows it when a row is added, and its search finds the row late. The row is
	/// pulled all the same, and what shows the database is rendered again.
	/// </summary>
	[Test]
	public async Task NewRowOfAShownDatabaseIsPulledThoughNothingTellsOfIt() {
		var added = Id();
		_workspace.AddPage(Plain(added, "Second", new DatasourceParent { DatabaseId = _childDatabase, DataSourceId = _childSource }, Later));
		_workspace.SearchFindsEdits = false;
		var downloads = await Pull();
		Assert.That(_repository.Resources.GetPage(added).ParentResourceID, Is.EqualTo(_childSource));
		Assert.That(Rows(_childDatabase), Is.EquivalentTo(new[] { _childRow, added }));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { added, _childDatabase, _embedded, _row1 }));

		// The next pull finds nothing changed.
		Assert.That(await Pull(), Is.Empty);
	}

	/// <summary>
	/// A database that was added to a page of the website is pulled before that page, since the pull reads the deepest edits first. It has that
	/// page as its parent all the same, though nothing the repository holds tells of it yet, and its rows have addresses below the page.
	/// </summary>
	[Test]
	public async Task NewDatabaseOnAPageGivesItsRowsAddresses() {
		var (database, source, row) = (Id(), Id(), Id());
		_workspace.AddDatabase(new Database {
			Id = database, Parent = new PageParent { PageId = _row2 }, Title = [Text("Features")], Description = [], CreatedTime = _now,
			LastEditedTime = _now, DataSources = [new DataSourceReferenceResponse { DataSourceId = source }]
		}, source);
		_workspace.EditDataSource(source, _now);
		_workspace.AddPage(Plain(row, "Fast pull", new DatasourceParent { DatabaseId = database, DataSourceId = source }, _now));
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }), new ChildDatabaseBlock {
			Id = database, Parent = new PageParent { PageId = _row2 }, ChildDatabase = new() { Title = "Features" }, CreatedTime = _now, LastEditedTime = _now
		});
		_workspace.Edit(_row2, _now);
		await Pull();
		Assert.That(_repository.Resources.TryGetDatabase(database, out var added), Is.True);
		Assert.That(added.ParentResourceID, Is.EqualTo(_row2));
		Assert.That(Rows(database), Is.EqualTo(new[] { row }));
		Assert.That(Slug(row), Is.EqualTo(Slug(_row2) + "/features/fast-pull"));
	}

	/// <summary>A row that was edited is pulled though the search has not found the edit yet.</summary>
	[Test]
	public async Task EditedRowOfAShownDatabaseIsPulledThoughTheSearchMissesIt() {
		_workspace.Edit(_childRow, Later);
		_workspace.SearchFindsEdits = false;
		var downloads = await Pull();
		Assert.That(_workspace.PageReads, Does.Contain(_childRow));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _childRow, _childDatabase, _embedded, _row1 }));
	}

	/// <summary>A row that went to the trash is removed, and what shows the database is rendered again.</summary>
	[Test]
	public async Task TrashedRowOfAShownDatabaseIsRemoved() {
		_workspace.Trash(_childRow);
		_workspace.SearchFindsEdits = false;
		var downloads = await Pull();
		Assert.That(_repository.Resources.Contains(_childRow), Is.False);
		Assert.That(Rows(_childDatabase), Is.Empty);
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _childDatabase, _embedded, _row1 }));
	}

	/// <summary>Dragging a row to another place changes nothing but the order of the first view, which is asked for with every pull.</summary>
	[Test]
	public async Task RowsDraggedToAnotherPlaceDrawTheDatabaseAgain() {
		// The database has two rows and a view that shows them in that order.
		var second = Id();
		_workspace.AddPage(Plain(second, "Second", new DatasourceParent { DatabaseId = _childDatabase, DataSourceId = _childSource }, Later));
		var view = ChildView();
		_workspace.AddView(_childDatabase, view, [_childRow, second]);
		_workspace.EditDatabase(_childDatabase, Later);
		await Pull();
		Assert.That(_repository.Resources.GetPage(_childRow).Sequence, Is.EqualTo(1));
		Assert.That(_repository.Resources.GetPage(second).Sequence, Is.EqualTo(2));

		// The author drags the second row above the first.
		_workspace.SetViewRows(view.Id, [second, _childRow]);
		_workspace.SearchFindsEdits = false;
		_workspace.ClearRequests();
		var downloads = await Pull();
		Assert.That(_repository.Resources.GetPage(second).Sequence, Is.EqualTo(1));
		Assert.That(_repository.Resources.GetPage(_childRow).Sequence, Is.EqualTo(2));
		Assert.That(_workspace.PageReads, Does.Not.Contain(second), "No row is read for its place.");
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _childDatabase, _embedded, _row1 }));

		// The next pull finds nothing changed.
		Assert.That(await Pull(), Is.Empty);
	}

	/// <summary>A database that left its page is removed with its rows, which Notion tells by stamping the page alone.</summary>
	[Test]
	public async Task RemovedDatabaseTakesItsRowsAlong() {
		_workspace.TrashDatabase(_childDatabase);
		_workspace.Trash(_childRow);
		_workspace.SetBody(_embedded, ChildPage(_deeper, _embedded, "Deeper"), Toggle(_toggle, new PageParent { PageId = _embedded }));
		_workspace.Edit(_embedded, _now);
		await Pull();
		Assert.That(_repository.Resources.Contains(_deeper), Is.True, "What the page still holds stays.");
		Assert.That(_repository.Resources.Contains(_inToggle), Is.True);
		Assert.That(_repository.Resources.Contains(_childDatabase), Is.False);
		Assert.That(_repository.Resources.Contains(_childRow), Is.False);
	}

	/// <summary>
	/// A database that goes to the trash leaves the blocks of its page, and Notion stamps neither the page nor the database and refuses
	/// to list the rows. The database is removed with its rows all the same, and its page is read and rendered again.
	/// </summary>
	[Test]
	public async Task TrashedDatabaseIsRemovedThoughNothingTellsOfIt() {
		_workspace.TrashDatabase(_childDatabase);
		_workspace.Trash(_childRow);
		_workspace.SetBody(_embedded, ChildPage(_deeper, _embedded, "Deeper"), Toggle(_toggle, new PageParent { PageId = _embedded }));
		_workspace.SearchFindsEdits = false;
		var downloads = await Pull();
		Assert.That(_repository.Resources.Contains(_childDatabase), Is.False);
		Assert.That(_repository.Resources.Contains(_childRow), Is.False);
		Assert.That(_repository.Resources.Contains(_deeper), Is.True, "What the page still holds stays.");
		Assert.That(downloads.Select(resource => resource.ID), Does.Contain(_embedded), "The page that showed the database is rendered again.");
		Assert.That(_repository.Graphs.Get(_embedded).VisitAll().Select(node => node.ObjectID), Has.None.EqualTo(_childDatabase), "The page was read again.");

		// The next pull has nothing to do and nothing to complain of.
		Assert.That(await Pull(), Is.Empty);
	}

	/// <summary>A pull of everything removes a database in the trash as well, and draws its page without it.</summary>
	[Test]
	public async Task PullOfEverythingRemovesATrashedDatabase() {
		_workspace.TrashDatabase(_childDatabase);
		_workspace.Trash(_childRow);
		_workspace.SetBody(_embedded, ChildPage(_deeper, _embedded, "Deeper"), Toggle(_toggle, new PageParent { PageId = _embedded }));
		await PullEverything();
		Assert.That(_repository.Resources.Contains(_childDatabase), Is.False);
		Assert.That(_repository.Resources.Contains(_childRow), Is.False);
		Assert.That(_repository.Objects.Get(_childDatabase), Is.InstanceOf<Database>().And.Property(nameof(Database.InTrash)).True,
			"The stored database is known to be in the trash.");

		// The next one is at peace with it.
		await PullEverything();
		Assert.That(_repository.Resources.Contains(_childDatabase), Is.False);
	}

	/// <summary>
	/// A linked database shows the rows of a database that the repository holds. It holds no rows itself, is never listed, and goes by the
	/// name of what it shows when it was given none of its own.
	/// </summary>
	[Test]
	public async Task LinkedDatabaseHoldsNoRows() {
		var linked = ShowLinkedDatabase(_childSource, Later);
		var downloads = await Pull();

		// The linked database names the data source that it shows, and the database that held the rows still does.
		Assert.That(_repository.Resources.TryGetDatabase(linked, out var shown), Is.True);
		Assert.That(shown.IsLinked, Is.True);
		Assert.That(shown.LinkedDataSourceID, Is.EqualTo(_childSource));
		Assert.That(shown.PrimaryDataSourceID, Is.Null);
		Assert.That(shown.Title, Is.EqualTo("Gallery"));
		Assert.That(_repository.Resources.TryGetDatabase(_childDatabase, out var holder), Is.True);
		Assert.That(holder.PrimaryDataSourceID, Is.EqualTo(_childSource));
		Assert.That(holder.IsLinked, Is.False);
		Assert.That(_repository.Resources.GetPage(_childRow).ParentResourceID, Is.EqualTo(_childSource));
		Assert.That(Rows(linked), Is.Empty);
		Assert.That(_workspace.Queries.Count(query => query == _childSource), Is.EqualTo(1), "The rows are listed for the database that holds them alone.");
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { linked, _row2 }));

		// A reopened repository reads the same.
		await Reopen();
		Assert.That(_repository.Resources.TryGetDatabase(linked, out shown), Is.True);
		Assert.That(shown.LinkedDataSourceID, Is.EqualTo(_childSource));
		Assert.That(_repository.Resources.TryGet(_childSource, out var bySource), Is.True);
		Assert.That(bySource.ID, Is.EqualTo(_childDatabase));

		// The next pull finds nothing changed.
		Assert.That(await Pull(), Is.Empty);
	}

	/// <summary>The rows keep the order of the database that holds them, whatever order a linked database shows them in.</summary>
	[Test]
	public async Task LinkedDatabaseLeavesTheOrderOfTheRows() {
		// The database has two rows, and a view that shows them in that order.
		var second = Id();
		_workspace.AddPage(Plain(second, "Second", new DatasourceParent { DatabaseId = _childDatabase, DataSourceId = _childSource }, Later));
		_workspace.AddView(_childDatabase, ChildView(), [_childRow, second]);
		_workspace.EditDatabase(_childDatabase, Later);
		await Pull();

		// A linked database shows them the other way around.
		var linked = ShowLinkedDatabase(_childSource, Later.AddDays(1));
		_workspace.AddView(linked, LinkedView(linked, _childSource), [second, _childRow]);
		await Pull();
		Assert.That(Views(linked).Single().Rows, Is.EqualTo(new[] { second, _childRow }));
		Assert.That(_repository.Resources.GetPage(_childRow).Sequence, Is.EqualTo(1));
		Assert.That(_repository.Resources.GetPage(second).Sequence, Is.EqualTo(2));
	}

	/// <summary>A changed row can stand elsewhere in the views of a linked database, which are read again, and the page that shows it is rendered again.</summary>
	[Test]
	public async Task ChangedRowDrawsTheLinkedDatabasesThatShowItAgain() {
		var linked = ShowLinkedDatabase(_childSource, Later);
		var view = LinkedView(linked, _childSource);
		_workspace.AddView(linked, view, [_childRow]);
		await Pull();
		Assert.That(Views(linked).Single().Rows, Is.EqualTo(new[] { _childRow }));

		// The row is edited, and the filter of the linked database's view no longer lets it through.
		_workspace.Edit(_childRow, Later.AddDays(1));
		_workspace.SetViewRows(view.Id, []);
		var downloads = await Pull();
		Assert.That(Views(linked).Single().Rows, Is.Empty);
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _childRow, linked, _row2 }));
	}

	/// <summary>A linked database of the website's own database is drawn again when a row of the website changed.</summary>
	[Test]
	public async Task LinkedDatabaseOfTheWebsiteDatabaseFollowsItsRows() {
		var linked = ShowLinkedDatabase(_sourceID, Later);
		_workspace.AddView(linked, LinkedView(linked, _sourceID), [_row2, _row1]);
		await Pull();
		Assert.That(_repository.Resources.TryGetDatabase(linked, out var shown), Is.True);
		Assert.That(shown.IsLinked, Is.True);
		Assert.That(shown.Title, Is.EqualTo("CMS"));
		Assert.That(_repository.Resources.TryGet(_sourceID, out var bySource), Is.True);
		Assert.That(bySource.ID, Is.EqualTo(_databaseID));
		Assert.That(_repository.Resources.GetPage(_row1).ParentResourceID, Is.EqualTo(_sourceID));

		// The first row is edited. The second row, which shows the linked database, is rendered again.
		_workspace.Edit(_row1, Later.AddDays(1));
		var downloads = await Pull();
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { _row1, linked, _row2 }));
	}

	/// <summary>A linked database that left its page is removed, and the rows that it showed stay with their database.</summary>
	[Test]
	public async Task RemovedLinkedDatabaseLeavesTheRows() {
		var linked = ShowLinkedDatabase(_childSource, Later);
		await Pull();
		_workspace.TrashDatabase(linked);
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }));
		_workspace.Edit(_row2, Later.AddDays(1));
		await Pull();
		Assert.That(_repository.Resources.Contains(linked), Is.False);
		Assert.That(_repository.Resources.Contains(_childRow), Is.True);
		Assert.That(_repository.Resources.TryGet(_childSource, out var bySource), Is.True);
		Assert.That(bySource.ID, Is.EqualTo(_childDatabase));
	}

	/// <summary>
	/// A linked database of rows that no database of the repository holds takes them: they are pulled with it, have addresses below the
	/// page that shows it, and are pulled again when they change.
	/// </summary>
	[Test]
	public async Task LinkedDatabaseTakesRowsThatNoDatabaseHolds() {
		var (_, outsideSource, outsideRow) = AddOutsideDatabase();
		var linked = ShowLinkedDatabase(outsideSource, Later);
		await Pull();
		Assert.That(_repository.Resources.TryGetDatabase(linked, out var shown), Is.True);
		Assert.That(shown.IsLinked, Is.False);
		Assert.That(shown.PrimaryDataSourceID, Is.EqualTo(outsideSource));
		Assert.That(shown.Title, Is.EqualTo("Outside"));
		Assert.That(_repository.Resources.GetPage(outsideRow).ParentResourceID, Is.EqualTo(outsideSource));
		Assert.That(Rows(linked), Is.EqualTo(new[] { outsideRow }));
		Assert.That(Slug(outsideRow), Is.EqualTo(Slug(_row2) + "/outside/outside-row"));

		// The next pull finds nothing changed, and an edit of the row is pulled though the search misses it.
		Assert.That(await Pull(), Is.Empty);
		_workspace.Edit(outsideRow, Later.AddDays(1));
		_workspace.SearchFindsEdits = false;
		_workspace.ClearRequests();
		var downloads = await Pull();
		Assert.That(_workspace.PageReads, Does.Contain(outsideRow));
		Assert.That(downloads.Select(resource => resource.ID), Is.SupersetOf(new[] { outsideRow, linked, _row2 }));
	}

	/// <summary>The database that the rows were made in holds them once it is part of the website, and the database that took them shows them as a linked one.</summary>
	[Test]
	public async Task DatabaseTheRowsWereMadeInTakesThemBack() {
		var (outside, outsideSource, outsideRow) = AddOutsideDatabase();
		var linked = ShowLinkedDatabase(outsideSource, Later);
		await Pull();

		// The author moves the database itself onto the first row.
		_workspace.AddDatabase(new Database {
			Id = outside, Parent = new PageParent { PageId = _row1 }, Title = [Text("Outside")], Description = [], CreatedTime = Old,
			LastEditedTime = Later.AddDays(1), DataSources = [new DataSourceReferenceResponse { DataSourceId = outsideSource }]
		}, outsideSource);
		_workspace.SetBody(_row1, ChildPage(_embedded, _row1, "Embedded"), new ChildDatabaseBlock {
			Id = outside, Parent = new PageParent { PageId = _row1 }, ChildDatabase = new() { Title = "Outside" }, CreatedTime = Old, LastEditedTime = Old
		});
		_workspace.Edit(_row1, Later.AddDays(1));
		await Pull();

		// The rows are held once, by the database they were made in, and have their addresses below the page that shows it.
		Assert.That(_repository.Resources.TryGetDatabase(outside, out var holder), Is.True);
		Assert.That(holder.PrimaryDataSourceID, Is.EqualTo(outsideSource));
		Assert.That(_repository.Resources.TryGetDatabase(linked, out var shown), Is.True);
		Assert.That(shown.IsLinked, Is.True);
		Assert.That(shown.PrimaryDataSourceID, Is.Null);
		Assert.That(_repository.Resources.TryGet(outsideSource, out var bySource), Is.True);
		Assert.That(bySource.ID, Is.EqualTo(outside));
		Assert.That(_repository.Resources.Contains(outsideRow), Is.True);
		Assert.That(Rows(outside), Is.EqualTo(new[] { outsideRow }));
		Assert.That(Slug(outsideRow), Is.EqualTo(Slug(_row1) + "/outside/outside-row"));

		// A reopened repository reads the same, and the next pull finds nothing changed.
		await Reopen();
		Assert.That(_repository.Resources.TryGet(outsideSource, out bySource), Is.True);
		Assert.That(bySource.ID, Is.EqualTo(outside));
		Assert.That(await Pull(), Is.Empty);
	}

	/// <summary>A pull of everything leaves a linked database as it is: linked, without rows, beside the database that holds them.</summary>
	[Test]
	public async Task PullOfEverythingKeepsALinkedDatabaseLinked() {
		var linked = ShowLinkedDatabase(_childSource, Later);
		_workspace.AddView(linked, LinkedView(linked, _childSource), [_childRow]);
		for (var pull = 0; pull < 2; pull++) {
			await PullEverything();
			Assert.That(_repository.Resources.TryGetDatabase(linked, out var shown), Is.True);
			Assert.That(shown.IsLinked, Is.True);
			Assert.That(shown.PrimaryDataSourceID, Is.Null);
			Assert.That(Views(linked).Single().Rows, Is.EqualTo(new[] { _childRow }));
			Assert.That(_repository.Resources.TryGet(_childSource, out var bySource), Is.True);
			Assert.That(bySource.ID, Is.EqualTo(_childDatabase));
			Assert.That(_repository.Resources.GetPage(_childRow).ParentResourceID, Is.EqualTo(_childSource));
			Assert.That(Rows(_childDatabase), Is.EqualTo(new[] { _childRow }));
		}
	}

	/// <summary>
	/// A linked database that is pulled before the database that holds its rows does not take them: when everything was pulled, the
	/// database that the rows were made in holds them.
	/// </summary>
	[Test]
	public async Task LinkedDatabasePulledBeforeItsRowsStaysLinked() {
		// The first row shows a linked database of a database that the second row shows.
		var (outside, outsideSource, outsideRow) = AddOutsideDatabase();
		var linked = Id();
		_workspace.AddLinkedDatabase(new Database {
			Id = linked, Parent = new PageParent { PageId = _row1 }, Title = [Text("Untitled")], Description = [], CreatedTime = Old, LastEditedTime = Old,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = outsideSource }]
		});
		_workspace.SetBody(_row1, ChildPage(_embedded, _row1, "Embedded"), new ChildDatabaseBlock {
			Id = linked, Parent = new PageParent { PageId = _row1 }, ChildDatabase = new() { Title = "Untitled" }, CreatedTime = Old, LastEditedTime = Old
		});
		_workspace.AddDatabase(new Database {
			Id = outside, Parent = new PageParent { PageId = _row2 }, Title = [Text("Outside")], Description = [], CreatedTime = Old, LastEditedTime = Old,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = outsideSource }]
		}, outsideSource);
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }), new ChildDatabaseBlock {
			Id = outside, Parent = new PageParent { PageId = _row2 }, ChildDatabase = new() { Title = "Outside" }, CreatedTime = Old, LastEditedTime = Old
		});

		// A new repository pulls everything, the first row before the second.
		_repository.Dispose();
		Directory.Delete(_root, true);
		Directory.CreateDirectory(_root);
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID);
		await PullEverything();
		Assert.That(_repository.Resources.TryGetDatabase(linked, out var shown), Is.True);
		Assert.That(shown.IsLinked, Is.True);
		Assert.That(_repository.Resources.TryGetDatabase(outside, out var holder), Is.True);
		Assert.That(holder.PrimaryDataSourceID, Is.EqualTo(outsideSource));
		Assert.That(_workspace.PageReads.Count(id => id == outsideRow), Is.EqualTo(1), "The row is pulled once, with the database that holds it.");
		Assert.That(Slug(outsideRow), Is.EqualTo(Slug(_row2) + "/outside/outside-row"));
	}

	/// <summary>
	/// A linked database of a database in the trash shows nothing: Notion refuses to list those rows, so the linked database takes none
	/// and the pull has nothing to complain of.
	/// </summary>
	[Test]
	public async Task LinkedDatabaseOfATrashedDatabaseTakesNoRows() {
		var (outside, outsideSource, outsideRow) = AddOutsideDatabase();
		_workspace.TrashDatabase(outside);
		_workspace.Trash(outsideRow);
		var linked = ShowLinkedDatabase(outsideSource, _now);
		_workspace.AddView(linked, LinkedView(linked, outsideSource), []);
		await Pull();
		Assert.That(_repository.Resources.TryGetDatabase(linked, out var held), Is.True);
		Assert.That(held.IsLinked, Is.True);
		Assert.That(_repository.Resources.Contains(outsideRow), Is.False);
		await PullEverything();
		Assert.That(_repository.Resources.GetDatabase(linked).IsLinked, Is.True);
	}

	// Pulls the whole database as a pull without --fast does.
	private async Task PullEverything() {
		var orchestrator = new StandardSyncOrchestrator(_workspace.CreateGateway(), _repository);
		await orchestrator.DownloadDatabaseAsync(_databaseID, null, new DownloadOptions { Render = false, FaultTolerant = false });
		Assert.That(orchestrator.Failures, Is.Empty);
		await _repository.SaveAsync();
	}

	// Puts a linked database of a data source on the second row, as "Linked view of data source" does in the editor, which stamps the row.
	private string ShowLinkedDatabase(string dataSourceID, DateTime edited) {
		var id = Id();
		_workspace.AddLinkedDatabase(new Database {
			Id = id, Parent = new PageParent { PageId = _row2 }, Title = [Text("Untitled")], Description = [], CreatedTime = edited, LastEditedTime = edited,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = dataSourceID }]
		});
		_workspace.SetBody(_row2, Paragraph(_row2, "Row two text."), Toggle(_row2Toggle, new PageParent { PageId = _row2 }), new ChildDatabaseBlock {
			Id = id, Parent = new PageParent { PageId = _row2 }, ChildDatabase = new() { Title = "Untitled" }, CreatedTime = edited, LastEditedTime = edited
		});
		_workspace.Edit(_row2, edited);
		return id;
	}

	// A database with one row that is no part of the website.
	private (string Database, string DataSource, string Row) AddOutsideDatabase() {
		var (database, dataSource, row) = (Id(), Id(), Id());
		_workspace.AddDatabase(new Database {
			Id = database, Parent = new WorkspaceParent(), Title = [Text("Outside")], Description = [], CreatedTime = Old, LastEditedTime = Old,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = dataSource }]
		}, dataSource);
		_workspace.AddPage(Plain(row, "Outside row", new DatasourceParent { DatabaseId = database, DataSourceId = dataSource }));
		return (database, dataSource, row);
	}

	// A table view of a linked database, which shows a data source made elsewhere.
	private static View LinkedView(string databaseID, string dataSourceID) => new() {
		Id = Id(), Name = "Linked", Type = ViewType.Table, DataSourceId = dataSourceID, Parent = new DatabaseParent { DatabaseId = databaseID },
		CreatedTime = Old, LastEditedTime = Old
	};

	// The address of a page of the website.
	private string Slug(string pageID)
		=> _repository.Resources.GetPage(pageID).CMSProperties?.CustomSlug;

	// The rows that a database is drawn from, in the order Notion listed them.
	private string[] Rows(string databaseID)
		=> _repository.Graphs.TryGet(databaseID, out var graph) ? (graph.Children ?? []).Select(node => node.ObjectID).Reverse().ToArray() : null;

	// The views that the repository recorded of a database.
	private View[] Views(string databaseID)
		=> ((Database)_repository.Objects.Get(databaseID)).Views;
}
