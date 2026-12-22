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
using System.Net;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NUnit.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// Local Notion's own RenderMode is nearer than the renderer's, so the renderer's is named here.
using RenderMode = Sphere10.Framework.Web.VisualRenderer.RenderMode;

// Local Notion's Notion page and node are nearer than the renderer's, so the renderer's are named here, and its raw HTML block is named apart
// from the HTML namespaces.
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;
using VisualNode = Sphere10.Framework.Web.VisualRenderer.Node;
using RawHtml = Sphere10.Framework.Web.VisualRenderer.Html;

/// <summary>The stock <c>cms_library</c> theme, which frames a page or a listing with the hierarchy of its library.</summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class LibraryRenderingTests {

	private const string Library = "/fixed/manual";

	/// <summary>The library theme leaves the page frame of its consumer as it is.</summary>
	[TestCase(RenderEnvironment.Online)]
	[TestCase(RenderEnvironment.Offline)]
	public void LibraryThemeKeepsTheSiteFrame(RenderEnvironment environment) {
		var catalogue = new ThemeCatalog();
		var baseline = catalogue.CreateSession(["cms"], environment, RenderMode.ReadOnly);
		var library = catalogue.CreateSession(["cms_library"], environment, RenderMode.ReadOnly);

		// The frame, the page's own layout and its way are the consumer's.
		foreach (var template in new[] { "page", "page_content", "page_title", "breadcrumb" })
			Assert.That(library.GetTemplate(template), Is.EqualTo(baseline.GetTemplate(template)), "The library layout must not replace " + template + ".");
	}

	/// <summary>The article theme's summaries stand inside a listing of the library as a component that brings its own stylesheet.</summary>
	[Test]
	public void ArticleSummariesStandInsideAListingWithTheirOwnStylesheet() {
		// The host themes the component with the article theme inside a frame of the library theme.
		var summaries = Widget("articles_summaries", new Dictionary<string, string> { ["total_count"] = "1" }, new Dictionary<string, Block> {
			["summaries"] = new RawHtml { Markup = "<article data-fixture-summary></article>" },
			["pagination"] = new RawHtml { Markup = "<nav data-fixture-pages></nav>" }
		}) with { Themes = ["cms_articles"] };
		var frame = Widget("library_listing", FrameTokens(Library), new Dictionary<string, Block> {
			["navigation"] = Navigation(), ["header"] = new Group(), ["summaries"] = summaries, ["index"] = new Group()
		});
		var result = new HtmlRenderer().RenderSnippet(frame, new RenderOptions { Themes = ["cms_library"], Environment = RenderEnvironment.Offline });
		var page = new HtmlParser().ParseDocument(result.Html).QuerySelector(".ln-library-page");

		// The wrapper is the one that the article stylesheet styles, and both stylesheets are emitted.
		Assert.That(page.QuerySelectorAll(".ln-articles-portal > .ln-articles-content > .ln-articles-summaries > [data-fixture-summary]"), Has.Length.EqualTo(1));
		Assert.That(page.QuerySelectorAll(".ln-articles-portal > .ln-articles-content > [data-fixture-pages]"), Has.Length.EqualTo(1));
		var styleSheets = new HtmlParser().ParseDocument(result.Html).QuerySelectorAll("link[rel='stylesheet']").Select(link => link.GetAttribute("href")).ToArray();
		Assert.That(styleSheets, Has.Exactly(1).EndsWith("resources/css/library.css").And.Exactly(1).EndsWith("resources/css/articles.css"));
		Assert.That(result.Assets.Select(asset => asset.RelativePath), Is.SupersetOf(styleSheets));
	}

	/// <summary>A page stands in the middle of the frame, between the topic list and an empty "On this page" that the script fills.</summary>
	[Test]
	public void ArticleFrameHoldsThePageBetweenTheTopicListAndTheRail() {
		// Render a page of the topic Setup with the way to it. A page is not a block, so its slot holds a place that the renderer fills with it.
		var article = new Group();
		var frame = Widget("library_article", FrameTokens(Library + "/setup/install"), new Dictionary<string, Block> {
			["navigation"] = Navigation(Topic("Setup", Library + "/setup", "", " ln-library-open ln-library-on-path",
				Entry("Install", Library + "/setup/install", current: true))),
			["article"] = article,
			["index"] = Widget("library_index", new Dictionary<string, string> { ["url"] = "/cms/manual_library.js" })
		});
		var page = new VisualPage {
			Title = "Install", Frame = false, Themes = ["cms"],
			Children = [new Heading { Level = 1, Content = ["Before you start"] }]
		};
		var result = new ArticleFrameRenderer(article, page).RenderSnippet(frame, new RenderOptions { Themes = ["cms_library"] });
		var library = new HtmlParser().ParseDocument(result.Html).QuerySelector("section.ln-library.ln-library-article");

		// The frame names its library and the place it shows, for the script.
		Assert.That(library, Is.Not.Null);
		Assert.That(library.GetAttribute("data-ln-library"), Is.EqualTo("fixed/manual"));
		Assert.That(library.GetAttribute("data-ln-library-current"), Is.EqualTo("fixed/manual/setup/install"));
		Assert.That(library.GetAttribute("data-ln-library-url"), Is.EqualTo(Library));

		// The three columns are the topic list, the page and the rail, in that order.
		Assert.That(library.QuerySelectorAll(".ln-library-layout > *").Select(column => column.ClassName),
			Is.EqualTo(new[] { "ln-library-sidebar", "ln-library-main", "ln-library-rail" }));
		Assert.That(library.QuerySelector(".ln-library-main > section.ln-page-content .ln-page-children h1[id]").TextContent.Trim(), Is.EqualTo("Before you start"));
		Assert.That(library.QuerySelector(".ln-library-main main"), Is.Null, "The page lives inside the main element of the consumer's frame.");
		Assert.That(library.QuerySelectorAll(".ln-library-toc"), Has.Length.EqualTo(2), "The rail and the phone's panel list the same headings.");
		Assert.That(library.QuerySelectorAll(".ln-library-toc > *"), Is.Empty);
		Assert.That(library.QuerySelector(".ln-library-pager").HasAttribute("hidden"), Is.True, "Previous and next show once the script has found the neighbours.");

		// The topic list carries what the document supplied, marked as the document marked it.
		var tree = library.QuerySelector(".ln-library-sidebar nav.ln-library-tree");
		Assert.That(tree.QuerySelector("a.ln-library-root").GetAttribute("href"), Is.EqualTo(Library));
		Assert.That(tree.QuerySelector("li.ln-library-topic").ClassList, Is.EquivalentTo(new[] { "ln-library-topic", "ln-library-open", "ln-library-on-path" }));
		Assert.That(tree.QuerySelector(".ln-library-toggle").GetAttribute("aria-expanded"), Is.EqualTo("false"));
		Assert.That(tree.QuerySelectorAll("[aria-current='page']").Select(link => link.TextContent), Is.EqualTo(new[] { "Install" }));
		Assert.That(tree.QuerySelectorAll("[data-ln-library-slug]").Select(place => place.GetAttribute("data-ln-library-slug")),
			Is.EqualTo(new[] { "fixed/manual", "fixed/manual/setup", "fixed/manual/setup/install" }));

		// The frame names the index file for the theme's script, which is the only script and waits for the document.
		Assert.That(library.QuerySelectorAll("[data-ln-library-index]").Select(index => index.GetAttribute("data-ln-library-index")),
			Is.EqualTo(new[] { "/cms/manual_library.js" }));
		Assert.That(library.QuerySelector("[data-ln-library-index]").HasAttribute("hidden"), Is.True);
		var script = library.QuerySelectorAll("script").Single();
		Assert.That(script.HasAttribute("defer"), Is.True);
		Assert.That(script.GetAttribute("src"), Does.EndWith("resources/js/library.js"));
	}

	/// <summary>A listing shows its header and summaries beside the topic list, without a rail and without the index when none is given.</summary>
	[Test]
	public void ListingFrameShowsTheHeaderAndSummariesWithoutARail() {
		// Render the listing of a topic that names its own topics with their counts.
		var frame = Widget("library_listing", FrameTokens(Library + "/setup"), new Dictionary<string, Block> {
			["navigation"] = Navigation(Topic("Setup", Library + "/setup", "2", " ln-library-open ln-library-on-path ln-library-current",
				Topic("Windows & Linux", Library + "/setup/windows-linux", "1", "", new Group()))),
			["header"] = Widget("library_header", new Dictionary<string, string> { ["library_heading"] = "Setup", ["library_lead"] = "2 articles in 1 topic" },
				new Dictionary<string, Block> { ["breadcrumb"] = new RawHtml { Markup = "<nav data-fixture-way></nav>" } }),
			["summaries"] = new RawHtml { Markup = "<div data-fixture-summaries></div>" },
			["index"] = new Group()
		});
		var result = new HtmlRenderer().RenderSnippet(frame, new RenderOptions { Themes = ["cms_library"] });
		var library = new HtmlParser().ParseDocument(result.Html).QuerySelector("section.ln-library.ln-library-listing");

		// Two columns, with the summaries under the header.
		Assert.That(library, Is.Not.Null);
		Assert.That(library.QuerySelector(".ln-library-layout").ClassList, Does.Contain("ln-library-no-rail"));
		Assert.That(library.QuerySelector(".ln-library-rail"), Is.Null);
		Assert.That(library.QuerySelector(".ln-library-bar-contents"), Is.Null, "A listing has no headings to jump to.");
		Assert.That(library.QuerySelectorAll(".ln-library-page > .ln-library-header > [data-fixture-way]"), Has.Length.EqualTo(1));
		Assert.That(library.QuerySelector("h1.ln-library-heading").TextContent, Is.EqualTo("Setup"));
		Assert.That(library.QuerySelector(".ln-library-lead").TextContent, Is.EqualTo("2 articles in 1 topic"));
		Assert.That(library.QuerySelectorAll(".ln-library-page > .ln-library-header + [data-fixture-summaries]"), Has.Length.EqualTo(1));

		// The current topic is marked, and a topic inside it is closed with its count and its encoded name.
		var topics = library.QuerySelectorAll("li.ln-library-topic").ToArray();
		Assert.That(topics.First().ClassList, Does.Contain("ln-library-current"));
		Assert.That(topics.First().QuerySelector(":scope > .ln-library-row > .ln-library-count").TextContent, Is.EqualTo("2"));
		Assert.That(topics.Last().ClassList, Is.EquivalentTo(new[] { "ln-library-topic" }));
		Assert.That(topics.Last().QuerySelector(".ln-library-topic-link").TextContent, Is.EqualTo("Windows & Linux"));
		Assert.That(topics.Last().QuerySelector(".ln-library-toggle").GetAttribute("aria-label"), Is.EqualTo("Show or hide Windows & Linux"));

		// A document that names no index file leaves the script nothing to ask for.
		Assert.That(library.QuerySelectorAll("[data-ln-library-index]"), Is.Empty);
		Assert.That(library.QuerySelectorAll("script").Select(script => script.GetAttribute("src")), Has.Exactly(1).EndsWith("resources/js/library.js"));
		Assert.That(result.Html, Does.Not.Contain("{"), "Every token of the frame has a value.");
	}

	/// <summary>A page that holds pages opens like a topic, and it is a page in the order that the script walks for previous and next.</summary>
	[Test]
	public void APageThatHoldsPagesOpensLikeATopicAndStaysAPage() {
		// Render the way to a page inside the page Install of the topic Setup.
		var book = Widget("library_book", new Dictionary<string, string> {
			["slug"] = (Library + "/setup/install").TrimStart('/'), ["url"] = Library + "/setup/install", ["title"] = "Install & Update",
			["state"] = " ln-library-open ln-library-on-path", ["expanded"] = "true", ["current"] = "false"
		}, new Dictionary<string, Block> { ["children"] = Entry("On Windows", Library + "/setup/install/on-windows", current: true) });
		var result = new HtmlRenderer().RenderSnippet(Navigation(Topic("Setup", Library + "/setup", "", " ln-library-open ln-library-on-path", book)),
			new RenderOptions { Themes = ["cms_library"] });
		var tree = new HtmlParser().ParseDocument(result.Html);

		// The page is a topic for opening and for the way to the place, and an entry for previous and next.
		var page = tree.QuerySelector("li.ln-library-book");
		Assert.That(page.ClassList, Is.EquivalentTo(new[] { "ln-library-topic", "ln-library-entry", "ln-library-book", "ln-library-open", "ln-library-on-path" }));
		Assert.That(tree.QuerySelectorAll(".ln-library-entry").Select(place => place.GetAttribute("data-ln-library-slug")),
			Is.EqualTo(new[] { "fixed/manual/setup/install", "fixed/manual/setup/install/on-windows" }));

		// Its row has the arrow and its own link, which is the first link that the script finds in it, and no count.
		Assert.That(page.QuerySelector(":scope > .ln-library-row > .ln-library-toggle").GetAttribute("aria-expanded"), Is.EqualTo("true"));
		Assert.That(page.QuerySelector(".ln-library-toggle").GetAttribute("aria-label"), Is.EqualTo("Show or hide the pages of Install & Update"));
		Assert.That(page.QuerySelector("a").GetAttribute("href"), Is.EqualTo(Library + "/setup/install"));
		Assert.That(page.QuerySelector("a").ClassName, Is.EqualTo("ln-library-topic-link"));
		Assert.That(page.QuerySelector(".ln-library-count"), Is.Null);

		// The pages inside it are entries of its own list.
		Assert.That(page.QuerySelectorAll(":scope > ul.ln-library-entries > li.ln-library-entry > a[aria-current='page']").Select(link => link.TextContent),
			Is.EqualTo(new[] { "On Windows" }));
		Assert.That(result.Html, Does.Not.Contain("{"), "Every token of the page has a value.");
	}

	/// <summary>A cover keeps the height that it has on an ordinary page, where a height in percent is a share of the window.</summary>
	[Test]
	public void ACoverInTheFrameIsAShareOfTheWindow() {
		// The website's pages have no document type, so a browser takes a height in percent from the nearest box of a known height. Inside the
		// frame that box is the middle column, which is as long as the article.
		var session = new ThemeCatalog().CreateSession(["cms_library"], RenderEnvironment.Offline, RenderMode.ReadOnly);
		var styleSheet = session.Assets.ToDictionary(asset => asset.RelativePath, asset => Encoding.UTF8.GetString(asset.Content.Span))
			[session.Tokens["theme://resources/css/library.css"].ToString()].ReplaceLineEndings("\n");

		// Every height that a header theme gives a cover has its share of the window.
		foreach (var share in new[] { 25, 50, 75, 100 })
			Assert.That(styleSheet, Does.Contain($".ln-library-main > .ln-page-content > .ln-cover.h-{share} {{\n    height: {share}vh !important;\n}}"));
	}

	/// <summary>The stylesheet and the script of the theme are its own files, online from its own directory and offline in the bundle.</summary>
	[Test]
	public void LibraryResourcesBelongToTheLibraryTheme([Values] RenderEnvironment environment) {
		var session = new ThemeCatalog().CreateSession(["cms_library"], environment, RenderMode.ReadOnly);
		var styleSheet = session.Tokens["theme://resources/css/library.css"].ToString();
		var script = session.Tokens["theme://resources/js/library.js"].ToString();

		// A hosted page loads them from the theme's own directory, and an offline page from its bundle.
		if (environment == RenderEnvironment.Online) {
			Assert.That(styleSheet, Is.EqualTo("https://cdn.jsdelivr.net/gh/sphere10/cdn/local-notion/themes/cms_library/resources/css/library.css"));
			Assert.That(script, Is.EqualTo("https://cdn.jsdelivr.net/gh/sphere10/cdn/local-notion/themes/cms_library/resources/js/library.js"));
		} else {
			var assets = session.Assets.ToDictionary(asset => asset.RelativePath, asset => Encoding.UTF8.GetString(asset.Content.Span));
			Assert.That(assets[styleSheet], Does.Contain(".ln-library-layout"));
			Assert.That(assets[script], Does.Contain("localNotionLibraries").And.Contain("cache: 'no-cache'"), "The script asks for a fresh index file itself.");
		}
	}

	// The tokens that a frame takes about its library and the place it shows.
	private static Dictionary<string, string> FrameTokens(string current) => new() {
		["library_key"] = Library.TrimStart('/'),
		["library_current"] = current.TrimStart('/'),
		["library_url"] = Library,
		["library_title"] = "Manual"
	};

	private static Template Navigation(params Block[] entries) => Widget("library_navigation", new Dictionary<string, string> {
		["slug"] = Library.TrimStart('/'), ["url"] = Library, ["title"] = "Manual", ["current"] = "false"
	}, new Dictionary<string, Block> { ["entries"] = new Group { Children = entries } });

	private static Template Topic(string title, string url, string count, string state, Block children)
		=> Widget("library_topic", new Dictionary<string, string> {
		["slug"] = url.TrimStart('/'), ["url"] = url, ["title"] = title, ["count"] = count, ["state"] = state, ["expanded"] = "false",
		["current"] = state.Contains("ln-library-current", StringComparison.Ordinal) ? "page" : "false"
	}, new Dictionary<string, Block> { ["children"] = children });

	private static Template Entry(string title, string url, bool current = false) => Widget("library_entry", new Dictionary<string, string> {
		["slug"] = url.TrimStart('/'), ["url"] = url, ["title"] = title, ["current"] = current ? "page" : "false"
	});

	// A template with encoded scalar values, as a host supplies them.
	private static Template Widget(string template, Dictionary<string, string> tokens = null, Dictionary<string, Block> slots = null) => new() {
		Name = template,
		Tokens = (tokens ?? new()).Select(token => new Token { Name = token.Key, Value = WebUtility.HtmlEncode(token.Value) }).ToArray(),
		Slots = (slots ?? new()).Select(slot => new Slot { Name = slot.Key, Children = [slot.Value] }).ToArray()
	};

	// A renderer that draws a page where a frame holds its place, as the renderer draws the page of a library inside the library's frame.
	private sealed class ArticleFrameRenderer(Group place, VisualPage article) : HtmlRenderer {
		protected override string Render(Group group) => ReferenceEquals(group, place) ? Render((VisualNode)article) : base.Render(group);
	}
}
