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
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using Sphere10.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// The renderer names a File and a Page too, so the ones meant here are named.
using File = System.IO.File;
using Page = LocalNotion.Core.Page;

/// <summary>
/// Covers what a website's host does not serve: the CMS database, the rows that are not Published and due, and what those rows hold. None of them
/// has a route, their files are denied below the served root, and a served page draws a link to one as text.
/// </summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class UnpublishedContentHostingTests {

	private string _root;

	private string _databaseID;

	private CMSLocalNotionRepository _repository;

	/// <summary>Creates a repository that hosts a website online, with its CMS database rendered.</summary>
	[SetUp]
	public async Task SetUp() {
		// The database of the website is a resource of the repository, as after a pull.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-unpublished-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		_databaseID = Guid.NewGuid().ToString();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(
			_root, cmsDatabaseID: _databaseID, pathProfile: LocalNotionPathProfile.WebHosting, logger: new NoOpLogger()
		);
		_repository.Resources.Create(
			new LocalNotionDatabase { ID = _databaseID, Name = "example.invalid", Title = "CMS", PrimaryDataSourceID = Guid.NewGuid().ToString() }
		);
		ImportRender(_databaseID, RenderType.HTML, "<html>CMS</html>");
	}

	/// <summary>Removes the repository.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		_repository?.Dispose();
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-unpublished-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>The CMS database has no route, and its folder answers as if it were not there.</summary>
	[Test]
	public async Task CmsDatabaseIsNotServed() {
		var database = _repository.Resources.Get(_databaseID);
		var mappings = await GenerateMappings();
		Assert.That(HasRoute(mappings, database), Is.False);
		Assert.That(IsDenied(mappings, database), Is.True);
	}

	/// <summary>Only a Published row has a route. Any other row has none and its folder is denied.</summary>
	[TestCase(CMSPageStatus.Published, true)]
	[TestCase(CMSPageStatus.Draft, false)]
	[TestCase(CMSPageStatus.QA, false)]
	[TestCase(CMSPageStatus.Hidden, false)]
	public async Task RowIsServedOnlyWhilePublished(CMSPageStatus status, bool served) {
		var row = AddRow("Row", status);
		var mappings = await GenerateMappings();
		Assert.That(HasRoute(mappings, row), Is.EqualTo(served));
		Assert.That(IsDenied(mappings, row), Is.EqualTo(!served));
	}

	/// <summary>A Published row is served once its Publish On date has come.</summary>
	[TestCase(-1, true)]
	[TestCase(1, false)]
	public async Task RowIsServedOnlyWhenDue(int daysFromNow, bool served) {
		var row = AddRow("Row", CMSPageStatus.Published, DateTime.UtcNow.AddDays(daysFromNow));
		var mappings = await GenerateMappings();
		Assert.That(HasRoute(mappings, row), Is.EqualTo(served));
		Assert.That(IsDenied(mappings, row), Is.EqualTo(!served));
	}

	/// <summary>The pages and databases beneath a row, at any depth, are served as their row is.</summary>
	[TestCase(CMSPageStatus.Published, true)]
	[TestCase(CMSPageStatus.Draft, false)]
	public async Task WhatARowHoldsIsServedAsItsRow(CMSPageStatus status, bool served) {
		// A page inside the row, a database inside the row and a row of that database.
		var row = AddRow("Row", status);
		var child = AddPage("Child", row.ID);
		var database = new LocalNotionDatabase { ID = Guid.NewGuid().ToString(), Name = "inner", Title = "Inner", ParentResourceID = row.ID };
		_repository.Resources.Create(database);
		ImportRender(database.ID, RenderType.HTML, "<html>Inner</html>");
		var innerRow = AddPage("Inner row", database.ID);
		var mappings = await GenerateMappings();
		foreach (var resource in new LocalNotionResource[] { child, database, innerRow }) {
			Assert.That(HasRoute(mappings, resource), Is.EqualTo(served), resource.Title);
			Assert.That(IsDenied(mappings, resource), Is.EqualTo(!served), resource.Title);
		}
	}

	/// <summary>
	/// A file is not served when only rows that are not served, or what they hold, use it. A file that a served page uses as well is served, and so is
	/// one that the CMS database uses, which is the icon of the website, and one whose users were never recorded.
	/// </summary>
	[Test]
	public async Task FileIsServedWhenAServedPageUsesIt() {
		var draft = AddRow("Draft", CMSPageStatus.Draft);
		var draftChild = AddPage("Draft child", draft.ID);
		var published = AddRow("Published", CMSPageStatus.Published);
		var ofDraft = AddFile("OfDraft", draft.ID, draftChild.ID);
		var shared = AddFile("Shared", draft.ID, published.ID);
		var siteIcon = AddFile("SiteIcon", _databaseID);
		var unrecorded = AddFile("Unrecorded");
		var gone = AddFile("Gone", Guid.NewGuid().ToString());
		var mappings = await GenerateMappings();
		Assert.That(HasRoute(mappings, ofDraft), Is.False);
		Assert.That(IsDenied(mappings, ofDraft), Is.True);
		foreach (var file in new[] { shared, siteIcon, unrecorded, gone }) {
			Assert.That(HasRoute(mappings, file), Is.True, file.Title);
			Assert.That(IsDenied(mappings, file), Is.False, file.Title);
		}
	}

	/// <summary>The denials follow the rows: every generation writes them for the rows as they are then.</summary>
	[Test]
	public async Task GenerationFollowsTheStatusOfARow() {
		// A draft is published, and published content is hidden.
		var first = AddRow("First", CMSPageStatus.Draft);
		var second = AddRow("Second", CMSPageStatus.Published);
		var before = await GenerateMappings();
		Assert.That((HasRoute(before, first), IsDenied(before, first)), Is.EqualTo((false, true)));
		Assert.That((HasRoute(before, second), IsDenied(before, second)), Is.EqualTo((true, false)));
		first.CMSProperties.Status = CMSPageStatus.Published;
		second.CMSProperties.Status = CMSPageStatus.Hidden;
		_repository.Resources.Update(first);
		_repository.Resources.Update(second);
		var after = await GenerateMappings();
		Assert.That((HasRoute(after, first), IsDenied(after, first)), Is.EqualTo((true, false)));
		Assert.That((HasRoute(after, second), IsDenied(after, second)), Is.EqualTo((false, true)));
	}

	/// <summary>A page of the website whose rows have all left publication has no route, and one that still has a published row keeps it.</summary>
	[Test]
	public async Task WebsitePageOfUnpublishedRowsHasNoRoute() {
		// The items are as the last render left them.
		var draft = AddRow("Draft", CMSPageStatus.Draft);
		var published = AddRow("Published", CMSPageStatus.Published);
		Directory.CreateDirectory(Path.Combine(_root, "cms"));
		foreach (var name in new[] { "stale", "mixed", "listing" })
			File.WriteAllText(Path.Combine(_root, "cms", name + ".html"), "<html></html>");
		_repository.AddOrUpdateCMSItem(new CMSItem { Slug = "stale", ItemType = CMSItemType.Page, Parts = [draft.ID], RenderPath = "cms/stale.html" });
		_repository.AddOrUpdateCMSItem(new CMSItem { Slug = "mixed", ItemType = CMSItemType.SectionedPage, Parts = [draft.ID, published.ID], RenderPath = "cms/mixed.html" });
		_repository.AddOrUpdateCMSItem(new CMSItem { Slug = "listing", ItemType = CMSItemType.CategoryPage, RenderPath = "cms/listing.html" });
		var mappings = await GenerateMappings();
		Assert.That(mappings, Does.Not.Contain("location = /stale {"));
		Assert.That(mappings, Does.Contain("location = /mixed {"));
		Assert.That(mappings, Does.Contain("location = /listing {"));
	}

	/// <summary>A repository that publishes no website serves everything it holds, as before.</summary>
	[Test]
	public async Task RepositoryWithoutWebsiteServesEverything() {
		// The same content, without a CMS database.
		var root = Path.Combine(Path.GetTempPath(), "localnotion-unpublished-plain-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		try {
			using var repository = await LocalNotionRepository.CreateNew(root, pathProfile: LocalNotionPathProfile.WebHosting, logger: new NoOpLogger());
			var databaseID = Guid.NewGuid().ToString();
			repository.Resources.Create(new LocalNotionDatabase { ID = databaseID, Name = "plain", Title = "Plain", PrimaryDataSourceID = Guid.NewGuid().ToString() });
			ImportRender(repository, databaseID, RenderType.HTML, "<html>Plain</html>");
			var mappings = await GenerateMappings(repository);
			Assert.That(HasRoute(mappings, repository.Resources.Get(databaseID)), Is.True);
			Assert.That(mappings, Does.Not.Contain("return 404; }"));
		} finally {
			Directory.Delete(root, recursive: true);
		}
	}

	/// <summary>A resource whose files stand beside those of others is denied file by file, since it has no folder of its own.</summary>
	[Test]
	public async Task ResourceWithoutOwnFolderIsDeniedByItsFile() {
		// The pages of this repository share one folder.
		var root = Path.Combine(Path.GetTempPath(), "localnotion-unpublished-flat-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		try {
			var profile = LocalNotionPathProfile.WebHosting;
			profile.UsePageIDFolders = false;
			var databaseID = Guid.NewGuid().ToString();
			using var repository = await LocalNotionRepository.CreateNew(root, cmsDatabaseID: databaseID, pathProfile: profile, logger: new NoOpLogger());
			repository.Resources.Create(new LocalNotionDatabase { ID = databaseID, Name = "flat", Title = "Flat", PrimaryDataSourceID = Guid.NewGuid().ToString() });
			var draft = AddRow(repository, databaseID, "Draft", CMSPageStatus.Draft, null);
			var published = AddRow(repository, databaseID, "Published", CMSPageStatus.Published, null);
			var mappings = await GenerateMappings(repository);
			Assert.That(mappings, Does.Contain($"location = \"/{draft.Renders[RenderType.HTML].LocalPath.ToUnixPath()}\" {{ return 404; }}"));
			Assert.That(mappings, Does.Not.Contain($"location = \"/{published.Renders[RenderType.HTML].LocalPath.ToUnixPath()}\" {{ return 404; }}"));
			Assert.That(mappings, Does.Not.Contain("location ^~ \"/pages/"));
		} finally {
			Directory.Delete(root, recursive: true);
		}
	}

	/// <summary>
	/// A served page that mentions a page the website does not serve shows its name without a link, and the log names both pages once. A link in
	/// its text has no address, so the text is drawn without one.
	/// </summary>
	[TestCase("draft row")]
	[TestCase("page of a draft row")]
	[TestCase("CMS database")]
	public void ServedPageDrawsLinkToUnservedTargetAsText(string kind) {
		var draft = AddRow("Draft", CMSPageStatus.Draft);
		var target = kind switch {
			"draft row" => draft,
			"page of a draft row" => AddPage("Inside", draft.ID),
			_ => _repository.Resources.Get(_databaseID)
		};
		var source = AddRow("Source", CMSPageStatus.Published);
		var logger = new WarningLogger();
		var builder = new NotionRenderModelBuilder(_repository, logger);
		var output = Path.Combine(_root, "cms");

		// A mention, twice, and a link in text.
		var reference = builder.ResolveReference(source, target.ID, output);
		builder.ResolveReference(source, target.ID, output);
		Assert.That(reference.Available, Is.False);
		Assert.That(reference.Url, Is.Null.Or.Empty);
		Assert.That(reference.Label, Is.EqualTo(target.Title));
		Assert.That(builder.ResolveUrl(source, "/p/" + target.ID.Replace("-", ""), output), Is.Empty);
		Assert.That(builder.ResolveUrl(source, "https://www.notion.so/Title-" + target.ID.Replace("-", ""), output), Is.Empty);
		Assert.That(logger.Warnings, Has.Length.EqualTo(1));
		Assert.That(logger.Warnings[0], Does.Contain("'Source'").And.Contain($"'{target.Title}'").And.Contain("not published"));

		// The text of a paragraph that links it is drawn without a link.
		var paragraph = new LocalNotion.Core.ParagraphBlock {
			Id = Guid.NewGuid().ToString(),
			Paragraph = new() { RichText = [new RichTextText { PlainText = "see", Text = new() { Content = "see", Link = new() { Url = "/p/" + target.ID.Replace("-", "") } } }] }
		};
		var document = builder.Build(
			source,
			new NotionObjectGraph { ObjectID = source.ID, Children = [new NotionObjectGraph { ObjectID = paragraph.Id, Children = [] }] },
			new Dictionary<string, IObject> { [source.ID] = new Page { Id = source.ID }, [paragraph.Id] = paragraph },
			output
		);
		var content = ((Paragraph)document.Children.Single()).Content.Single();
		Assert.That(content, Is.Not.InstanceOf<Sphere10.Framework.Web.VisualRenderer.Link>());
		Assert.That(content, Is.InstanceOf<InlineContainer>().With.Property(nameof(InlineContainer.PlainText)).EqualTo("/p/" + target.ID.Replace("-", "")));
	}

	/// <summary>
	/// A row that the repository holds only as an object of the CMS database was linked as that database. It is shown by its own title, without a link.
	/// </summary>
	[Test]
	public void RowHeldOnlyAsAnObjectIsNotLinkedAsTheCmsDatabase() {
		var source = AddRow("Source", CMSPageStatus.Published);
		var rowID = Guid.NewGuid().ToString();
		_repository.Objects.Create(new Page {
			Id = rowID,
			Parent = new DatabaseParent { DatabaseId = _databaseID },
			Properties = new Dictionary<string, PropertyValue> {
				["Title"] = new TitlePropertyValue { Title = [new RichTextText { PlainText = "Unpulled", Text = new() { Content = "Unpulled" } }] }
			}
		});
		var logger = new WarningLogger();
		var reference = new NotionRenderModelBuilder(_repository, logger).ResolveReference(source, rowID, Path.Combine(_root, "cms"));
		Assert.That(reference.Available, Is.False);
		Assert.That(reference.Url, Is.Null.Or.Empty);
		Assert.That(reference.Label, Is.EqualTo("Unpulled"));
		Assert.That(logger.Warnings, Has.Length.EqualTo(1));
	}

	/// <summary>A served page links a served page, and a page that is not served itself links what it likes, so a draft can be read from disk.</summary>
	[Test]
	public void LinksBetweenServedPagesAndFromUnservedPagesAreKept() {
		var draft = AddRow("Draft", CMSPageStatus.Draft);
		var inside = AddPage("Inside", draft.ID);
		var source = AddRow("Source", CMSPageStatus.Published);
		var other = AddRow("Other", CMSPageStatus.Published);
		var logger = new WarningLogger();
		var builder = new NotionRenderModelBuilder(_repository, logger);
		var output = Path.Combine(_root, "cms");
		Assert.That(builder.ResolveReference(source, other.ID, output).Url, Is.EqualTo("/other"));
		Assert.That(builder.ResolveReference(draft, inside.ID, output).Available, Is.True);
		Assert.That(builder.ResolveReference(inside, draft.ID, output).Url, Is.EqualTo("/draft"));
		Assert.That(logger.Warnings, Is.Empty);
	}

	/// <summary>Whether the mappings give a resource a route.</summary>
	private static bool HasRoute(string mappings, LocalNotionResource resource) {
		// A file is served as itself and anything else as its page.
		var slug = resource.Renders[resource is LocalNotionFile ? RenderType.File : RenderType.HTML].Slug;
		return Regex.IsMatch(mappings, $@"^location = ""?/{Regex.Escape(slug)}""? \{{\s*$", RegexOptions.Multiline);
	}

	/// <summary>Whether the mappings deny the folder of a resource with everything in it.</summary>
	private bool IsDenied(string mappings, LocalNotionResource resource) {
		// The folder is below the served root.
		var folder = Path.GetRelativePath(_root, _repository.Paths.GetResourceFolderPath(resource.Type, resource.ID, FileSystemPathType.Absolute)).ToUnixPath();
		return mappings.Contains($"location ^~ \"/{folder}/\" {{ return 404; }}", StringComparison.Ordinal);
	}

	/// <summary>The generated hosting of the repository.</summary>
	private Task<string> GenerateMappings() => GenerateMappings(_repository);

	/// <summary>The generated hosting of a repository.</summary>
	private static async Task<string> GenerateMappings(ILocalNotionRepository repository) {
		// The private folder holds the configuration.
		var generator = new NginxMappingsGenerator(repository);
		await generator.GenerateNGinxFolder();
		await generator.GenerateUrlMappingsFile();
		return await File.ReadAllTextAsync(Path.Combine(generator.CalculateNGinxFolderPath(), "conf", NginxMappingsGenerator.MappingFileName));
	}

	/// <summary>Adds a row of the CMS database with a status and, optionally, a Publish On date.</summary>
	private LocalNotionPage AddRow(string title, CMSPageStatus status, DateTime? publishOn = null) => AddRow(_repository, _databaseID, title, status, publishOn);

	/// <summary>Adds a row of the CMS database of a repository.</summary>
	private static LocalNotionPage AddRow(ILocalNotionRepository repository, string databaseID, string title, CMSPageStatus status, DateTime? publishOn) {
		// The row is a page of the website at the address of its title.
		var row = new LocalNotionPage {
			ID = Guid.NewGuid().ToString(),
			Name = title.ToLowerInvariant().Replace(' ', '-'),
			Title = title,
			ParentResourceID = databaseID,
			Keywords = [],
			CMSProperties = new CMSProperties {
				PageType = CMSPageType.Page,
				Status = status,
				PublishOn = publishOn,
				CustomSlug = title.ToLowerInvariant().Replace(' ', '-'),
				Tags = [],
				Themes = []
			}
		};
		repository.Resources.Create(row);
		ImportRender(repository, row.ID, RenderType.HTML, $"<html>{title}</html>");
		return row;
	}

	/// <summary>Adds a page beneath a page or a database, without website properties of its own.</summary>
	private LocalNotionPage AddPage(string title, string parentID) {
		var page = new LocalNotionPage { ID = Guid.NewGuid().ToString(), Name = title.ToLowerInvariant().Replace(' ', '-'), Title = title, ParentResourceID = parentID, Keywords = [] };
		_repository.Resources.Create(page);
		ImportRender(page.ID, RenderType.HTML, $"<html>{title}</html>");
		return page;
	}

	/// <summary>Adds a file the way a pull does, without a parent, with the pages and databases that use it.</summary>
	private LocalNotionFile AddFile(string title, params string[] users) {
		var file = new LocalNotionFile { ID = Guid.NewGuid().ToString(), Title = title + ".txt", MimeType = "text/plain", References = users };
		_repository.Resources.Create(file);
		ImportRender(file.ID, RenderType.File, title);
		return file;
	}

	/// <summary>Gives a resource of the repository a file.</summary>
	private void ImportRender(string resourceID, RenderType type, string content) => ImportRender(_repository, resourceID, type, content);

	/// <summary>Gives a resource a file.</summary>
	private static void ImportRender(ILocalNotionRepository repository, string resourceID, RenderType type, string content) {
		// The repository copies it.
		var file = Path.GetTempFileName();
		File.WriteAllText(file, content);
		repository.Resources.ImportRender(resourceID, type, file);
		File.Delete(file);
	}

	#region Inner Types

	/// <summary>Keeps the warnings it is given.</summary>
	private sealed class WarningLogger : LoggerBase {

		private readonly List<string> _warnings = new();

		/// <summary>The warnings received.</summary>
		public string[] Warnings => _warnings.ToArray();

		/// <inheritdoc />
		protected override void Log(LogLevel logLevel, string message) {
			// Nothing else is kept.
			if (logLevel == LogLevel.Warning)
				_warnings.Add(message);
		}
	}

	#endregion
}
