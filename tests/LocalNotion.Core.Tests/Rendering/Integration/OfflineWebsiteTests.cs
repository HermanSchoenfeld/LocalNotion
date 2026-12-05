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
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using LocalNotion.CLI;
using LocalNotion.Core;
using Newtonsoft.Json;
using Notion.Client;
using NUnit.Framework;
using Sphere10.Framework;
using Sphere10.Framework.Application;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Covers a website that is rendered for viewing from disk. A page opened from a folder cannot use an address that begins with a slash, so every such
/// address that names a page of the website, a downloaded file or a file of an installed theme must come out as a path that exists.
/// </summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class OfflineWebsiteTests {

	private string _root;

	private CMSLocalNotionRepository _repository;

	private string _databaseID;

	/// <summary>Gives each test a folder of its own.</summary>
	[SetUp]
	public void SetUp() {
		// The repository is created by the test, in the mode it needs.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-offline-website-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
	}

	/// <summary>Removes the repository.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		_repository?.Dispose();
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-offline-website-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>An address of the site leads to the file of the page that the website publishes there, and keeps its query and fragment.</summary>
	[TestCase("/", "index.html")]
	[TestCase("/products/tool", "products_tool.html")]
	[TestCase("/products/tool/", "products_tool.html")]
	[TestCase("/products/tool#download", "products_tool.html#download")]
	[TestCase("/products/tool?tab=2&amp;view=all#download", "products_tool.html?tab=2&amp;view=all#download")]
	public async Task ASiteAddressLeadsToTheWebsitePage(string address, string expected) {
		// The website has a home page and a product page.
		await CreateWebsite(LocalNotionMode.Offline);
		_repository.AddOrUpdateCMSItem(new CMSItem { ItemType = CMSItemType.Page, Slug = "", Title = "Home", RenderPath = "cms/index.html" });
		_repository.AddOrUpdateCMSItem(new CMSItem { ItemType = CMSItemType.Page, Slug = "products/tool", Title = "Tool", RenderPath = "cms/products_tool.html" });

		// A page in the same folder links the file by its name.
		Assert.That(new OfflineAddressResolver(_repository).TryResolve(address, Path.Combine(_root, "cms"), out var resolved), Is.True);
		Assert.That(resolved, Is.EqualTo(expected));
	}

	/// <summary>A downloaded file is found by the address of its render, and a file of an installed theme in the repository's folder.</summary>
	[Test]
	public async Task AFileAddressLeadsToTheFile() {
		// One downloaded file whose name would end a path, and one theme file.
		await CreateWebsite(LocalNotionMode.Offline);
		var file = Import("C# 100% diagram.png");
		var sheet = Path.Combine(_root, "themes", "site", "resources", "css", "site.css");
		Directory.CreateDirectory(Path.GetDirectoryName(sheet));
		File.WriteAllText(sheet, "body { }");
		var resolver = new OfflineAddressResolver(_repository);
		var page = Path.Combine(_root, "cms");

		// The download is addressed with its hash and percent escaped, as its address on the site is, and the theme file keeps its version query.
		Assert.That(resolver.TryResolve("/" + OfflineAddressResolver.EscapePath(file.Renders[RenderType.File].Slug), page, out var download), Is.True);
		Assert.That(download, Is.EqualTo("../files/" + file.ID + "/C%23 100%25 diagram.png"));
		Assert.That(Exists(page, download), Is.True);
		Assert.That(resolver.TryResolve("/themes/site/resources/css/site.css?v=02a3c60234fc9fd3", page, out var theme), Is.True);
		Assert.That(theme, Is.EqualTo("../themes/site/resources/css/site.css?v=02a3c60234fc9fd3"));

		// From a deeper folder the path climbs further.
		Assert.That(resolver.TryResolve("/themes/site/resources/css/site.css", Path.Combine(_root, "pages", "one"), out var deeper), Is.True);
		Assert.That(deeper, Is.EqualTo("../../themes/site/resources/css/site.css"));
	}

	/// <summary>An address that names nothing in the repository stays as it is, and so does one that leaves the repository's folder.</summary>
	[TestCase("/nowhere/else")]
	[TestCase("/themes/missing.css")]
	[TestCase("//cdn.example.invalid/library.js")]
	[TestCase("/../outside.txt")]
	[TestCase("relative/page.html")]
	[TestCase("https://example.invalid/")]
	[TestCase("")]
	public async Task AnAddressThatNamesNothingStays(string address) {
		// A file beside the repository must not be reachable.
		await CreateWebsite(LocalNotionMode.Offline);
		File.WriteAllText(Path.Combine(Path.GetDirectoryName(_root), Path.GetFileName(_root) + "-outside.txt"), "outside");
		try {
			Assert.That(new OfflineAddressResolver(_repository).TryResolve(address, Path.Combine(_root, "cms"), out var resolved), Is.False);
			Assert.That(resolved, Is.Null);
		} finally {
			File.Delete(Path.Combine(Path.GetDirectoryName(_root), Path.GetFileName(_root) + "-outside.txt"));
		}
	}

	/// <summary>In a page, the addresses of attributes and style values are resolved, and everything else is left byte for byte.</summary>
	[Test]
	public async Task APageKeepsEverythingButItsSiteAddresses() {
		// A page that names the home page and a theme file in every form, beside addresses that must stay.
		await CreateWebsite(LocalNotionMode.Offline);
		_repository.AddOrUpdateCMSItem(new CMSItem { ItemType = CMSItemType.Page, Slug = "", Title = "Home", RenderPath = "cms/index.html" });
		var sheet = Path.Combine(_root, "themes", "site", "banner.webp");
		Directory.CreateDirectory(Path.GetDirectoryName(sheet));
		File.WriteAllText(sheet, "image");
		const string Page = """
			<link rel="stylesheet" href="/themes/site/banner.webp?v=1">
			<a class="brand" href="/">Home</a> <a href='/'>Home</a> <a href="/nowhere">Nowhere</a> <a href="//example.invalid/">Web</a>
			<img SRC = "/themes/site/banner.webp" alt="/themes/site/banner.webp">
			<div data-feature-url="/themes/site/banner.webp" title="/themes/site/banner.webp" style="background-image: url(/themes/site/banner.webp)"></div>
			<div style="background-image: url(&quot;/themes/site/banner.webp&quot;)"></div>
			<style>.cover { background: url('/themes/site/banner.webp') no-repeat; }</style>
			<p>The address /themes/site/banner.webp in text, and &lt;a href=&quot;/&quot;&gt; in a sample.</p>
			""";
		const string Expected = """
			<link rel="stylesheet" href="../themes/site/banner.webp?v=1">
			<a class="brand" href="index.html">Home</a> <a href='index.html'>Home</a> <a href="/nowhere">Nowhere</a> <a href="//example.invalid/">Web</a>
			<img SRC = "../themes/site/banner.webp" alt="/themes/site/banner.webp">
			<div data-feature-url="../themes/site/banner.webp" title="/themes/site/banner.webp" style="background-image: url(../themes/site/banner.webp)"></div>
			<div style="background-image: url(&quot;../themes/site/banner.webp&quot;)"></div>
			<style>.cover { background: url('../themes/site/banner.webp') no-repeat; }</style>
			<p>The address /themes/site/banner.webp in text, and &lt;a href=&quot;/&quot;&gt; in a sample.</p>
			""";
		var resolver = new OfflineAddressResolver(_repository);

		// Only the addresses change, and a page without any is returned as the same text.
		Assert.That(resolver.Resolve(Page, Path.Combine(_root, "cms")), Is.EqualTo(Expected));
		const string Plain = "<p>Nothing to resolve here.</p>";
		Assert.That(resolver.Resolve(Plain, Path.Combine(_root, "cms")), Is.SameAs(Plain));
	}

	/// <summary>
	/// A website rendered for viewing from disk links its own pages and loads its own files by paths that exist: links that an author typed as site
	/// addresses, links to a page, a cover that a pull recorded with a site address, and a file whose name holds a hash.
	/// </summary>
	[Test]
	public async Task AnOfflineWebsiteLinksAndLoadsWhatIsInItsFolder() {
		// Two articles under a listing, and a home page. The first article names the second in three ways and shows a file.
		await CreateWebsite(LocalNotionMode.Offline);
		var second = AddArticle("Second", "articles/topic/second", Paragraph(("Second body", null)));
		var first = AddArticle("First", "articles/topic/first");
		var file = Import("C# diagram.png", first.ID);
		first.Cover = "/" + OfflineAddressResolver.EscapePath(file.Renders[RenderType.File].Slug);
		SetContent(first,
			Paragraph(("By site address", "/articles/topic/second"), ("Home", "/"), ("By page", "/p/" + second.ID.Replace("-", "")), ("Nowhere", "/nowhere/else"),
				("Web", "https://example.invalid/page")),
			new ImageBlock { Id = NewID(), Image = new ExternalFile { External = new() { Url = LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File) } } },
			new BookmarkBlock { Id = NewID(), Bookmark = new() { Url = "https://example.invalid/reference" } });
		var preview = Import("preview.png", first.ID);
		first.Bookmarks = [
			new LocalNotionBookmark {
				Url = "https://example.invalid/reference",
				Title = "Reference",
				ImageUrl = LocalNotionRenderLink.GenerateUrl(preview.ID, RenderType.File),
				IconUrl = "https://example.invalid/favicon.ico"
			}
		];
		foreach (var (slug, title) in new[] { ("", "Home"), ("articles", "Articles"), ("articles/topic", "Topic") })
			_repository.AddOrUpdateCMSItem(new CMSItem { ItemType = CMSItemType.CategoryPage, Slug = slug, Title = title, Parts = [first.ID, second.ID], Dirty = true });

		// Render the whole website.
		var manager = new RenderingManager(_repository);
		using (manager.BeginBatch()) {
			manager.PrepareRenderPaths([], cmsItems: _repository.CMSItems);
			foreach (var item in _repository.CMSItems.ToArray())
				manager.RenderCMSItem(item);
		}
		string FileOf(string slug) => Path.GetFileName(_repository.CMSItems.Single(item => item.Slug == slug).RenderPath);
		var firstPath = Path.GetFullPath(_repository.CMSItems.Single(item => item.Slug == "articles/topic/first").RenderPath, _root);
		var page = new HtmlParser().ParseDocument(File.ReadAllText(firstPath));
		string Link(string text) => page.QuerySelectorAll("a").Single(link => link.TextContent.Trim() == text).GetAttribute("href");

		// The three links to the second article and the one to the home page are files beside the page.
		Assert.That(Link("By site address"), Is.EqualTo(FileOf("articles/topic/second")));
		Assert.That(Link("By page"), Is.EqualTo(FileOf("articles/topic/second")));
		Assert.That(Link("Home"), Is.EqualTo(FileOf("")));
		Assert.That(Link("Nowhere"), Is.EqualTo("/nowhere/else"));
		Assert.That(Link("Web"), Is.EqualTo("https://example.invalid/page"));

		// The preview of the bookmark is the file a pull stored, and an icon that was not stored keeps its address on the web.
		var source = File.ReadAllText(firstPath);
		Assert.That(source, Does.Contain("../files/" + preview.ID + "/preview.png"));
		Assert.That(source, Does.Contain("https://example.invalid/favicon.ico"));

		// The trail of the page leads to the listing pages of its categories, as on the web.
		var trail = page.QuerySelectorAll(".breadcrumb a").Select(link => link.GetAttribute("href")).ToArray();
		Assert.That(trail, Does.Contain(FileOf("articles")).And.Contain(FileOf("articles/topic")));
		Assert.That(trail, Has.None.Contains("databases"));

		// The image is the downloaded file, addressed with its hash escaped.
		var image = page.QuerySelectorAll("img").Select(element => element.GetAttribute("src")).Single(address => address.Contains("diagram"));
		Assert.That(image, Is.EqualTo("../files/" + file.ID + "/C%23 diagram.png"));

		// Every page of the website loads and links only what exists, apart from the two addresses that lead away on purpose.
		var pages = _repository.CMSItems.SelectMany(item => item.OutputPaths).Where(path => path.EndsWith(".html")).Select(path => Path.GetFullPath(path, _root));
		foreach (var path in pages) {
			var html = File.ReadAllText(path);
			var left = html.IndexOf("/files/", StringComparison.Ordinal) is var at and >= 0 && html[at - 1] is '"' or '(' or ';' ? html.Substring(at - 1, 90) : null;
			Assert.That(left, Is.Null, Path.GetFileName(path));
			var addresses = Addresses(new HtmlParser().ParseDocument(html))
				.Where(address => !address.StartsWith("https://example.invalid/") && address != "/nowhere/else");
			foreach (var address in addresses)
				Assert.That(Exists(Path.GetDirectoryName(path), address), Is.True, $"'{address}' in {Path.GetFileName(path)}");
		}
	}

	/// <summary>An online website keeps the addresses of its site, since its web server answers them.</summary>
	[Test]
	public async Task AnOnlineWebsiteKeepsItsSiteAddresses() {
		// The same authored link, rendered for the web.
		await CreateWebsite(LocalNotionMode.Online);
		AddArticle("Second", "articles/topic/second", Paragraph(("Second body", null)));
		var first = AddArticle("First", "articles/topic/first", Paragraph(("By site address", "/articles/topic/second")));
		var manager = new RenderingManager(_repository);
		using (manager.BeginBatch()) {
			manager.PrepareRenderPaths([], cmsItems: _repository.CMSItems);
			foreach (var item in _repository.CMSItems.ToArray())
				manager.RenderCMSItem(item);
		}

		// The address is as the author typed it.
		var path = Path.GetFullPath(_repository.CMSItems.Single(item => item.Slug == first.CMSProperties.CustomSlug).RenderPath, _root);
		var link = new HtmlParser().ParseDocument(File.ReadAllText(path)).QuerySelectorAll("a").Single(element => element.TextContent.Trim() == "By site address");
		Assert.That(link.GetAttribute("href"), Is.EqualTo("/articles/topic/second"));
	}

	/// <summary>The offline link to a page whose file name holds a hash is escaped, so the browser does not read the rest as a fragment.</summary>
	[Test]
	public async Task ALinkToAPageWithAHashInItsNameIsEscaped() {
		// A repository without a website, where pages link each other's own files.
		_repository = null;
		var profile = new LocalNotionPathProfile { Mode = LocalNotionMode.Offline };
		using var repository = await LocalNotionRepository.CreateNew(_root, pathProfile: profile, logger: new NoOpLogger());
		var from = new LocalNotionPage { ID = NewID(), Name = "from", Title = "From", Keywords = [] };
		var to = new LocalNotionPage { ID = NewID(), Name = "to", Title = "Persist Settings in C#", Keywords = [] };
		repository.Resources.Create(from);
		repository.Resources.Create(to);

		// The hash of the title is part of the path.
		Assert.That(new OfflineLinkGenerator(repository).TryGenerate(from, to.ID, RenderType.HTML, out var address, out _), Is.True);
		Assert.That(address, Does.EndWith("/Persist Settings in C%23.html").And.Not.Contain("#"));
	}

	/// <summary>A page begins with a comment that names the program and version that wrote it, and ends with one that identifies its Notion page.</summary>
	[Test]
	[NonParallelizable]
	public async Task APageNamesWhatWroteItAndItsDocument() {
		// The page is rendered by the started program, as the command line renders it.
		await CreateWebsite(LocalNotionMode.Offline);
		var page = AddArticle("Commented", "articles/topic/commented", Paragraph(("Commented body", null)));
		string html, version;
		using (StartLocalNotion()) {
			version = Tools.Text.FormatEx("{ProductLongVersion}");
			var manager = new RenderingManager(_repository);
			using (manager.BeginBatch()) {
				manager.PrepareRenderPaths([], cmsItems: _repository.CMSItems);
				foreach (var item in _repository.CMSItems.ToArray())
					manager.RenderCMSItem(item);
			}
			html = File.ReadAllText(Path.GetFullPath(_repository.CMSItems.Single(item => item.Slug == "articles/topic/commented").RenderPath, _root));
		}

		// The product's own name, version and address, then the page's document and times.
		Assert.That(version, Does.Match(@"^\d+\.\d+\.\d+\.\d+$"));
		Assert.That(html, Does.Match(@"^\uFEFF?<!DOCTYPE html>\r?\n<!-- Generated by Local Notion " + Regex.Escape(version) + @" \(www\.sphere10\.com/products/localnotion\) -->\r?\n<html"));
		Assert.That(html, Does.Match(@"</html>\r?\n<!--\r?\nDocument:\r?\n    ID: " + Regex.Escape(page.ID) + @"\r?\n    Created: 2026-01-01 00:00\r?\n    Last Edited: 2026-01-02 00:00\r?\n-->\r?\n$"));
		Assert.That(Regex.Matches(html, "Document:").Count, Is.EqualTo(1));
	}

	/// <summary>Creates a repository that publishes a website, in the given mode.</summary>
	private async Task CreateWebsite(LocalNotionMode mode) {
		// The database of the website comes first, as in a pull.
		_databaseID = NewID();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID,
			pathProfile: new LocalNotionPathProfile { Mode = mode, BaseUrl = mode == LocalNotionMode.Online ? "https://example.test/" : "" }, logger: new NoOpLogger());
		_repository.Objects.Create(new Database { Id = _databaseID });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = _databaseID });
		_repository.Resources.Create(new LocalNotionDatabase {
			ID = _databaseID,
			Name = "cms",
			Title = "CMS",
			PrimaryDataSourceID = Guid.NewGuid().ToString("N"),
			Properties = JsonConvert.DeserializeObject<Dictionary<string, DataSourcePropertyConfig>>(
				JsonConvert.SerializeObject(new CMSDatabaseTemplate().CreateProperties()))
		});
	}

	/// <summary>Adds an article that the website publishes at a slug.</summary>
	private LocalNotionPage AddArticle(string title, string slug, params IBlock[] blocks) {
		// The page, its content and its page on the website.
		var page = new LocalNotionPage {
			ID = NewID(), Name = title, Title = title, ParentResourceID = _databaseID, Keywords = [],
			CreatedOn = new DateTime(2026, 1, 1), LastEditedOn = new DateTime(2026, 1, 2)
		};
		_repository.Resources.Create(page);
		page.CMSProperties = new CMSProperties {
			PageType = CMSPageType.Page, CustomSlug = slug, Root = "Articles", Category1 = "Topic", Status = CMSPageStatus.Published,
			Themes = [], Tags = [], Summary = title
		};
		SetContent(page, blocks);
		_repository.AddOrUpdateCMSItem(new CMSItem { ItemType = CMSItemType.Page, Slug = slug, Title = title, Parts = [page.ID], Dirty = true });
		return page;
	}

	/// <summary>Gives a page its Notion object and blocks.</summary>
	private void SetContent(LocalNotionPage page, params IBlock[] blocks) {
		// The graph tells which blocks the page has.
		if (!_repository.Objects.Contains(page.ID))
			_repository.Objects.Create(new Page { Id = page.ID });
		foreach (var block in blocks)
			_repository.Objects.Create(block);
		var graph = new NotionObjectGraph { ObjectID = page.ID, Children = blocks.Select(block => new NotionObjectGraph { ObjectID = block.Id }).ToArray() };
		if (_repository.Graphs.Contains(page.ID))
			_repository.Graphs.Update(graph);
		else
			_repository.Graphs.Create(graph);
	}

	/// <summary>Stores a downloaded file the way a pull does.</summary>
	private LocalNotionFile Import(string filename, string page = null) {
		// The repository copies the downloaded file.
		var downloaded = Path.GetTempFileName();
		File.WriteAllText(downloaded, filename);
		try {
			return _repository.Resources.ImportFile(NewID(), filename, "image/png", downloaded, page);
		} finally {
			File.Delete(downloaded);
		}
	}

	/// <summary>A paragraph of runs, each plain or linked to an address.</summary>
	private static global::Notion.Client.ParagraphBlock Paragraph(params (string Text, string Address)[] runs)
		=> new() {
			Id = NewID(),
			Paragraph = new() {
				RichText = runs
					.Select(run => (RichTextBase)new RichTextText {
						Text = new Text { Content = run.Text, Link = run.Address == null ? null : new Link { Url = run.Address } },
						PlainText = run.Text,
						Href = run.Address
					})
					.ToArray()
			}
		};

	/// <summary>What a page loads and links: its anchors, images, stylesheets and scripts.</summary>
	private static IEnumerable<string> Addresses(IHtmlDocument page)
		=> page.QuerySelectorAll("a[href]").Select(element => element.GetAttribute("href"))
			.Concat(page.QuerySelectorAll("img[src], script[src]").Select(element => element.GetAttribute("src")))
			.Concat(page.QuerySelectorAll("link[rel=stylesheet][href]").Select(element => element.GetAttribute("href")))
			.Where(address => !string.IsNullOrWhiteSpace(address) && !address.StartsWith('#') && !address.StartsWith("data:", StringComparison.Ordinal));

	/// <summary>Whether a relative address, read as a browser reads it, leads to a file.</summary>
	private static bool Exists(string directory, string address) {
		// The query and fragment are not part of the file's path, and the path is escaped.
		var end = address.IndexOfAny(['?', '#']);
		var path = Uri.UnescapeDataString(end < 0 ? address : address[..end]);
		return !Uri.TryCreate(address, UriKind.Absolute, out _) && !address.StartsWith('/') && File.Exists(Path.GetFullPath(path, directory));
	}

	/// <summary>An identifier as Notion gives a page, a block or an upload.</summary>
	/// <summary>Starts the Framework as the program starts it, so that the product's tokens name Local Notion. Leaving the scope ends it.</summary>
	private static IDisposable StartLocalNotion()
		=> Sphere10Framework.Instance
			.Build()
			.WithOptions(Sphere10FrameworkOptions.Default)
			.UseAssemblyInfo(typeof(Program).Assembly)
			.AddModule<CLI.ModuleConfiguration>()
			.Start();

	private static string NewID() => Guid.NewGuid().ToString("D");
}
