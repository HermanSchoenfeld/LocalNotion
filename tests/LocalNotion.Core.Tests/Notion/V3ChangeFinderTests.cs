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
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// What a gateway with a client of Notion's private API finds changed since a pull. The private API tells the version of every object
/// the repository holds, which finds an edit that the search of the official API has not indexed yet. It only says where to look: each
/// changed object is read through the official API, and nothing depends on the private API answering.
/// </summary>
[TestFixture]
[Category("Unit")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.All)]
public class V3ChangeFinderTests {
	private static readonly DateTime Old = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private static readonly DateTime LastPull = new(2026, 12, 8, 9, 15, 30, DateTimeKind.Utc);
	private static readonly DateTime AfterPull = new(2026, 12, 8, 9, 20, 0, DateTimeKind.Utc);
	private readonly NotionWorkspaceFixture _workspace = new();
	private readonly PrivateNotionFixture _records = new();
	private readonly List<string> _warnings = new();
	private readonly string _page = Id();

	/// <summary>A version other than the recorded one is an edit, which is read through the official API and comes with the new version.</summary>
	[Test]
	public async Task AnEditThatTheSearchMissedIsFoundByItsVersion() {
		// The page was edited after the pull, and Notion's search has not taken the edit in.
		_workspace.AddPage(_page, AfterPull);
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(_page, 6, AfterPull);
		var found = await FindChanges(Known(_page, 5));

		// The page is the one change, read as it is now and stamped with the version of its record.
		Assert.That(found.Changes, Has.Length.EqualTo(1));
		var change = found.Changes[0];
		Assert.That(change.ID, Is.EqualTo(_page));
		Assert.That(change.Kind, Is.EqualTo(NotionChangeKind.Edited));
		Assert.That(change.Version, Is.EqualTo(6));
		Assert.That(change.Object, Is.TypeOf<Page>());
		Assert.That(((Page)change.Object).LastEditedTime.ToUniversalTime(), Is.EqualTo(AfterPull));
		Assert.That(((Page)change.Object).Version, Is.EqualTo(6));
		Assert.That(found.Versions[_page], Is.EqualTo(6));
		Assert.That(_workspace.PageReads, Is.EqualTo(new[] { _page }));
	}

	/// <summary>An object at its recorded version did not change, so it is not read and only tells its version.</summary>
	[Test]
	public async Task AnObjectAtItsRecordedVersionIsNotRead() {
		// The record tells the version that the repository recorded, although its edit time is later.
		_workspace.AddPage(_page, AfterPull);
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(_page, 6, AfterPull);
		var found = await FindChanges(Known(_page, 6));

		// Nothing changed and nothing was read.
		Assert.That(found.Changes, Is.Empty);
		Assert.That(found.Versions[_page], Is.EqualTo(6));
		Assert.That(_workspace.PageReads, Is.Empty);
	}

	/// <summary>
	/// An object without a recorded version is compared by time. Notion stamps an edit to the minute, so an edit in the minute of the last
	/// pull may have come after it and counts, and an earlier one does not. An object that did not change tells the version to record.
	/// </summary>
	[TestCase(-31, false, TestName = "AnEditInTheMinuteBeforeThePullIsNotOne")]
	[TestCase(-30, true, TestName = "AnEditInTheMinuteOfThePullCountsWithoutAVersion")]
	[TestCase(30, true, TestName = "AnEditAfterThePullCountsWithoutAVersion")]
	public async Task WithoutARecordedVersionTheEditTimeDecides(int secondsFromPull, bool expectEdited) {
		// The pull was at 9:15:30, so 9:15:00 is the first moment of its minute.
		var edited = LastPull.AddSeconds(secondsFromPull);
		_workspace.AddPage(_page, edited);
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(_page, 6, edited);
		var found = await FindChanges(Known(_page, null));

		// Either way the version of the record is the one to record.
		Assert.That(found.Changes.Select(change => change.ID), expectEdited ? Is.EqualTo(new[] { _page }) : Is.Empty);
		Assert.That(found.Versions[_page], Is.EqualTo(6));
	}

	/// <summary>An object that the records put in the trash is removed once the official API no longer returns it.</summary>
	[Test]
	public async Task WhatIsInTheTrashAndNoLongerReturnedIsRemoved() {
		// The workspace does not hold the page any more.
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(_page, 7, AfterPull, alive: false);
		var found = await FindChanges(Known(_page, 5));

		// The page is removed, and no version is recorded for it.
		Assert.That(found.Changes, Has.Length.EqualTo(1));
		Assert.That(found.Changes[0], Is.EqualTo(new NotionChange(_page, NotionChangeKind.Removed, null, 7)));
		Assert.That(found.Versions, Is.Empty);
	}

	/// <summary>The records alone remove nothing: an object in the trash that the official API still returns is read as it is now.</summary>
	[Test]
	public async Task WhatIsInTheTrashAndStillReturnedIsReadAgain() {
		// Notion keeps a page in the trash for a while, and returns it by its ID.
		_workspace.AddPage(_page, AfterPull);
		_workspace.Trash(_page);
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(_page, 7, AfterPull, alive: false);
		var found = await FindChanges(Known(_page, 7));

		// The page comes as an edit that says it is in the trash, whatever its version.
		Assert.That(found.Changes, Has.Length.EqualTo(1));
		Assert.That(found.Changes[0].Kind, Is.EqualTo(NotionChangeKind.Edited));
		Assert.That(((Page)found.Changes[0].Object).InTrash, Is.True);
		Assert.That(found.Versions, Is.Empty);
	}

	/// <summary>A database is a block of the private API, as a page is.</summary>
	[Test]
	public async Task ADatabaseIsFoundByTheVersionOfItsBlock() {
		// A database whose block changed.
		var databaseID = Id();
		var sourceID = Id();
		AddDatabase(databaseID, sourceID);
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(databaseID, 4, AfterPull);
		var found = await FindChanges(new NotionKnownObject(databaseID, NotionObjectKind.Database, 3, LastPull));

		// The database is read as a database.
		Assert.That(found.Changes, Has.Length.EqualTo(1));
		Assert.That(found.Changes[0].Object, Is.TypeOf<Database>());
		Assert.That(((Database)found.Changes[0].Object).Version, Is.EqualTo(4));
		Assert.That(found.Versions[databaseID], Is.EqualTo(4));
	}

	/// <summary>A data source is a collection of the private API, and is asked for as one.</summary>
	[Test]
	public async Task ADataSourceIsFoundByTheVersionOfItsCollection() {
		// A data source whose collection changed. A block record of its ID would be another object.
		var databaseID = Id();
		var sourceID = Id();
		AddDatabase(databaseID, sourceID);
		_workspace.SearchFindsEdits = false;
		_records.SetCollection(sourceID, 4);
		var found = await FindChanges(new NotionKnownObject(sourceID, NotionObjectKind.DataSource, 3, LastPull));

		// The data source is read as a data source.
		Assert.That(found.Changes, Has.Length.EqualTo(1));
		Assert.That(found.Changes[0].Object, Is.TypeOf<DataSource>());
		Assert.That(((DataSource)found.Changes[0].Object).Version, Is.EqualTo(4));
		Assert.That(found.Versions[sourceID], Is.EqualTo(4));
	}

	/// <summary>The record of a data source tells no edit time, so one without a recorded version is not read and only tells its version.</summary>
	[Test]
	public async Task ADataSourceWithoutARecordedVersionOnlyTellsItsVersion() {
		// The repository holds the data source and never recorded a version of it.
		var databaseID = Id();
		var sourceID = Id();
		AddDatabase(databaseID, sourceID);
		_workspace.SearchFindsEdits = false;
		_records.SetCollection(sourceID, 4);
		var found = await FindChanges(new NotionKnownObject(sourceID, NotionObjectKind.DataSource, null, LastPull));

		// Nothing changed, and the version is there to record.
		Assert.That(found.Changes, Is.Empty);
		Assert.That(found.Versions[sourceID], Is.EqualTo(4));
	}

	/// <summary>An object that the search returned already is not read a second time, and takes the version of its record.</summary>
	[Test]
	public async Task WhatTheSearchFoundIsNotReadAgain() {
		// The search and the records both tell of the edit.
		_workspace.AddPage(_page, AfterPull);
		_records.SetBlock(_page, 6, AfterPull);
		var found = await FindChanges(Known(_page, 5));

		// The page is one change, with the version, and was never read by its ID.
		Assert.That(found.Changes, Has.Length.EqualTo(1));
		Assert.That(found.Changes[0].Version, Is.EqualTo(6));
		Assert.That(((Page)found.Changes[0].Object).Version, Is.EqualTo(6));
		Assert.That(found.Versions[_page], Is.EqualTo(6));
		Assert.That(_workspace.PageReads, Is.Empty);
	}

	/// <summary>The private API cannot tell of what the repository does not hold, so what the search found beside it is kept.</summary>
	[Test]
	public async Task WhatOnlyTheSearchFoundIsKept() {
		// A page the repository holds, unchanged, and a new page that only the search can find.
		var created = Id();
		_workspace.AddPage(_page, Old);
		_workspace.AddPage(created, AfterPull);
		_records.SetBlock(_page, 5, Old);
		var found = await FindChanges(Known(_page, 5));

		// The new page is the one change, without a version.
		Assert.That(found.Changes.Select(change => change.ID), Is.EqualTo(new[] { created }));
		Assert.That(found.Changes[0].Version, Is.Null);
		Assert.That(found.Versions.Keys, Is.EqualTo(new[] { _page }));
	}

	/// <summary>A record that the user of the private API cannot read tells nothing, and the object is left to the search.</summary>
	[Test]
	public async Task AnObjectWithoutARecordIsLeftToTheSearch() {
		// The private API answers, without a record of the page.
		_workspace.AddPage(_page, AfterPull);
		_workspace.SearchFindsEdits = false;
		var found = await FindChanges(Known(_page, 5));

		// Nothing is known of the page, so nothing changes and no version is recorded.
		Assert.That(_records.RecordRequests, Has.Length.EqualTo(1));
		Assert.That(found.Changes, Is.Empty);
		Assert.That(found.Versions, Is.Empty);
	}

	/// <summary>The records are asked for a hundred per call, in the order the repository holds the objects.</summary>
	[Test]
	public async Task TheRecordsAreAskedForAHundredAtATime() {
		// Two hundred and fifty pages, none with a record.
		var ids = Enumerable.Range(0, 250).Select(_ => Id()).ToArray();
		_workspace.SearchFindsEdits = false;
		await FindChanges(ids.Select(id => Known(id, 1)).ToArray());

		// Three calls name them all, each once.
		Assert.That(_records.RecordRequests.Select(request => request.Length), Is.EqualTo(new[] { 100, 100, 50 }));
		Assert.That(_records.RecordRequests.SelectMany(request => request), Is.EqualTo(ids));
	}

	/// <summary>The records are read before anything else, so nothing read afterwards is older than the version that is recorded for it.</summary>
	[Test]
	public async Task TheRecordsAreReadBeforeTheSearchAndTheObjects() {
		// Every call and request is noted in the order it arrives.
		var order = new List<string>();
		_records.Calling = order.Add;
		_workspace.Requesting = order.Add;
		_workspace.AddPage(_page, AfterPull);
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(_page, 6, AfterPull);
		await FindChanges(Known(_page, 5));

		// Records, then the search, then the changed page.
		Assert.That(order, Is.EqualTo(new[] { nameof(PrivateNotionFixture.SyncRecordValuesAsync), "POST /v1/search", "GET /v1/pages/" + _page }));
	}

	/// <summary>A private API that fails is reported, and the search of the official API still tells what it found.</summary>
	[Test]
	public async Task AFailingPrivateApiLeavesWhatTheSearchFound() {
		// The token of the private API has expired, and the search finds the edit.
		_workspace.AddPage(_page, AfterPull);
		_records.SetBlock(_page, 6, AfterPull);
		_records.Failure = new InvalidOperationException("The token has expired.");
		var found = await FindChanges(Known(_page, 5));

		// The edit comes from the search alone, without versions, and the failure is a warning.
		Assert.That(found.Changes.Select(change => change.ID), Is.EqualTo(new[] { _page }));
		Assert.That(found.Changes[0].Version, Is.Null);
		Assert.That(found.Versions, Is.Empty);
		Assert.That(_warnings, Has.Count.EqualTo(1));
		Assert.That(_warnings[0], Does.Contain("The token has expired."));
	}

	/// <summary>A private API that failed three times in a row is left alone for the rest of the run, which is said once.</summary>
	[Test]
	public async Task AfterThreeFailuresInARowThePrivateApiIsLeftAlone() {
		// Five searches of one gateway against a private API that keeps failing.
		_records.Failure = new InvalidOperationException("The token has expired.");
		var gateway = CreateGateway();
		for (var i = 0; i < 5; i++)
			await gateway.Changes.FindChangesAsync([Known(_page, 5)], LastPull);

		// Only the first three asked it, and the fourth warning says that it is left alone.
		Assert.That(_records.Calls, Is.EqualTo(3));
		Assert.That(_warnings, Has.Count.EqualTo(4));
		Assert.That(_warnings[3], Does.Contain("left alone"));
	}

	/// <summary>A call that answers forgives the failures before it, so only failures in a row count.</summary>
	[Test]
	public async Task ACallThatAnswersForgivesTheFailuresBeforeIt() {
		// Two failures, an answer, two failures, and one more call.
		var gateway = CreateGateway();
		foreach (var fails in new[] { true, true, false, true, true, false }) {
			_records.Failure = fails ? new InvalidOperationException("Notion is busy.") : null;
			await gateway.Changes.FindChangesAsync([Known(_page, 5)], LastPull);
		}

		// Every one of them reached the private API.
		Assert.That(_records.Calls, Is.EqualTo(6));
	}

	/// <summary>A changed object that cannot be read is reported and left out, version included, so that the next pull finds it changed again.</summary>
	[Test]
	public async Task AChangedObjectThatCannotBeReadKeepsItsOldVersion() {
		// The record tells of an edit, and the official API does not return the page.
		_workspace.SearchFindsEdits = false;
		_records.SetBlock(_page, 6, AfterPull);
		var found = await FindChanges(Known(_page, 5));

		// No change and no version, and a warning that names the page.
		Assert.That(found.Changes, Is.Empty);
		Assert.That(found.Versions, Is.Empty);
		Assert.That(_warnings, Has.Count.EqualTo(1));
		Assert.That(_warnings[0], Does.Contain(_page));
	}

	/// <summary>
	/// A view tells its changes through the version of its record alone, which the search of the official API never returns. One whose
	/// version changed is read again through the official API and comes with the new version.
	/// </summary>
	[Test]
	public async Task AnEditedViewIsFoundByItsVersion() {
		// The author renamed the view after the pull.
		var (databaseID, view) = AddDatabaseWithView();
		view.Name = "Renamed";
		_workspace.SearchFindsEdits = false;
		_records.SetView(view.Id, 6);
		var found = await FindChanges(new NotionKnownObject(view.Id, NotionObjectKind.View, 5, LastPull));

		// The view is the one change, read as it is now and stamped with the version of its record.
		Assert.That(found.Changes, Has.Length.EqualTo(1));
		Assert.That(found.Changes[0].ID, Is.EqualTo(view.Id));
		Assert.That(found.Changes[0].Kind, Is.EqualTo(NotionChangeKind.Edited));
		Assert.That(found.Changes[0].Version, Is.EqualTo(6));
		Assert.That(((View)found.Changes[0].Object).Name, Is.EqualTo("Renamed"));
		Assert.That(((View)found.Changes[0].Object).Version, Is.EqualTo(6));
		Assert.That(((View)found.Changes[0].Object).Parent.DatabaseId, Is.EqualTo(databaseID));
		Assert.That(found.Versions[view.Id], Is.EqualTo(6));

		// Its record was asked for among the versions, as a record of the table of views.
		Assert.That(_records.RecordRequests, Is.EqualTo(new[] { new[] { view.Id } }));
	}

	/// <summary>A view at its recorded version did not change, so it is not read.</summary>
	[Test]
	public async Task AViewAtItsRecordedVersionIsNotRead() {
		var (_, view) = AddDatabaseWithView();
		_workspace.SearchFindsEdits = false;
		_records.SetView(view.Id, 6);
		var found = await FindChanges(new NotionKnownObject(view.Id, NotionObjectKind.View, 6, LastPull));

		// Nothing changed and the official API was not asked for the view.
		Assert.That(found.Changes, Is.Empty);
		Assert.That(found.Versions[view.Id], Is.EqualTo(6));
		Assert.That(_workspace.ViewRequests, Is.Empty);
	}

	/// <summary>The record of a view tells no edit time, so a view without a recorded version is read once to learn its version.</summary>
	[Test]
	public async Task AViewWithoutARecordedVersionIsReadOnce() {
		var (_, view) = AddDatabaseWithView();
		_workspace.SearchFindsEdits = false;
		_records.SetView(view.Id, 6);
		var found = await FindChanges(new NotionKnownObject(view.Id, NotionObjectKind.View, null, LastPull));

		// The view comes back as a change with its version.
		Assert.That(found.Changes.Select(change => change.ID), Is.EqualTo(new[] { view.Id }));
		Assert.That(((View)found.Changes[0].Object).Version, Is.EqualTo(6));
	}

	/// <summary>A view in the trash is gone from the tabs of its database, and is told as removed without asking the official API for it.</summary>
	[Test]
	public async Task AViewInTheTrashIsRemoved() {
		var (databaseID, view) = AddDatabaseWithView();
		_workspace.RemoveView(databaseID, view.Id);
		_workspace.SearchFindsEdits = false;
		_records.SetView(view.Id, 7, alive: false);
		var found = await FindChanges(new NotionKnownObject(view.Id, NotionObjectKind.View, 5, LastPull));

		// The view is removed, and no version is recorded for it.
		Assert.That(found.Changes, Is.EqualTo(new[] { new NotionChange(view.Id, NotionChangeKind.Removed, null, 7) }));
		Assert.That(found.Versions, Is.Empty);
		Assert.That(_workspace.ViewRequests, Is.Empty);
	}

	/// <summary>A cancelled search ends as a cancellation, which is not a failure of the private API.</summary>
	[Test]
	public void ACancelledSearchIsNotAFailureOfThePrivateApi() {
		// The caller gave up before the first call.
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();
		var gateway = CreateGateway();

		// The cancellation reaches the caller, and nothing is reported.
		Assert.That(
			async () => await gateway.Changes.FindChangesAsync([Known(_page, 5)], LastPull, cancellation.Token),
			Throws.InstanceOf<OperationCanceledException>()
		);
		Assert.That(_warnings, Is.Empty);
	}

	// A gateway over both fixtures, whose warnings are kept.
	private NotionGateway CreateGateway()
		=> new(_workspace.CreateClient(), _records, new ActionLogger(_ => { }, _ => { }, _warnings.Add, _ => { }));

	private Task<NotionChangeSet> FindChanges(params NotionKnownObject[] known)
		=> CreateGateway().Changes.FindChangesAsync(known, LastPull);

	// A page that the repository holds, with the version it recorded.
	private static NotionKnownObject Known(string id, long? version)
		=> new(id, NotionObjectKind.Page, version, LastPull);

	private void AddDatabase(string databaseID, string sourceID)
		=> _workspace.AddDatabase(
			new Database {
				Id = databaseID, Parent = new WorkspaceParent(), Title = [], Description = [], CreatedTime = Old, LastEditedTime = Old,
				DataSources = [new DataSourceReferenceResponse { DataSourceId = sourceID }]
			},
			sourceID
		);

	// A database with one table view, as the workspace holds them.
	private (string DatabaseID, View View) AddDatabaseWithView() {
		var databaseID = Id();
		var sourceID = Id();
		AddDatabase(databaseID, sourceID);
		var view = new View {
			Id = Id(), Name = "All", Type = ViewType.Table, DataSourceId = sourceID, Parent = new DatabaseParent { DatabaseId = databaseID },
			CreatedTime = Old, LastEditedTime = Old
		};
		_workspace.AddView(databaseID, view, []);
		return (databaseID, view);
	}

	private static string Id()
		=> Guid.NewGuid().ToString();
}
