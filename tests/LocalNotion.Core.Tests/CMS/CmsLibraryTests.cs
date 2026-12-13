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
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

/// <summary>
/// The Library type of the CMS: which branches are libraries, how a page of one is rendered inside the library's frame, and the one file that
/// holds a library's hierarchy for all of its pages.
/// </summary>
[TestFixture]
[Category("Integration")]
[Parallelizable(ParallelScope.Children)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CmsLibraryTests {

	private string _fixtureRoot;
	private CMSLocalNotionRepository _repository;

	/// <summary>Gives each test a folder of its own.</summary>
	[SetUp]
	public void SetUp() {
		// The repository is created by the test, in the mode it needs.
		_fixtureRoot = Path.Combine(Path.GetTempPath(), "localnotion-cms-library-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_fixtureRoot);
	}

	/// <summary>Removes the test's folder, and nothing outside the temporary folder.</summary>
	[TearDown]
	public void TearDown() {
		// The folder is removed even when the repository fails to close.
		try {
			_repository?.Dispose();
		} finally {
			if (!Path.GetFullPath(_fixtureRoot).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException("Fixture escaped its temporary parent.");
			if (Directory.Exists(_fixtureRoot))
				Directory.Delete(_fixtureRoot, recursive: true);
		}
	}

	/// <summary>A branch that holds Library pages alone is a library at every depth, and its pages stay pages of their own.</summary>
	[Test]
	public async Task EveryTopicOfABranchOfLibraryPagesIsALibrary() {
		// A library with a page of its own, two topics and a topic inside a topic.
		await CreateRepository();
		var pages = AddLibrary();

		// The library and each topic list the pages beneath them.
		foreach (var slug in new[] { "docs", "docs/guide", "docs/reference", "docs/reference/api" })
			Assert.That(_repository.GetCMSItem(slug).ItemType, Is.EqualTo(CMSItemType.LibraryPage), slug);
		Assert.That(_repository.GetCMSItem("docs").Parts, Is.EquivalentTo(pages.Select(page => page.ID)));
		Assert.That(_repository.GetCMSItem("docs/reference").Parts, Is.EquivalentTo(new[] { pages[3].ID, pages[4].ID }));
		Assert.That(pages.Select(page => _repository.GetCMSItem(page.CMSProperties.CustomSlug).ItemType), Is.All.EqualTo(CMSItemType.Page));
		Assert.That(_repository.CMSDatabase.GetContent("docs").Title, Is.EqualTo("Docs"));
		Assert.That(_repository.CMSDatabase.GetContent("docs/reference/api").Title, Is.EqualTo("API"));
	}

	/// <summary>A header places no topic: a topic that holds a header alone keeps the order of its address among the topics.</summary>
	[Test]
	public async Task AHeaderGivesItsTopicNoPlace() {
		// The first topic by address has a header, which has a place in the first view as every row has.
		await CreateRepository();
		AddLibrary();
		AddPage(CMSPageType.Header, ["Docs"], "Guide", sequence: 7);

		// The topics stand in the order of their addresses, as they do without the header.
		Assert.That(
			_repository.CMSDatabase.GetContent("docs").Children.Select(topic => topic.Slug),
			Is.EqualTo(new[] { "docs/guide", "docs/intro", "docs/reference" })
		);
	}

	/// <summary>One ordinary page turns the branches above it into an article collection, which still lists the library pages beneath it.</summary>
	[Test]
	public async Task AnOrdinaryPageLeavesAnArticleCollectionAboveIt() {
		// An ordinary page stands beside the Library pages of one topic.
		await CreateRepository();
		var pages = AddLibrary();
		var ordinary = AddPage(CMSPageType.Page, ["Docs", "Guide"], "Plain");

		// The topic and the branch above it list articles. The other topic is still a library, now the topmost one of its pages.
		Assert.That(_repository.GetCMSItem("docs").ItemType, Is.EqualTo(CMSItemType.CategoryPage));
		Assert.That(_repository.GetCMSItem("docs/guide").ItemType, Is.EqualTo(CMSItemType.CategoryPage));
		Assert.That(_repository.GetCMSItem("docs/reference").ItemType, Is.EqualTo(CMSItemType.LibraryPage));
		Assert.That(_repository.GetCMSItem("docs").Parts, Is.EquivalentTo(pages.Append(ordinary).Select(page => page.ID)));
		Assert.That(Templates(Builder().Build(_repository.GetCMSItem("docs"))).Select(template => template.Template),
			Does.Contain("articles").And.Not.Contain("library_listing"));
		Assert.That(Frame(Builder().Build(_repository.GetCMSItem(pages[3].CMSProperties.CustomSlug))).Tokens["library_key"], Is.EqualTo("docs/reference"));

		// A Library page beside an ordinary page belongs to no library, so it is rendered as the article that it is there.
		var beside = Builder().Build(_repository.GetCMSItem(pages[1].CMSProperties.CustomSlug));
		Assert.That(beside.Themes.First(), Is.EqualTo("cms"));
		Assert.That(Templates(beside).Select(template => template.Template), Does.Not.Contain("library_article"));
	}

	/// <summary>A listing is drawn as what its branch is now, also when its stored item still has the type it had before.</summary>
	[Test]
	public async Task AListingFollowsItsBranchWhenTheLastOrdinaryPageGoes() {
		// The removal of the ordinary page leaves the stored items as they are.
		await CreateRepository();
		AddLibrary();
		var ordinary = AddPage(CMSPageType.Page, ["Docs", "Guide"], "Plain");
		_repository.Resources.Delete(ordinary.ID, false);
		var listing = _repository.GetCMSItem("docs");
		Assert.That(listing.ItemType, Is.EqualTo(CMSItemType.CategoryPage));

		// The branch holds Library pages alone again, so its listing is a library's.
		Assert.That(Templates(Builder().Build(listing)).Select(template => template.Template), Does.Contain("library_listing").And.Not.Contain("articles"));
	}

	/// <summary>A page of a library keeps its own document inside the frame that the library's theme draws around it.</summary>
	[Test]
	public async Task ALibraryPageStandsInsideTheLibrarysFrame() {
		// Build the page of a topic.
		await CreateRepository();
		var pages = AddLibrary();
		var item = _repository.GetCMSItem(pages[2].CMSProperties.CustomSlug);
		var document = Builder().Build(item);

		// The frame is the document, and it says which library and which place it shows.
		var frame = Frame(document);
		Assert.That(document.Themes.First(), Is.EqualTo("cms_library"));
		Assert.That(document.ShowPageHeader, Is.False);
		Assert.That(document.Title, Is.EqualTo("Second"));
		Assert.That(frame.Tokens["library_key"], Is.EqualTo("docs"));
		Assert.That(frame.Tokens["library_current"], Is.EqualTo("docs/guide/second"));
		Assert.That(frame.Tokens["library_url"], Is.EqualTo("https://example.test/docs"));
		Assert.That(frame.Tokens["library_title"], Is.EqualTo("Docs"));

		// The page itself is a fragment with the Themes of an ordinary page, and it has the navigation that an article has.
		var article = (DocumentBlock)frame.Slots["article"];
		Assert.That(article.RenderFrame, Is.False);
		Assert.That(article.ShowPageHeader, Is.True);
		Assert.That(article.Themes, Is.EqualTo(new[] { "cms", "text_justify" }));
		Assert.That(document.Themes, Is.EqualTo(new[] { "cms_library", "text_justify" }));
		Assert.That(article.Children.OfType<Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock>().Count(), Is.EqualTo(1));
	}

	/// <summary>A page carries the way to itself, and a listing also what its own topic holds. Neither depends on a page that it does not list.</summary>
	[Test]
	public async Task APageCarriesItsWayAndAListingItsOwnTopic() {
		// The page of a topic names the topic and itself.
		await CreateRepository();
		var pages = AddLibrary();
		var page = Navigation(Builder().Build(_repository.GetCMSItem(pages[2].CMSProperties.CustomSlug)));
		Assert.That(Places(page), Is.EqualTo(new[] { "topic docs/guide", "entry docs/guide/second" }));
		Assert.That(page.Single(place => place.Template == "library_topic").Tokens["state"], Is.EqualTo(" ln-library-open ln-library-on-path"));
		Assert.That(page.Single(place => place.Template == "library_topic").Tokens["count"], Is.Empty, "The count of a topic changes with the pages beside this one.");
		Assert.That(page.Single(place => place.Template == "library_entry").Tokens["current"], Is.EqualTo("page"));

		// The listing of a topic names its pages in the order of the listing, then its topics with their counts.
		var topic = Navigation(Builder().Build(_repository.GetCMSItem("docs/reference")));
		Assert.That(Places(topic), Is.EqualTo(new[] { "topic docs/reference", "entry docs/reference/third", "topic docs/reference/api" }));
		Assert.That(topic.First().Tokens["state"], Is.EqualTo(" ln-library-open ln-library-on-path ln-library-current"));
		Assert.That(topic.First().Tokens["count"], Is.EqualTo("2"));
		Assert.That(topic.Last().Tokens["state"], Is.Empty);
		Assert.That(topic.Last().Tokens["count"], Is.EqualTo("1"));

		// The library's own listing names its page and its topics, and says how much it holds.
		var library = Builder().Build(_repository.GetCMSItem("docs"));
		Assert.That(Places(Navigation(library)), Is.EqualTo(new[] { "entry docs/intro", "topic docs/guide", "topic docs/reference" }));
		Assert.That(Templates(library).Single(template => template.Template == "library_header_root").Tokens["library_lead"], Is.EqualTo("5 articles in 2 topics"));
		var header = Templates(Builder().Build(_repository.GetCMSItem("docs/reference/api"))).Single(template => template.Template == "library_header");
		Assert.That(header.Tokens["library_heading"], Is.EqualTo("API"));
		Assert.That(header.Tokens["library_lead"], Is.EqualTo("1 article"));
		Assert.That(
			((Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock)header.Slots["breadcrumb"]).Items
				.Select(step => step.Reference.Label + (step.IsCurrent ? "*" : "")),
			Is.EqualTo(new[] { "Docs", "Reference", "API*" })
		);
	}

	/// <summary>A page inside a page of a library belongs to the library with that page: it has the frame and a place under its page.</summary>
	[Test]
	public async Task APageInsideALibraryPageStandsInTheFrameUnderItsPage() {
		// A page of a topic holds two pages, which it shows in another order than their addresses have.
		await CreateRepository();
		var pages = AddLibrary();
		var alpha = AddInsidePage(pages[2], "Alpha");
		var beta = AddInsidePage(pages[2], "Beta");
		ShowInside(pages[2], beta, alpha);

		// A page inside stands in the frame, says where it is, and carries the way to itself through the page that holds it.
		var document = Builder().Build(_repository.GetCMSItem("docs/guide/second/beta"));
		Assert.That(document.Themes.First(), Is.EqualTo("cms_library"));
		Assert.That(Frame(document).Tokens["library_key"], Is.EqualTo("docs"));
		Assert.That(Frame(document).Tokens["library_current"], Is.EqualTo("docs/guide/second/beta"));
		var inside = Navigation(document);
		Assert.That(Places(inside), Is.EqualTo(new[] { "topic docs/guide", "book docs/guide/second", "entry docs/guide/second/beta" }));
		Assert.That(inside[1].Tokens["state"], Is.EqualTo(" ln-library-open ln-library-on-path"));
		Assert.That(inside[1].Tokens["current"], Is.EqualTo("false"));
		Assert.That(inside[2].Tokens["current"], Is.EqualTo("page"));

		// The page that holds them lists them in the order in which it shows them.
		var holder = Navigation(Builder().Build(_repository.GetCMSItem("docs/guide/second")));
		Assert.That(Places(holder), Is.EqualTo(new[] {
			"topic docs/guide", "book docs/guide/second", "entry docs/guide/second/beta", "entry docs/guide/second/alpha"
		}));
		Assert.That(holder[1].Tokens["state"], Is.EqualTo(" ln-library-open ln-library-on-path ln-library-current"));
		Assert.That(holder[1].Tokens["current"], Is.EqualTo("page"));

		// Its topic names it closed, because the pages inside it change without the topic.
		var topic = Navigation(Builder().Build(_repository.GetCMSItem("docs/guide")));
		Assert.That(Places(topic), Is.EqualTo(new[] { "topic docs/guide", "book docs/guide/second", "entry docs/guide/first" }));
		Assert.That(topic[1].Tokens["state"], Is.Empty);

		// The file of the whole hierarchy names them under their page, which is also their place in the order of previous and next.
		Render(_repository.CMSItems.ToArray());
		Assert.That(Hierarchy().QuerySelectorAll(".ln-library-entry").Select(place => place.GetAttribute("data-ln-library-slug")).Take(4), Is.EqualTo(new[] {
			"docs/intro", "docs/guide/second", "docs/guide/second/beta", "docs/guide/second/alpha"
		}));
		Assert.That(Hierarchy().QuerySelectorAll(".ln-library-book > .ln-library-entries > .ln-library-entry > a").Select(link => link.TextContent),
			Is.EqualTo(new[] { "Beta", "Alpha" }));
	}

	/// <summary>A library refers to the pages inside its pages, so that their change renders its hierarchy again, and lists none of them as an article.</summary>
	[Test]
	public async Task ALibraryRefersToThePagesInsideItsPagesWithoutListingThem() {
		// A page of a topic holds a page, and so does that page.
		await CreateRepository();
		var pages = AddLibrary();
		var inside = AddInsidePage(pages[2], "Alpha");
		var deeper = AddInsidePage(inside, "Deep");

		// The library and the topic refer to both. The other topic does not.
		Assert.That(_repository.GetCMSItem("docs").Parts, Is.EquivalentTo(pages.Append(inside).Append(deeper).Select(page => page.ID)));
		Assert.That(_repository.GetCMSItem("docs/guide").Parts, Is.EquivalentTo(new[] { pages[1].ID, pages[2].ID, inside.ID, deeper.ID }));
		Assert.That(_repository.GetCMSItem("docs/reference").Parts, Is.EquivalentTo(new[] { pages[3].ID, pages[4].ID }));
		Assert.That(_repository.CMSDatabase.GetContent("docs").Type, Is.EqualTo(CMSContentType.Library));

		// The listings count and show the articles alone.
		Render(_repository.CMSItems.ToArray());
		var topic = Parse(_repository.GetCMSItem("docs/guide").RenderPath);
		Assert.That(topic.QuerySelectorAll(".ln-library-page .article-summary .ln-article-title").Select(title => title.TextContent),
			Is.EqualTo(new[] { "Second", "First" }));
		Assert.That(topic.QuerySelector(".ln-library-lead").TextContent, Is.EqualTo("2 articles"));
		Assert.That(Parse(_repository.GetCMSItem("docs").RenderPath).QuerySelector(".ln-library-lead").TextContent, Is.EqualTo("5 articles in 2 topics"));

		// A page inside a page inside a page has the frame too, and the file of the hierarchy names it under both.
		var page = Parse(_repository.GetCMSItem("docs/guide/second/alpha/deep").RenderPath);
		Assert.That(page.QuerySelector(".ln-library-main > .ln-page-content #page-title").TextContent, Is.EqualTo("Deep"));
		Assert.That(page.QuerySelector(".ln-library").GetAttribute("data-ln-library-current"), Is.EqualTo("docs/guide/second/alpha/deep"));
		Assert.That(page.QuerySelectorAll(".ln-library-tree .ln-library-book").Select(book => book.GetAttribute("data-ln-library-slug")),
			Is.EqualTo(new[] { "docs/guide/second", "docs/guide/second/alpha" }));
		Assert.That(Hierarchy().QuerySelectorAll(".ln-library-entry").Select(place => place.GetAttribute("data-ln-library-slug")), Is.EqualTo(new[] {
			"docs/intro", "docs/guide/second", "docs/guide/second/alpha", "docs/guide/second/alpha/deep", "docs/guide/first", "docs/reference/third",
			"docs/reference/api/fourth"
		}));
		Assert.That(Hierarchy().QuerySelectorAll(".ln-library-count").Select(count => count.TextContent), Is.EqualTo(new[] { "2", "2", "1" }));

		// A retitled page inside renders what refers to it: its own page, its topic and the library with the hierarchy's file.
		deeper.Title = "Deep, revised";
		_repository.Resources.Update(deeper);
		var affected = _repository.CMSItems.Where(item => item.ReferencesResource(deeper.ID)).ToArray();
		Assert.That(affected.Select(item => item.Slug), Is.EquivalentTo(new[] { "docs/guide/second/alpha/deep", "docs/guide", "docs" }));
		Render(affected);
		Assert.That(File.ReadAllText(Absolute(_repository.GetCMSItem("docs").LibraryIndexPath)), Does.Contain("Deep, revised"));
	}

	/// <summary>A page inside an ordinary page stays the ordinary page that it was, also when its own row is a Library page elsewhere.</summary>
	[Test]
	public async Task APageInsideAnOrdinaryPageHasNoFrame() {
		// An ordinary page beside the library holds a page.
		await CreateRepository();
		AddLibrary();
		var ordinary = AddPage(CMSPageType.Page, ["Notes"], "Plain");
		var inside = AddInsidePage(ordinary, "Alpha");

		// Neither has the frame, and the article collection above them lists the ordinary page alone.
		foreach (var slug in new[] { ordinary.CMSProperties.CustomSlug, inside.CMSProperties.CustomSlug }) {
			var document = Builder().Build(_repository.GetCMSItem(slug));
			Assert.That(document.Themes.First(), Is.EqualTo("cms"), slug);
			Assert.That(Templates(document).Select(template => template.Template), Does.Not.Contain("library_article"), slug);
		}
		Assert.That(_repository.GetCMSItem("notes").ItemType, Is.EqualTo(CMSItemType.CategoryPage));
		Assert.That(_repository.GetCMSItem("notes").Parts, Is.EqualTo(new[] { ordinary.ID }));
	}

	/// <summary>The library's own page writes the whole hierarchy into one file, and every page of the library loads that file.</summary>
	[TestCase(LocalNotionMode.Online)]
	[TestCase(LocalNotionMode.Offline)]
	public async Task RenderWritesTheHierarchyOnceAndEveryPageLoadsIt(LocalNotionMode mode) {
		// Render the whole website.
		await CreateRepository(mode);
		var pages = AddLibrary();
		Render(_repository.CMSItems.ToArray());

		// Only the library itself has the file. Its name follows the library's first page.
		var library = _repository.GetCMSItem("docs");
		Assert.That(library.LibraryIndexPath, Is.EqualTo(Path.ChangeExtension(library.RenderPath, null) + "_library.js"));
		Assert.That(_repository.CMSItems.Where(item => item != library).Select(item => item.LibraryIndexPath), Is.All.Null);
		Assert.That(library.Dirty, Is.False);

		// The file hands the hierarchy over under the library's key: a topic's own pages before its topics, each topic with its count.
		var script = File.ReadAllText(Absolute(library.LibraryIndexPath));
		Assert.That(script, Does.StartWith("(window.localNotionLibraries = window.localNotionLibraries || {})[\"docs\"] = \""));
		var markup = Newtonsoft.Json.JsonConvert.DeserializeObject<string>(script[script.IndexOf("] = ", StringComparison.Ordinal)..][4..].TrimEnd('\n', ';'));
		var hierarchy = new HtmlParser().ParseDocument(markup);
		Assert.That(hierarchy.QuerySelectorAll("[data-ln-library-slug]").Select(place => place.GetAttribute("data-ln-library-slug")), Is.EqualTo(new[] {
			"docs", "docs/intro", "docs/guide", "docs/guide/second", "docs/guide/first", "docs/reference", "docs/reference/third", "docs/reference/api",
			"docs/reference/api/fourth"
		}));
		Assert.That(hierarchy.QuerySelectorAll(".ln-library-topic > .ln-library-row > .ln-library-count").Select(count => count.TextContent),
			Is.EqualTo(new[] { "2", "2", "1" }));
		Assert.That(hierarchy.QuerySelectorAll("[aria-current=page], .ln-library-open"), Is.Empty, "The file is the same for every page, so it marks none.");
		var expectedUrl = mode == LocalNotionMode.Online
			? "https://example.test/docs/guide/second"
			: Path.GetFileName(_repository.GetCMSItem("docs/guide/second").RenderPath);
		Assert.That(hierarchy.QuerySelectorAll(".ln-library-entry-link").Single(link => link.TextContent == "Second").GetAttribute("href"), Is.EqualTo(expectedUrl));

		// A page and a listing name the file where their visitors find it, for the theme's script to ask for.
		var expectedReference = mode == LocalNotionMode.Online ? "https://example.test/" + library.LibraryIndexPath : Path.GetFileName(library.LibraryIndexPath);
		foreach (var item in new[] { _repository.GetCMSItem(pages[2].CMSProperties.CustomSlug), _repository.GetCMSItem("docs/reference"), library }) {
			var document = Parse(item.RenderPath);
			Assert.That(document.QuerySelectorAll(".ln-library [data-ln-library-index]").Select(element => element.GetAttribute("data-ln-library-index")),
				Is.EqualTo(new[] { expectedReference }), item.Slug);
			Assert.That(document.QuerySelectorAll(".ln-library script").Select(element => element.GetAttribute("src")),
				Has.Exactly(1).EndsWith("resources/js/library.js"), item.Slug);
			Assert.That(document.QuerySelector(".ln-library").GetAttribute("data-ln-library"), Is.EqualTo("docs"), item.Slug);
		}

		// The page's own content stands in the middle column, with its title and the contents list that the rail repeats.
		var article = Parse(_repository.GetCMSItem(pages[2].CMSProperties.CustomSlug).RenderPath);
		Assert.That(article.QuerySelector(".ln-library-main > .ln-page-content #page-title").TextContent, Is.EqualTo("Second"));
		Assert.That(article.QuerySelectorAll(".ln-library-main .ln-page-children h1[id]").Select(heading => heading.TextContent.Trim()),
			Is.EqualTo(new[] { "Overview" }));
		Assert.That(article.QuerySelectorAll(".ln-library-rail .ln-library-toc, .ln-library-bar-panel .ln-library-toc, .ln-library-pager"), Has.Length.EqualTo(3));
		Assert.That(article.QuerySelector(".ln-library").GetAttribute("data-ln-library-current"), Is.EqualTo("docs/guide/second"));
		Assert.That(article.QuerySelectorAll("main").Length, Is.EqualTo(1));

		// A topic's listing keeps the summaries of an article listing under its way and its name.
		var topic = Parse(_repository.GetCMSItem("docs/guide").RenderPath);
		Assert.That(topic.QuerySelectorAll(".ln-library-page .article-summary .ln-article-title").Select(title => title.TextContent),
			Is.EqualTo(new[] { "Second", "First" }));
		Assert.That(topic.QuerySelector(".ln-library-heading").TextContent, Is.EqualTo("Guide"));
		Assert.That(topic.QuerySelector(".ln-library-lead").TextContent, Is.EqualTo("2 articles"));
		Assert.That(topic.QuerySelectorAll(".ln-library-header .breadcrumb-item").Select(step => step.TextContent.Trim()), Is.EqualTo(new[] { "Docs", "Guide" }));
		Assert.That(Parse(library.RenderPath).QuerySelector(".ln-library-heading"), Is.Null, "The library's own page has the header that the website gives it.");
	}

	/// <summary>A changed page renders the library's listings and its file again, and leaves the pages beside it as they are.</summary>
	[Test]
	public async Task AChangedPageLeavesThePagesBesideItAsTheyAre() {
		// Render the website, then retitle one page as a pull would.
		await CreateRepository();
		var pages = AddLibrary();
		Render(_repository.CMSItems.ToArray());
		var beside = _repository.GetCMSItem(pages[1].CMSProperties.CustomSlug);
		var before = File.ReadAllBytes(Absolute(beside.RenderPath));
		pages[2].Title = "Second, revised";
		_repository.Resources.Update(pages[2]);

		// A pull renders what refers to the page: its own page, its topic and the library. The page beside it is not among them.
		var affected = _repository.CMSItems.Where(item => item.ReferencesResource(pages[2].ID)).ToArray();
		Assert.That(affected.Select(item => item.Slug), Is.EquivalentTo(new[] { "docs/guide/second", "docs/guide", "docs" }));
		Render(affected);

		// The hierarchy that the untouched page loads has the new title.
		Assert.That(File.ReadAllText(Absolute(_repository.GetCMSItem("docs").LibraryIndexPath)), Does.Contain("Second, revised"));
		Assert.That(File.ReadAllBytes(Absolute(beside.RenderPath)), Is.EqualTo(before));
	}

	/// <summary>The file goes with its library, and a library that becomes a topic of a larger one hands its file on.</summary>
	[Test]
	public async Task TheHierarchyFileGoesWithItsLibrary() {
		// A rendered library of one topic.
		await CreateRepository();
		var first = AddPage(CMSPageType.Library, ["Docs", "Guide"], "First");
		Render(_repository.CMSItems.ToArray());
		var index = Absolute(_repository.GetCMSItem("docs").LibraryIndexPath);
		Assert.That(File.Exists(index), Is.True);

		// Without its last page the library is gone, with every file that it wrote.
		_repository.Resources.Delete(first.ID, false);
		Assert.That(_repository.ContainsCmsItem("docs"), Is.False);
		Assert.That(File.Exists(index), Is.False);
	}

	/// <summary>A page that everybody may read does not ask for the hierarchy of a library that asks for a password.</summary>
	[Test]
	public async Task APublicPageOfAProtectedLibraryDoesNotAskForItsHierarchy() {
		// One page of the library is protected, so the library's own page and its file are.
		await CreateRepository();
		var open = AddPage(CMSPageType.Library, ["Docs", "Guide"], "Open");
		var closed = AddPage(CMSPageType.Library, ["Docs", "Guide"], "Closed", authentication: "reader:secret");
		Render(_repository.CMSItems.ToArray());
		var library = _repository.GetCMSItem("docs");
		Assert.That(library.Auth, Is.Not.Empty);

		// The protected page names the file, which its visitors get with their credential. The public page shows its own way alone.
		var protectedPage = Parse(_repository.GetCMSItem(closed.CMSProperties.CustomSlug).RenderPath);
		Assert.That(protectedPage.QuerySelectorAll(".ln-library [data-ln-library-index]"), Has.Length.EqualTo(1));
		var publicPage = Parse(_repository.GetCMSItem(open.CMSProperties.CustomSlug).RenderPath);
		Assert.That(publicPage.QuerySelectorAll(".ln-library [data-ln-library-index]"), Is.Empty);
		Assert.That(publicPage.QuerySelectorAll(".ln-library script").Select(script => script.GetAttribute("src")), Has.Exactly(1).EndsWith("resources/js/library.js"));
		Assert.That(publicPage.QuerySelectorAll(".ln-library-tree [data-ln-library-slug]").Select(place => place.GetAttribute("data-ln-library-slug")),
			Is.EqualTo(new[] { "docs", "docs/guide", "docs/guide/open" }));

		// The host asks for the library's credential before it hands the file out.
		await NginxMappingsGenerator.GenerateNGinxFiles(_repository);
		var location = Location(await File.ReadAllTextAsync(NginxMappingsGenerator.CalculateMappingFile(_repository)), "/" + library.LibraryIndexPath);
		Assert.That(location, Does.Contain("if ($http_authorization != \"Basic " + "reader:secret".ToBase64() + "\")").And.Contain("return 401;"));
	}

	/// <summary>The host serves the file under its own address, tells browsers to ask for it again, and keeps it when it clears old renders.</summary>
	[Test]
	public async Task TheHostServesTheHierarchyFileWithoutLettingItGoStale() {
		// Render a library and generate its hosting files.
		await CreateRepository();
		AddLibrary();
		Render(_repository.CMSItems.ToArray());
		var library = _repository.GetCMSItem("docs");
		await NginxMappingsGenerator.GenerateNGinxFiles(_repository);

		// The file has a location that names its type and makes a browser or a proxy check for a newer one.
		var location = Location(await File.ReadAllTextAsync(NginxMappingsGenerator.CalculateMappingFile(_repository)), "/" + library.LibraryIndexPath);
		Assert.That(location, Does.Contain("try_files \"/" + library.LibraryIndexPath + "\" =404;"));
		Assert.That(location, Does.Contain("default_type application/javascript;"));
		Assert.That(location, Does.Contain("add_header Cache-Control \"no-cache\";"));
		Assert.That(location, Does.Not.Contain("http_authorization"));

		// Clearing the renders that no page owns leaves the file.
		Assert.That(File.Exists(Absolute(library.LibraryIndexPath)), Is.True);
	}

	// Creates an empty website with the CMS database that its pages belong to.
	private async Task CreateRepository(LocalNotionMode mode = LocalNotionMode.Online) {
		// The database of the website comes first, as in a pull.
		var databaseId = Guid.NewGuid().ToString("D");
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_fixtureRoot, cmsDatabaseID: databaseId,
			pathProfile: new LocalNotionPathProfile { Mode = mode, BaseUrl = mode == LocalNotionMode.Online ? "https://example.test/" : "" }, logger: new NoOpLogger());
		_repository.Objects.Create(new Database { Id = databaseId, Title = [Text("CMS")], Description = [], Parent = new WorkspaceParent() });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = databaseId });
		_repository.Resources.Create(
			new LocalNotionDatabase { ID = databaseId, PrimaryDataSourceID = Guid.NewGuid().ToString(), Name = "cms", Title = "CMS", Keywords = [] }
		);
	}

	// Adds the library that most tests use: a page of its own, a topic of two pages whose sequence reverses their order, and a topic with a page and
	// a topic of its own. They come back as Intro, First, Second, Third and Fourth.
	private LocalNotionPage[] AddLibrary() => [
		AddPage(CMSPageType.Library, ["Docs"], "Intro"),
		AddPage(CMSPageType.Library, ["Docs", "Guide"], "First", sequence: 20),
		AddPage(CMSPageType.Library, ["Docs", "Guide"], "Second", sequence: 10, themes: ["text_justify"]),
		AddPage(CMSPageType.Library, ["Docs", "Reference"], "Third"),
		AddPage(CMSPageType.Library, ["Docs", "Reference", "API"], "Fourth")
	];

	// Adds a published row of the CMS database with one heading, as a pull adds it. The repository composes the website's pages from it.
	private LocalNotionPage AddPage(CMSPageType type, string[] categories, string title, int? sequence = null, string authentication = null, string[] themes = null) {
		// Store the row's Notion objects.
		var id = Guid.NewGuid().ToString("D");
		var heading = new HeadingOneBlock { Id = Guid.NewGuid().ToString("D"), Heading_1 = new() { RichText = [Text("Overview")] } };
		_repository.Objects.Create(new Page {
			Id = id,
			Parent = new PageParent { PageId = _repository.CMSDatabaseID },
			Properties = new Dictionary<string, PropertyValue> { ["Name"] = new TitlePropertyValue { Id = "title", Title = [Text(title)] } }
		});
		_repository.Objects.Create(heading);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = id, Children = [new NotionObjectGraph { ObjectID = heading.Id }] });

		// Add the row itself, which is what the repository reacts to.
		var page = new LocalNotionPage {
			ID = id,
			Name = "page-" + id,
			Title = title,
			ParentResourceID = _repository.CMSDatabaseID,
			Keywords = [title.ToLowerInvariant()],
			CreatedOn = new DateTime(2026, 1, 1),
			LastEditedOn = new DateTime(2026, 1, 2),
			Sequence = sequence,
			CMSProperties = new CMSProperties {
				PageType = type,
				Status = CMSPageStatus.Published,
				CustomSlug = string.Join("/", categories.Append(title).Select(LocalNotionHelper.SanitizeSlug)),
				Root = categories.First(),
				Category1 = categories.ElementAtOrDefault(1),
				Category2 = categories.ElementAtOrDefault(2),
				Authentication = authentication,
				Summary = "Summary of " + title,
				Themes = themes ?? [],
				Tags = []
			}
		};
		_repository.Resources.Create(page);
		return page;
	}

	// Adds a page inside another page, as a pull adds the native child page of a row. It takes its address and its publication from that page.
	private LocalNotionPage AddInsidePage(LocalNotionPage holder, string title) {
		// Store the page's Notion objects.
		var id = Guid.NewGuid().ToString("D");
		var heading = new HeadingOneBlock { Id = Guid.NewGuid().ToString("D"), Heading_1 = new() { RichText = [Text("Overview")] } };
		_repository.Objects.Create(new Page {
			Id = id,
			Parent = new PageParent { PageId = holder.ID },
			Properties = new Dictionary<string, PropertyValue> { ["title"] = new TitlePropertyValue { Id = "title", Title = [Text(title)] } }
		});
		_repository.Objects.Create(heading);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = id, Children = [new NotionObjectGraph { ObjectID = heading.Id }] });

		// Add the page itself with the properties that a pull derives from the page that holds it.
		var page = new LocalNotionPage {
			ID = id,
			Name = "page-" + id,
			Title = title,
			ParentResourceID = holder.ID,
			Keywords = [title.ToLowerInvariant()],
			CreatedOn = new DateTime(2026, 1, 1),
			LastEditedOn = new DateTime(2026, 1, 2),
			CMSProperties = new CMSProperties {
				PageType = CMSPageType.Page,
				Status = holder.CMSProperties.Status,
				CustomSlug = CMSHelper.CalculateNestedPageSlug(holder.CMSProperties.PageType, holder.CMSProperties.CustomSlug, title),
				Root = holder.CMSProperties.Root,
				Category1 = holder.CMSProperties.Category1,
				Category2 = holder.CMSProperties.Category2,
				Authentication = holder.CMSProperties.Authentication,
				Tags = holder.CMSProperties.Tags
			}
		};
		_repository.Resources.Create(page);
		return page;
	}

	// Makes a page show the pages inside it in the given order, as the blocks of a Notion page name its child pages from top to bottom.
	private void ShowInside(LocalNotionPage holder, params LocalNotionPage[] inside) {
		// The pages come after the blocks that the page already has.
		var graph = _repository.Graphs.Get(holder.ID);
		graph.Children = graph.Children.Concat(inside.Select(page => new NotionObjectGraph { ObjectID = page.ID })).ToArray();
		_repository.Graphs.Update(graph);
	}

	// Renders website pages as one batch, the way a pull and the render command do.
	private void Render(CMSItem[] items) {
		// The paths of all the pages are prepared before the first page is rendered.
		var manager = new RenderingManager(_repository);
		using (manager.BeginBatch()) {
			manager.PrepareRenderPaths([], cmsItems: items);
			foreach (var item in items)
				manager.RenderCMSItem(item);
		}
	}

	// A builder of the website's pages, with the cms folder of the repository as the folder that the pages are written to.
	private CmsRenderModelBuilder Builder() => new(_repository, Path.Combine(_fixtureRoot, "cms"));

	// The full path of a path that the repository gives from its own folder.
	private string Absolute(string path) => Path.GetFullPath(path, _fixtureRoot);

	// The parsed markup of a rendered file.
	private IHtmlDocument Parse(string renderPath) => new HtmlParser().ParseDocument(File.ReadAllText(Absolute(renderPath)));

	// The markup that the file of the Docs library hands to its pages.
	private IHtmlDocument Hierarchy() {
		// The file is a script that assigns the markup as one JSON string, which is read from behind the assignment.
		var script = File.ReadAllText(Absolute(_repository.GetCMSItem("docs").LibraryIndexPath));
		return new HtmlParser().ParseDocument(Newtonsoft.Json.JsonConvert.DeserializeObject<string>(
			script[script.IndexOf("] = ", StringComparison.Ordinal)..][4..].TrimEnd('\n', ';')));
	}

	// The frame that a library's theme draws around a page or a listing.
	private static Sphere10.Framework.Web.VisualRenderer.TemplateBlock Frame(DocumentBlock document)
		=> document.Children.OfType<Sphere10.Framework.Web.VisualRenderer.TemplateBlock>()
			.Single(template => template.Template is "library_article" or "library_listing");

	// The topics and pages that a document's own topic list names, in their order. A book is a page that holds pages.
	private static Sphere10.Framework.Web.VisualRenderer.TemplateBlock[] Navigation(DocumentBlock document)
		=> Templates(Frame(document).Slots["navigation"])
			.Where(template => template.Template is "library_topic" or "library_book" or "library_entry").ToArray();

	// The kind and the address of each place in a topic list, as in "entry docs/intro".
	private static string[] Places(Sphere10.Framework.Web.VisualRenderer.TemplateBlock[] navigation)
		=> navigation.Select(place => place.Template["library_".Length..] + " " + place.Tokens["slug"]).ToArray();

	// The body of the location that the hosting file declares for an address.
	private static string Location(string mappings, string address) {
		// A location runs from its opening line to the first closing brace that starts a line.
		var start = mappings.IndexOf("location = \"" + address + "\" {", StringComparison.Ordinal);
		Assert.That(start, Is.GreaterThanOrEqualTo(0), "No location for " + address);
		return mappings[start..mappings.IndexOf("\n}", start, StringComparison.Ordinal)];
	}

	// A plain run of rich text.
	private static RichTextText Text(string text) => new() { PlainText = text, Text = new Text { Content = text } };

	// Every template of a document, with the ones in its slots.
	private static IEnumerable<Sphere10.Framework.Web.VisualRenderer.TemplateBlock> Templates(VisualNode node) {
		// A template comes before the templates of its slots, and the children of a document or a group are searched after that.
		if (node is Sphere10.Framework.Web.VisualRenderer.TemplateBlock template) {
			yield return template;
			foreach (var nested in template.Slots.Values.SelectMany(Templates))
				yield return nested;
		}
		var children = node switch {
			DocumentBlock document => document.Children,
			GroupBlock group => group.Children,
			_ => Array.Empty<VisualNode>()
		};
		foreach (var nested in children.SelectMany(Templates))
			yield return nested;
	}
}
