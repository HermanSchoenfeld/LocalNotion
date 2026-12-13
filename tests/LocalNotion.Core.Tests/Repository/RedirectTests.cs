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

[TestFixture]
[Category("Integration")]
[Parallelizable(ParallelScope.Children)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class RedirectTests {
	private record Move(string From, string To);

	private string _fixtureRoot;
	private CMSLocalNotionRepository _repository;

	/// <summary>Creates a repository that publishes a website whose CMS database has no page yet.</summary>
	[SetUp]
	public async Task SetUp() {
		// The repository holds the database of its website as a pull stores it, in a folder of its own.
		_fixtureRoot = Path.Combine(Path.GetTempPath(), "localnotion-redirects-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_fixtureRoot);
		var databaseId = Guid.NewGuid().ToString();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_fixtureRoot, cmsDatabaseID: databaseId, logger: new NoOpLogger());
		_repository.Objects.Create(new Database { Id = databaseId, Title = [Text("CMS")], Description = [], Parent = new WorkspaceParent() });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = databaseId });
		_repository.Resources.Create(
			new LocalNotionDatabase { ID = databaseId, PrimaryDataSourceID = Guid.NewGuid().ToString(), Name = "cms", Title = "CMS", Keywords = [] }
		);
	}

	[TearDown]
	public void TearDown() {
		_repository?.Dispose();
		if (!Directory.Exists(_fixtureRoot))
			return;
		Assert.That(Path.GetDirectoryName(Path.GetFullPath(_fixtureRoot)), Is.EqualTo(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)));
		Assert.That(Path.GetFileName(_fixtureRoot), Does.StartWith("localnotion-redirects-"));
		Directory.Delete(_fixtureRoot, recursive: true);
	}

	/// <summary>A page whose address changes leaves a hard redirect from its old address to its new one.</summary>
	[Test]
	public void ChangingAPageAddressKeepsTheOldAddress() {
		// A published page at its first address.
		var page = AddPage(CMSPageType.Page, "articles/coding/old-name", "Old Name");

		// The page is updated with another address.
		_repository.Resources.Update(Moved(page, "articles/coding/new-name"));

		// One hard redirect dated today leads from the old address to the new one, and the website has a page at the new address only.
		var redirect = _repository.Redirects.Single();
		Assert.That(redirect.From, Is.EqualTo("articles/coding/old-name"));
		Assert.That(redirect.To, Is.EqualTo("articles/coding/new-name"));
		Assert.That(redirect.Type, Is.EqualTo(RedirectType.Hard));
		Assert.That(redirect.ResourceID, Is.EqualTo(page.ID));
		Assert.That(redirect.CreatedOn, Is.EqualTo(DateTime.UtcNow.Date));
		Assert.That(_repository.ContainsCmsItem("articles/coding/new-name"), Is.True);
		Assert.That(_repository.ContainsCmsItem("articles/coding/old-name"), Is.False);
	}

	/// <summary>A page that a pull removes and adds again under the same ID at another address leaves a redirect from its old address.</summary>
	[Test]
	public void RefreshedPageAtANewAddressKeepsTheOldAddress() {
		// A pull removes a page and adds the refreshed copy under the same ID.
		var page = AddPage(CMSPageType.Page, "articles/write-a-serializer-in-c", "Write a Serializer in C#");
		_repository.Resources.Delete(page.ID, false);

		// The refreshed copy has another address.
		AddPage(CMSPageType.Page, "articles/write-a-serializer-in-c-sharp", "Write a Serializer in C#", page.ID);

		// The old address redirects to the new one.
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move("articles/write-a-serializer-in-c", "articles/write-a-serializer-in-c-sharp") }));
	}

	/// <summary>A page that is removed and not added again leaves no redirect.</summary>
	[Test]
	public void RemovedPageKeepsNoRedirect() {
		// A published page.
		var page = AddPage(CMSPageType.Page, "articles/retired", "Retired");

		// The page is removed.
		_repository.Resources.Delete(page.ID, false);

		// No redirect was recorded.
		Assert.That(_repository.Redirects, Is.Empty);
	}

	/// <summary>A page that a pull removes and adds again at the same address leaves no redirect.</summary>
	[Test]
	public void UnchangedAddressKeepsNoRedirect() {
		// A pull removes a page.
		var page = AddPage(CMSPageType.Page, "articles/stable", "Stable");
		_repository.Resources.Delete(page.ID, false);

		// The refreshed copy comes back under the same ID and at the same address.
		AddPage(CMSPageType.Page, "articles/stable", "Stable", page.ID);

		// No redirect was recorded.
		Assert.That(_repository.Redirects, Is.Empty);
	}

	/// <summary>When a page moves twice, both of its old addresses redirect straight to the current one, and the first redirect keeps its date.</summary>
	[Test]
	public void RedirectChainsCollapseToTheCurrentAddress() {
		// A page that moved once, whose redirect is given an earlier date.
		var page = AddPage(CMSPageType.Page, "articles/first", "First");
		_repository.Resources.Update(Moved(page, "articles/second"));
		var original = _repository.Redirects.Single();
		original.CreatedOn = new DateTime(2025, 1, 1);

		// The page moves again.
		_repository.Resources.Update(Moved(page, "articles/third"));

		// Both old addresses lead to the third, and the redirect that was retargeted keeps its date.
		Assert.That(Pairs(), Is.EquivalentTo(new[] { new Move("articles/first", "articles/third"), new Move("articles/second", "articles/third") }));
		Assert.That(
			_repository.Redirects.Single(redirect => redirect.From == "articles/first").CreatedOn, Is.EqualTo(new DateTime(2025, 1, 1)),
			"A retargeted redirect keeps its date."
		);
	}

	/// <summary>A page that moves back to the address it came from keeps only the redirect from the address it left last.</summary>
	[Test]
	public void MovingBackReplacesTheReverseRedirect() {
		// A page that moved from one address to another.
		var page = AddPage(CMSPageType.Page, "articles/a", "A");
		_repository.Resources.Update(Moved(page, "articles/b"));

		// The page moves back.
		_repository.Resources.Update(Moved(page, "articles/a"));

		// Only the redirect from the second address to the first remains.
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move("articles/b", "articles/a") }));
	}

	/// <summary>A new page at an address that redirects elsewhere takes the address, and the redirect is removed.</summary>
	[Test]
	public void APageAtARedirectedAddressRemovesTheRedirect() {
		// A page that moved away from its old address.
		var page = AddPage(CMSPageType.Page, "articles/old", "Old");
		_repository.Resources.Update(Moved(page, "articles/new"));

		// Another page is published at the old address.
		AddPage(CMSPageType.Page, "articles/old", "Another Old");

		// The old address no longer redirects.
		Assert.That(_repository.Redirects, Is.Empty);
	}

	[Test]
	public void LiveAddressesAreNeverRedirected() {
		// Two published pages.
		AddPage(CMSPageType.Page, "articles/live", "Live");
		AddPage(CMSPageType.Page, "articles/other", "Other");

		// A redirect from the address of a page, from the home page or to its own address is refused.
		Assert.That(_repository.AddRedirect("articles/live", "articles/other"), Is.False);
		Assert.That(_repository.AddRedirect("/", "articles/other"), Is.False, "The home page is never redirected.");
		Assert.That(_repository.AddRedirect("articles/other", "/articles/other/"), Is.False, "An address is never redirected to itself.");
		Assert.That(_repository.Redirects, Is.Empty);
	}

	/// <summary>The page that sections make up redirects to its new address once the last of its sections has moved there.</summary>
	[Test]
	public void SectionsRedirectTheirPageOnceItHasNoSectionsLeft() {
		// Two sections of one page.
		var first = AddPage(CMSPageType.Section, "services/old#first", "First");
		var second = AddPage(CMSPageType.Section, "services/old#second", "Second");

		// While one section stays, nothing redirects.
		_repository.Resources.Update(Moved(first, "services/new#first"));
		Assert.That(_repository.Redirects, Is.Empty, "The old page is still served by its other section.");

		// Once the second section has moved as well, the old page redirects to the new one.
		_repository.Resources.Update(Moved(second, "services/new#second"));
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move("services/old", "services/new") }));
	}

	/// <summary>A category redirects to the new category once the last of its pages has moved there.</summary>
	[Test]
	public void CategoriesRedirectOnceTheirLastPageMoves() {
		// Two pages of one category.
		var first = AddPage(CMSPageType.Page, "articles/old-category/first", "First");
		var second = AddPage(CMSPageType.Page, "articles/old-category/second", "Second");

		// The first page that moves gets a redirect of its own, and the category does not.
		_repository.Resources.Update(Moved(first, "articles/new-category/first"));
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move("articles/old-category/first", "articles/new-category/first") }));

		// When the second page has moved as well, the category redirects too.
		_repository.Resources.Update(Moved(second, "articles/new-category/second"));
		Assert.That(Pairs(), Is.EquivalentTo(new[] {
			new Move("articles/old-category/first", "articles/new-category/first"),
			new Move("articles/old-category/second", "articles/new-category/second"),
			new Move("articles/old-category", "articles/new-category")
		}));
	}

	/// <summary>A gallery card whose address changes leaves a redirect from its old address.</summary>
	[Test]
	public void GalleryCardsKeepTheirOldAddress() {
		// A card of a gallery.
		var card = AddPage(CMSPageType.Gallery, "catalogue/old-card", "Old Card");

		// The card gets another address.
		_repository.Resources.Update(Moved(card, "catalogue/new-card"));

		// The old address redirects to the new one.
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move("catalogue/old-card", "catalogue/new-card") }));
	}

	/// <summary>A page whose title changes leaves a redirect from the address of its old raw export to the address of the new one.</summary>
	[Test]
	public void RetitledPageKeepsItsOldRawAddress() {
		// A page's raw export lives at an address derived from its title.
		var page = AddRawPage("Old Title");
		var oldSlug = page.Renders[RenderType.HTML].Slug;
		_repository.Resources.Delete(page.ID, false);

		// The refreshed copy has a new title, and its export is imported again.
		var refreshed = new LocalNotionPage { ID = page.ID, Name = "raw-" + page.ID, Title = "New Title", ParentResourceID = _repository.CMSDatabaseID, Keywords = [] };
		_repository.Resources.Create(refreshed);
		var importedPath = ImportRender(refreshed.ID);

		// The export has a new address and its file exists, and the old address redirects to the new one.
		var newSlug = _repository.Resources.Get(page.ID).Renders[RenderType.HTML].Slug;
		Assert.That(oldSlug, Does.EndWith("old-title"));
		Assert.That(newSlug, Does.EndWith("new-title"));
		Assert.That(File.Exists(importedPath), Is.True);
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move(oldSlug, newSlug) }));
	}

	/// <summary>Importing a render at an address that redirects elsewhere removes the redirect.</summary>
	[Test]
	public void ImportedRenderRemovesARedirectFromItsAddress() {
		// A page whose export was removed, and a redirect from the address that the export had.
		var page = AddRawPage("Page");
		var slug = page.Renders[RenderType.HTML].Slug;
		_repository.Resources.RemoveRender(page.ID, RenderType.HTML);
		Assert.That(_repository.AddRedirect(slug, "articles/elsewhere"), Is.True);

		// The export is imported again.
		ImportRender(page.ID);

		// The redirect is gone.
		Assert.That(_repository.Redirects, Is.Empty);
	}

	[Test]
	public void ManualRedirectsReplaceAndRemove() {
		// A redirect that is added by hand is stored with its type, and its addresses without the slashes around them.
		Assert.That(_repository.AddRedirect("/legacy/", "articles/current", RedirectType.Soft), Is.True);
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move("legacy", "articles/current") }), "Addresses are stored site-relative without slashes.");
		Assert.That(_repository.Redirects.Single().Type, Is.EqualTo(RedirectType.Soft));

		// The redirect can be removed once.
		Assert.That(_repository.RemoveRedirect("legacy"), Is.True);
		Assert.That(_repository.RemoveRedirect("legacy"), Is.False);
		Assert.That(_repository.Redirects, Is.Empty);
	}

	[Test]
	public async Task RedirectsPersistInTheRegistry() {
		// A registry that is saved without redirects has no entry for them.
		var registryPath = _repository.Paths.GetRegistryFilePath(FileSystemPathType.Absolute);
		await _repository.SaveAsync();
		Assert.That(JObject.Parse(await File.ReadAllTextAsync(registryPath)).ContainsKey("redirects"), Is.False, "A registry without redirects keeps its shape.");

		// A redirect that is added is saved with its addresses, its type and a date.
		_repository.AddRedirect("articles/old", "articles/new");
		await _repository.SaveAsync();
		var stored = (JObject)JObject.Parse(await File.ReadAllTextAsync(registryPath))["redirects"].Single();
		Assert.That(stored["from"].Value<string>(), Is.EqualTo("articles/old"));
		Assert.That(stored["to"].Value<string>(), Is.EqualTo("articles/new"));
		Assert.That(stored["type"].Value<string>(), Is.EqualTo("Hard"));
		Assert.That(stored.ContainsKey("created_on"), Is.True);
		_repository.Dispose();

		// A repository that is opened from the same folder reads the redirect back with today's date.
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.Open(_fixtureRoot, new NoOpLogger());
		Assert.That(Pairs(), Is.EqualTo(new[] { new Move("articles/old", "articles/new") }));
		Assert.That(_repository.Redirects.Single().CreatedOn, Is.EqualTo(DateTime.UtcNow.Date));
	}

	private Move[] Pairs() => _repository.Redirects.Select(redirect => new Move(redirect.From, redirect.To)).ToArray();

	/// <summary>Adds a published page of the website at an address, under a new ID or under the ID of a page that was removed.</summary>
	private LocalNotionPage AddPage(CMSPageType type, string slug, string title, string id = null) {
		// The Notion object and its graph are stored only when the repository does not hold them yet, as it may for a page that is added again.
		id ??= Guid.NewGuid().ToString();
		if (!_repository.Objects.Contains(id)) {
			_repository.Objects.Create(new Page {
				Id = id,
				Parent = new PageParent { PageId = _repository.CMSDatabaseID },
				Properties = new Dictionary<string, PropertyValue> { ["Name"] = new TitlePropertyValue { Id = "title", Title = [Text(title)] } }
			});
			_repository.Graphs.Create(new NotionObjectGraph { ObjectID = id });
		}
		var page = new LocalNotionPage {
			ID = id,
			Name = "page-" + id,
			Title = title,
			ParentResourceID = _repository.CMSDatabaseID,
			Keywords = [title.ToLowerInvariant()],
			CMSProperties = Properties(type, slug)
		};
		_repository.Resources.Create(page);
		return page;
	}

	/// <summary>Adds a page without CMS properties and imports an HTML export for it.</summary>
	private LocalNotionPage AddRawPage(string title) {
		// The page is returned as the repository holds it once the export is imported.
		var page = new LocalNotionPage { ID = Guid.NewGuid().ToString(), Title = title, ParentResourceID = _repository.CMSDatabaseID, Keywords = [] };
		page.Name = "raw-" + page.ID;
		_repository.Resources.Create(page);
		ImportRender(page.ID);
		return (LocalNotionPage)_repository.Resources.Get(page.ID);
	}

	/// <summary>Imports an empty HTML document as the HTML render of a resource and returns where the repository put it.</summary>
	private string ImportRender(string resourceID) {
		// The repository copies the file, which is written into the folder of the test.
		var file = Path.Combine(_fixtureRoot, "render-" + Guid.NewGuid().ToString("N") + ".html");
		File.WriteAllText(file, "<html></html>");
		return _repository.Resources.ImportRender(resourceID, RenderType.HTML, file);
	}

	private static LocalNotionPage Moved(LocalNotionPage page, string slug) => new() {
		ID = page.ID,
		Name = page.Name,
		Title = page.Title,
		ParentResourceID = page.ParentResourceID,
		Keywords = page.Keywords,
		CMSProperties = Properties(page.CMSProperties.PageType, slug)
	};

	private static CMSProperties Properties(CMSPageType type, string slug)
		=> new() { PageType = type, Status = CMSPageStatus.Published, CustomSlug = slug, Themes = [], Tags = [] };

	private static RichTextText Text(string text) => new() { PlainText = text, Text = new Text { Content = text } };
}
