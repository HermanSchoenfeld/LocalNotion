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
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Notion.Client;
using NUnit.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>Covers completing the schema of an existing CMS database without changing what it has.</summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.Children)]
public class CMSDatabaseRepairTests {

	private static readonly string[] _menuThemes = ["navbar_refined", "navbar_refined_compact", "navbar_standard"];

	/// <summary>A complete database is read and not written, also when it has properties and choices of its own in another order.</summary>
	[Test]
	public async Task CompleteDatabaseIsLeftAsItIs() {
		// Give it what its owner may add and change.
		var transport = new CMSRepairTransport();
		transport.SetProperty("Campaign", "rich_text");
		transport.AddOption("Themes", "my_theme");
		transport.AddOption("Type", "Newsletter");
		transport.OptionsOf("Tags")[0]["color"] = "pink";
		transport.Schema["Summary"]["description"] = "Shown in listings";
		var before = transport.Schema.DeepClone();
		var repair = await Repair(transport);

		// Nothing was missing and nothing was written.
		Assert.That(repair.Added.IsCompliant && repair.Remaining.IsCompliant, Is.True);
		Assert.That(transport.SchemaBodies, Is.Empty);
		Assert.That(transport.RowBodies, Is.Empty);
		Assert.That(JToken.DeepEquals(transport.Schema, before), Is.True);
	}

	/// <summary>A missing property is added with the template's type, and the others are not named in the request.</summary>
	[TestCase("Keywords", "rich_text")]
	[TestCase("Authentication", "rich_text")]
	[TestCase("Sequence", "number")]
	[TestCase("Publish On", "date")]
	[TestCase("Created By", "created_by")]
	[TestCase("Edited On", "last_edited_time")]
	[TestCase("Status", "select")]
	[TestCase("Tags", "multi_select")]
	public async Task MissingPropertyIsAdded(string name, string type) {
		// Remove it and keep the rest for comparison.
		var transport = new CMSRepairTransport();
		transport.Schema.Remove(name);
		var before = transport.Schema.DeepClone();
		var repair = await Repair(transport);

		// It is there like in a new database.
		Assert.That(repair.Added.MissingProperties, Is.EqualTo(new[] { name }));
		Assert.That(repair.Remaining.IsCompliant, Is.True);
		Assert.That((string)transport.Schema[name]["type"], Is.EqualTo(type));
		Assert.That(transport.SchemaBodies.Single()["properties"].Children<JProperty>().Select(property => property.Name), Is.EqualTo(new[] { name }));
		Assert.That(transport.RowBodies, Is.Empty, "A list within the limit needs no row.");
		transport.Schema.Remove(name);
		Assert.That(JToken.DeepEquals(transport.Schema, before), Is.True);
	}

	/// <summary>A missing list that is longer than a schema request takes is completed through a row that ends in the trash.</summary>
	[Test]
	public async Task MissingLongListIsCompletedThroughARow() {
		// Remove the themes.
		var transport = new CMSRepairTransport();
		var themes = transport.Options("Themes");
		transport.Schema.Remove("Themes");
		var repair = await Repair(transport);

		// All of them are back in the template's order.
		Assert.That(themes, Has.Length.EqualTo(236));
		Assert.That(transport.Options("Themes"), Is.EqualTo(themes));
		Assert.That(repair.Remaining.IsCompliant, Is.True);
		Assert.That(transport.RowBodies, Has.Length.EqualTo(3), "Two selections and the trash.");
		Assert.That(transport.HasActiveRow, Is.False);
	}

	/// <summary>Missing choices of a multi-select property are added without naming the list, so the existing ones cannot be lost.</summary>
	[Test]
	public async Task MissingMultiSelectChoicesNeverRewriteTheList() {
		// The owner has a theme of their own, another order and another color.
		var transport = new CMSRepairTransport();
		transport.RemoveOptions("Themes", _menuThemes);
		transport.AddOption("Themes", "my_theme");
		transport.OptionsOf("Themes")[5]["color"] = "pink";
		var before = transport.OptionsOf("Themes").DeepClone().ToArray();
		var repair = await Repair(transport);

		// What was there is there, and the missing ones follow.
		var after = transport.OptionsOf("Themes");
		Assert.That(after.Take(before.Length).Select(option => option.ToString()), Is.EqualTo(before.Select(option => option.ToString())));
		Assert.That(after.Skip(before.Length).Select(option => (string)option["name"]), Is.EquivalentTo(_menuThemes));
		Assert.That(transport.SchemaBodies, Is.Empty);
		Assert.That(transport.HasActiveRow, Is.False);
		Assert.That(repair.Added.MissingOptions.Single().Options, Is.EquivalentTo(_menuThemes));
		Assert.That(repair.Remaining.IsCompliant, Is.True);
	}

	/// <summary>The temporary row is never a published page, whatever it selects.</summary>
	[Test]
	public async Task RowIsAnUnpublishedPage() {
		// Let the row add tags and themes.
		var transport = new CMSRepairTransport();
		transport.RemoveOptions("Themes", _menuThemes);
		transport.RemoveOptions("Tags", "@HideFooter");
		await Repair(transport);

		// Only its first request has a role and a status, and later ones leave them alone.
		Assert.That((string)transport.RowBodies[0]["properties"]["Type"]["select"]["name"], Is.EqualTo("Page"));
		Assert.That((string)transport.RowBodies[0]["properties"]["Status"]["select"]["name"], Is.EqualTo("Hidden"));
		Assert.That(transport.RowBodies.Skip(1).SelectMany(body => body.SelectTokens("$.properties.Type").Concat(body.SelectTokens("$.properties.Status"))), Is.Empty);
	}

	/// <summary>A short list is extended by naming its choices by their ID, with the missing ones behind them.</summary>
	[Test]
	public async Task MissingSelectChoicesKeepTheExistingOnes() {
		// The owner has a role of their own and another color.
		var transport = new CMSRepairTransport();
		transport.RemoveOptions("Type", "Gallery", "Internal");
		transport.AddOption("Type", "Newsletter");
		transport.OptionsOf("Type")[2]["color"] = "pink";
		var before = transport.OptionsOf("Type").DeepClone().ToArray();
		var repair = await Repair(transport);

		// The existing choices are the same ones.
		var after = transport.OptionsOf("Type");
		Assert.That(after.Take(before.Length).Select(option => option.ToString()), Is.EqualTo(before.Select(option => option.ToString())));
		Assert.That(after.Skip(before.Length).Select(option => $"{option["name"]} {option["color"]}"), Is.EqualTo(new[] { "Gallery purple", "Internal pink" }));
		Assert.That(transport.RowBodies, Is.Empty, "A row with another role could frame a website.");
		Assert.That(repair.Remaining.IsCompliant, Is.True);
	}

	/// <summary>The role and the status that keep the row unpublished are added before it is created.</summary>
	[Test]
	public async Task RoleAndStatusOfTheRowAreAddedFirst() {
		// Themes need the row, and the row needs the role and the status.
		var transport = new CMSRepairTransport();
		transport.RemoveOptions("Type", "Page");
		transport.Schema.Remove("Status");
		transport.RemoveOptions("Themes", _menuThemes);
		var repair = await Repair(transport);
		Assert.That(repair.Remaining.IsCompliant, Is.True);
		Assert.That(transport.HasActiveRow, Is.False);
	}

	/// <summary>A property of another type is reported and left alone.</summary>
	[TestCase("Summary", "url", "The type of 'Summary' is url and must be rich_text.")]
	[TestCase("Themes", "select", "The type of 'Themes' is select and must be multi_select.")]
	[TestCase("Status", "status", "The type of 'Status' is status and must be select.")]
	public async Task PropertyOfAnotherTypeIsReported(string name, string type, string report) {
		// Change the type, and let another property lack something.
		var transport = new CMSRepairTransport();
		transport.SetProperty(name, type);
		transport.Schema.Remove("Keywords");
		var changed = transport.Schema[name].DeepClone();
		var repair = await Repair(transport);

		// The rest is completed.
		Assert.That(repair.Remaining.Incompatibilities, Is.EqualTo(new[] { report }));
		Assert.That(repair.Added.MissingProperties, Is.EqualTo(new[] { "Keywords" }));
		Assert.That(JToken.DeepEquals(transport.Schema[name], changed), Is.True);
	}

	/// <summary>Choices that need the row are reported when no row could be kept unpublished.</summary>
	[Test]
	public async Task ChoicesAreReportedWhenNoRowCanBeKeptUnpublished() {
		// Without a select status the row would have none.
		var transport = new CMSRepairTransport();
		transport.SetProperty("Status", "status");
		transport.RemoveOptions("Themes", _menuThemes);
		var repair = await Repair(transport);
		Assert.That(transport.RowBodies, Is.Empty);
		Assert.That(repair.Remaining.MissingOptions.Single().Options, Is.EquivalentTo(_menuThemes));
		Assert.That(repair.Added.MissingOptions, Is.Empty);
	}

	/// <summary>A title with another name is reported, because a database has one title, and the row still has it.</summary>
	[Test]
	public async Task TitleOfAnotherNameIsReported() {
		// Notion calls a new database's title Name.
		var transport = new CMSRepairTransport();
		transport.Schema.Remove("Item");
		transport.SetProperty("Name", "title");
		transport.RemoveOptions("Themes", _menuThemes);
		var repair = await Repair(transport);
		Assert.That(repair.Remaining.Incompatibilities, Is.EqualTo(new[] { "The title property is named 'Name' and must be named 'Item'." }));
		Assert.That(repair.Remaining.MissingOptions, Is.Empty);
		Assert.That(transport.RowBodies[0]["properties"]["Name"]["title"], Is.Not.Null);
	}

	/// <summary>A property or choice that is only spelled differently is reported, because Notion would not add another one.</summary>
	[TestCase("Summary", "summary", "The property 'summary' must be named 'Summary'.")]
	[TestCase("Custom Slug", "Custom slug ", "The property 'Custom slug ' must be named 'Custom Slug'.")]
	public async Task PropertySpelledDifferentlyIsReported(string name, string spelling, string report) {
		// The owner typed the name.
		var transport = new CMSRepairTransport();
		transport.Schema.Remove(name);
		transport.SetProperty(spelling, "rich_text");
		transport.Schema.Remove("Keywords");
		var repair = await Repair(transport);
		Assert.That(repair.Remaining.Incompatibilities, Is.EqualTo(new[] { report }));
		Assert.That(repair.Remaining.MissingProperties, Is.Empty);
		Assert.That(repair.Added.MissingProperties, Is.EqualTo(new[] { "Keywords" }));
	}

	/// <summary>A choice that is only spelled differently is reported, and the missing ones are added.</summary>
	[TestCase("Type", "Gallery", "gallery", "Section")]
	[TestCase("Themes", "navbar_refined", " Navbar_Refined", "navbar_standard")]
	public async Task ChoiceSpelledDifferentlyIsReported(string property, string name, string spelling, string missing) {
		// The owner typed the name, and another choice is missing.
		var transport = new CMSRepairTransport();
		transport.RemoveOptions(property, name, missing);
		transport.AddOption(property, spelling);
		var repair = await Repair(transport);
		Assert.That(repair.Remaining.Incompatibilities, Is.EqualTo(new[] { $"The choice '{spelling}' of '{property}' must be named '{name}'." }));
		Assert.That(repair.Remaining.MissingOptions, Is.Empty);
		Assert.That(repair.Added.MissingOptions.Single().Options, Is.EqualTo(new[] { missing }));
	}

	/// <summary>A property that Notion did not add is reported as left and not as added.</summary>
	[Test]
	public async Task PropertyThatWasNotAddedIsReported() {
		// Notion accepts the request and adds one of two.
		var transport = new CMSRepairTransport { IgnoredProperty = "Keywords" };
		transport.Schema.Remove("Keywords");
		transport.Schema.Remove("Summary");
		var repair = await Repair(transport);
		Assert.That(repair.Added.MissingProperties, Is.EqualTo(new[] { "Summary" }));
		Assert.That(repair.Remaining.MissingProperties, Is.EqualTo(new[] { "Keywords" }));
	}

	/// <summary>A number of another format is reported.</summary>
	[Test]
	public async Task NumberFormatIsReported() {
		// A percentage is not a sequence.
		var transport = new CMSRepairTransport();
		transport.Schema["Sequence"]["number"]["format"] = "percent";
		var repair = await Repair(transport);
		Assert.That(repair.Remaining.Incompatibilities, Is.EqualTo(new[] { "The number format of 'Sequence' is percent and must be number." }));
		Assert.That(transport.SchemaBodies, Is.Empty);
	}

	/// <summary>A list that would grow beyond what a request takes is reported and not shortened.</summary>
	[Test]
	public async Task SelectListBeyondTheLimitIsReported() {
		// 99 roles of the owner leave no room for the missing ones.
		var transport = new CMSRepairTransport();
		transport.RemoveOptions("Type", "Gallery");
		for (var index = 0; index < 92; index++)
			transport.AddOption("Type", "Role " + index);
		var repair = await Repair(transport);
		Assert.That(transport.OptionsOf("Type"), Has.Count.EqualTo(100));
		Assert.That(transport.SchemaBodies, Is.Empty);
		Assert.That(repair.Remaining.MissingOptions.Single().Options, Is.EqualTo(new[] { "Gallery" }));
	}

	/// <summary>A database without any of it becomes complete, and a second repair writes nothing.</summary>
	[Test]
	public async Task EmptyDatabaseBecomesCompleteOnce() {
		// Only the title exists, under its right name.
		var transport = new CMSRepairTransport();
		foreach (var property in transport.Schema.Properties().Where(property => property.Name != "Item").ToArray())
			property.Remove();
		var repair = await Repair(transport);
		Assert.That(repair.Added.MissingProperties, Has.Length.EqualTo(CMSDatabaseTemplate.PropertyCount - 1));
		Assert.That(repair.Remaining.IsCompliant, Is.True);

		// The second repair has nothing to do.
		var writes = transport.SchemaBodies.Count + transport.RowBodies.Length;
		Assert.That((await Repair(transport)).Added.IsCompliant, Is.True);
		Assert.That(transport.SchemaBodies.Count + transport.RowBodies.Length, Is.EqualTo(writes));
	}

	/// <summary>A failure while choices are added leaves no row behind and says so.</summary>
	[Test]
	public async Task FailedSelectionStillMovesTheRowToTheTrash() {
		// The second selection fails.
		var transport = new CMSRepairTransport();
		transport.Schema.Remove("Themes");
		var failure = new IOException("synthetic failure");
		var rowUpdates = 0;
		transport.Fail = request => request.StartsWith("PATCH /v1/pages/", StringComparison.Ordinal) && rowUpdates++ == 0 ? failure : null;
		await Assert.ThatAsync(() => Repair(transport), Throws.TypeOf<CMSDatabaseRepairException>()
			.With.InnerException.SameAs(failure)
			.And.Property("SetupPageArchived").True
			.And.Property("SetupPageID").Not.EqualTo(Guid.Empty));
		Assert.That(transport.HasActiveRow, Is.False);

		// Running it again adds the rest.
		transport.Fail = _ => null;
		Assert.That((await Repair(transport)).Remaining.IsCompliant, Is.True);
	}

	/// <summary>A row that could not be moved to the trash is named.</summary>
	[Test]
	public async Task FailedCleanupNamesTheRow() {
		// Only the trash request fails.
		var transport = new CMSRepairTransport();
		transport.RemoveOptions("Themes", _menuThemes);
		transport.Fail = request => request.StartsWith("PATCH /v1/pages/", StringComparison.Ordinal) ? new IOException("synthetic failure") : null;
		await Assert.ThatAsync(() => Repair(transport), Throws.TypeOf<CMSDatabaseRepairException>()
			.With.Property("SetupPageArchived").False
			.And.Property("SetupPageID").Not.EqualTo(Guid.Empty));
		Assert.That(transport.HasActiveRow, Is.True);
	}

	/// <summary>A cancellation while choices are added still moves the row to the trash.</summary>
	[Test]
	public async Task CancelledRepairStillMovesTheRowToTheTrash() {
		// Cancel when the row exists.
		var transport = new CMSRepairTransport();
		transport.Schema.Remove("Themes");
		using var cancellation = new CancellationTokenSource();
		transport.Fail = request => {
			if (request == "POST /v1/pages")
				cancellation.Cancel();
			return null;
		};
		await Assert.ThatAsync(() => Repair(transport, cancellation.Token), Throws.TypeOf<CMSDatabaseRepairException>()
			.With.InnerException.InstanceOf<OperationCanceledException>()
			.And.Property("SetupPageArchived").True);
		Assert.That(transport.HasActiveRow, Is.False);
	}

	/// <summary>A failed schema request is not followed by others.</summary>
	[Test]
	public async Task FailedSchemaRequestEndsTheRepair() {
		// Notion refuses the first write.
		var transport = new CMSRepairTransport();
		transport.Schema.Remove("Keywords");
		transport.RemoveOptions("Themes", _menuThemes);
		transport.Fail = request => request.StartsWith("PATCH /v1/data_sources/", StringComparison.Ordinal) ? new IOException("synthetic failure") : null;
		await Assert.ThatAsync(() => Repair(transport), Throws.TypeOf<IOException>());
		Assert.That(transport.RowBodies, Is.Empty);
	}

	/// <summary>A database without a data source cannot be completed, and an empty ID is not asked for.</summary>
	[Test]
	public async Task DatabaseWithoutADataSourceIsRejected() {
		// Notion names no data source.
		var transport = new CMSRepairTransport { DataSources = [] };
		await Assert.ThatAsync(() => Repair(transport), Throws.InvalidOperationException);
		var requests = transport.RequestCount;
		await Assert.ThatAsync(() => new CMSDatabaseRepairer(transport.CreateClient()).RepairAsync(Guid.Empty), Throws.InstanceOf<ArgumentException>());
		Assert.That(transport.RequestCount, Is.EqualTo(requests));
	}

	/// <summary>Repairs the database without pauses between the requests.</summary>
	private static Task<CMSDatabaseRepair> Repair(CMSRepairTransport transport, CancellationToken cancellationToken = default)
		=> new CMSDatabaseRepairer(transport.CreateClient(), new CMSDatabaseTemplate(), TimeSpan.Zero).RepairAsync(transport.DatabaseID, cancellationToken);
}
