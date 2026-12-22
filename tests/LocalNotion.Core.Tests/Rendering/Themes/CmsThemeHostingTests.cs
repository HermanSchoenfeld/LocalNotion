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
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using NUnit.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// Local Notion's own RenderMode is nearer than the renderer's, so the renderer's is named here.
using RenderMode = Sphere10.Framework.Web.VisualRenderer.RenderMode;

// Local Notion's Notion page is nearer than the renderer's, so the renderer's is named here.
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;

// The renderer's file block shares the name of the file system's class.
using File = System.IO.File;

/// <summary>Covers where the pages of the website themes load their theme files from, and that none depends on a CDN when a site hosts them itself.</summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CmsThemeHostingTests {

	private const string BaseUrl = "/render-assets";

	private const string StyleSheet = "resources/local-notion/css/ln.css";

	private const string CmsScript = "resources/js/cms_post.js";

	private static readonly string[] _remoteServices = [
		"https://www.bitchute.com/embed/",
		"https://rumble.com/embed/",
		"https://player.vimeo.com/video/",
		"https://www.youtube.com/embed/",
		"https://www.youtube.com/watch?v=",
		"https://vimeo.com/",
		"https://www.bitchute.com/video/",
		"https://www.google.com/search?"
	];

	// The copyright notice at the top of the stylesheets and scripts names the company and the license, not a theme file.
	private static readonly string[] _copyrightNotice = [
		"All rights reserved. (https://sphere10.com)",
		"LICENSE or visit https://opensource.org/license/mit."
	];

	private static readonly string[] _ownResources = [
		"/css/cms.css",
		"/js/cms_pre.js",
		"/js/cms_post.js",
		"/css/articles.css",
		"/js/articles.js"
	];

	private string _temporaryRoot;

	private ThemeCatalog _catalog;

	/// <summary>Gives each test an override directory of its own.</summary>
	[SetUp]
	public void SetUp() {
		// The directory is created by the tests that override a file.
		_temporaryRoot = Path.Combine(Path.GetTempPath(), "localnotion-theme-hosting-" + Guid.NewGuid().ToString("N"));
		_catalog = new ThemeCatalog(new ThemeOptions { ThemesDirectory = _temporaryRoot });
	}

	/// <summary>Removes the overrides of the test.</summary>
	[TearDown]
	public void TearDown() {
		// A test without overrides has nothing to remove.
		if (Directory.Exists(_temporaryRoot))
			Directory.Delete(_temporaryRoot, recursive: true);
	}

	/// <summary>Online site pages keep using the themes' CDN addresses unless the host asks for something else.</summary>
	[Test]
	public void OnlinePagesUseTheCdnByDefault() {
		// Neither the options nor the session name a hosting.
		var session = _catalog.CreateSession(["cms"], RenderEnvironment.Online, RenderMode.ReadOnly, BaseUrl);
		Assert.That(session.Tokens["theme://" + StyleSheet].ToString(), Does.StartWith("https://cdn.jsdelivr.net/"));
		Assert.That(session.Tokens["theme://" + CmsScript].ToString(), Does.StartWith("https://cdn.jsdelivr.net/"));
		Assert.That(session.Assets, Is.Empty);
	}

	/// <summary>Every theme file of a locally hosted site page comes from the asset base URL and is emitted with the page.</summary>
	[Test]
	public void LocallyHostedPageLoadsOnlyEmittedThemeFiles([Values("cms", "cms_articles", "cms_gallery", "cms_library")] string theme, [Values] RenderMode mode) {
		// Render an online page that hosts its own theme files.
		var result = Render(new VisualPage { Title = "Hosted", Themes = [theme] }, mode);
		var urls = ThemeUrls(result.Html);

		// Each address is one of the emitted files.
		var emitted = result.Assets.Select(asset => BaseUrl + "/" + asset.RelativePath).ToArray();
		Assert.That(urls, Is.Not.Empty);
		Assert.That(urls, Is.SubsetOf(emitted));
		Assert.That(result.Html, Does.Not.Contain("jsdelivr"));
	}

	/// <summary>A site page and a plain page load the default theme's files from one address, so a site stores them and a browser fetches them once.</summary>
	[Test]
	public void SitePagesShareTheBundleOfTheDefaultTheme() {
		// Three selections contain the default theme, and two of them the site frame.
		Write("custom/.config.json", """{"type":"html"}""");
		Write("custom/resources/custom.css", "body { color: rebeccapurple; }");
		var plain = Hosted("default");
		var cms = Hosted("cms");
		var decorated = Hosted("cms", "custom");

		// Their common files have common addresses.
		Assert.That(cms.Tokens["theme://" + StyleSheet], Is.EqualTo(plain.Tokens["theme://" + StyleSheet]));
		Assert.That(decorated.Tokens["theme://" + StyleSheet], Is.EqualTo(plain.Tokens["theme://" + StyleSheet]));
		Assert.That(decorated.Tokens["theme://" + CmsScript], Is.EqualTo(cms.Tokens["theme://" + CmsScript]));
		Assert.That(plain.Assets.Select(asset => asset.RelativePath), Is.SubsetOf(cms.Assets.Select(asset => asset.RelativePath)));
		Assert.That(Bundles(decorated), Has.Length.EqualTo(3));
	}

	/// <summary>An overridden default file moves only the bundle of the default theme, and the site frame's files keep their address.</summary>
	[Test]
	public void OverriddenDefaultFileLeavesTheSiteFrameBundleWhole() {
		// Compare the addresses before and after an override of the same length.
		var original = Hosted("cms");
		var contents = Content(original, StyleSheet);
		var replacement = new string(' ', contents.Length - 1) + "}";
		Write("default/" + StyleSheet, replacement);
		var changed = Hosted("cms");

		// The changed content is never served under the address of the earlier content.
		Assert.That(changed.Tokens["theme://" + StyleSheet], Is.Not.EqualTo(original.Tokens["theme://" + StyleSheet]));
		Assert.That(changed.Tokens["theme://" + CmsScript], Is.EqualTo(original.Tokens["theme://" + CmsScript]));
		Assert.That(Content(changed, StyleSheet), Is.EqualTo(replacement));
	}

	/// <summary>Offline site pages already load emitted files, so the hosting of online pages does not concern them.</summary>
	[Test]
	public void OfflinePagesAreIndependentOfTheHosting() {
		// Compare both hostings of one offline page.
		var first = _catalog.CreateSession(["cms"], RenderEnvironment.Offline, RenderMode.ReadOnly, BaseUrl, ThemeHosting.Cdn);
		var second = _catalog.CreateSession(["cms"], RenderEnvironment.Offline, RenderMode.ReadOnly, BaseUrl, ThemeHosting.Local);

		// Their bundle and addresses are the same.
		Assert.That(second.Tokens, Is.EqualTo(first.Tokens));
		Assert.That(second.Assets.Select(asset => asset.RelativePath), Is.EqualTo(first.Assets.Select(asset => asset.RelativePath)));
		Assert.That(Bundles(second), Has.Length.EqualTo(1));
	}

	/// <summary>What a website theme's stylesheet refers to is emitted beside it, in an offline bundle and in the bundle of its theme.</summary>
	[Test]
	public void StyleSheetsReferToEmittedFiles([Values("cms", "cms_articles", "cms_gallery", "cms_library")] string theme, [Values] RenderEnvironment environment) {
		// Collect the relative addresses of every stylesheet.
		var session = _catalog.CreateSession([theme], environment, RenderMode.ReadOnly, BaseUrl, ThemeHosting.Local);
		var emitted = session.Assets.Select(asset => asset.RelativePath).ToHashSet(StringComparer.Ordinal);
		var references = session.Assets
			.Where(asset => asset.RelativePath.EndsWith(".css", StringComparison.Ordinal))
			.SelectMany(asset => Regex.Matches(Encoding.UTF8.GetString(asset.Content.Span), """url\(\s*["']?([^"')]+)""")
				.Select(match => (asset.RelativePath, Url: match.Groups[1].Value))
			)
			.Where(reference => !reference.Url.StartsWith("data:", StringComparison.Ordinal) && !reference.Url.StartsWith('#'))
			.ToArray();

		// Resolve each against its stylesheet, as a browser does.
		foreach (var (styleSheet, url) in references) {
			var resolved = new Uri(new Uri("https://host.test/" + styleSheet), url);
			Assert.That(resolved.Host, Is.EqualTo("host.test"), $"{styleSheet} loads {url}");
			Assert.That(emitted, Does.Contain(resolved.AbsolutePath.TrimStart('/')), $"{styleSheet} loads {url}");
		}
		Assert.That(references, Is.Not.Empty, "The CMS stylesheet loads its preloader image.");
	}

	/// <summary>The website themes' templates and stylesheets address theme files through their theme, so a site can host them. Remote services stay remote.</summary>
	[Test]
	public void WebsiteThemesHoldNoAddressOfTheirFiles() {
		// Read the templates and includes, and the stylesheets and scripts written for them. Vendored files are not ours to change.
		var themes = new CMSThemeProvider(null);
		var files = themes.GetThemeNames().SelectMany(theme => themes.ReadTheme(theme).Select(file => (Name: theme + "/" + file.Key, Bytes: file.Value))).ToArray();
		var addresses = new List<string>();
		Assert.That(files.Select(file => file.Name), Does.Contain("cms/resources/css/cms.css"));
		foreach (var file in files.Where(file => IsOwnSource(file.Name))) {
			var text = _remoteServices.Concat(_copyrightNotice).Aggregate(Encoding.UTF8.GetString(file.Bytes), (value, service) => value.Replace(service, string.Empty));
			addresses.AddRange(Regex.Matches(text, """https?://(?!www\.w3\.org/)[^\s"'<>)]+""").Select(match => file.Name + ": " + match.Value));
		}
		Assert.That(addresses, Is.Empty);
	}

	/// <summary>The particles of a carousel and the icons of a store link load from where the site frame's other theme files load from.</summary>
	[TestCase("carousel_particles", "carousel_pre_end.inc", "resources/js/particles.min.js")]
	[TestCase("link_detect_appstores", "section_post.inc", "resources/img/windows.svg")]
	[TestCase("link_detect_appstores", "section_post.inc", "resources/img/google-play.svg")]
	public void DecorationOfTheSiteFrameLoadsItsFilesFromTheHostedThemes(string theme, string include, string resource) {
		// Expand the include the decoration contributes to its page.
		var local = Hosted("cms", theme);
		var cdn = _catalog.CreateSession(["cms", theme], RenderEnvironment.Online, RenderMode.ReadOnly, BaseUrl);
		Assert.That(local.Expand("{include://" + include + "}"), Does.Contain("\"" + local.Tokens["theme://" + resource] + "\""));
		Assert.That(local.Assets.Select(asset => BaseUrl + "/" + asset.RelativePath), Does.Contain(local.Tokens["theme://" + resource].ToString()));

		// The CDN page keeps loading it from the CDN.
		Assert.That(cdn.Expand("{include://" + include + "}"), Does.Match("\"https://cdn\\.jsdelivr\\.net/[^\"]+/" + Regex.Escape(resource) + "\""));
	}

	// Whether a theme file is a template, an include, or a stylesheet or script written for these themes.
	private static bool IsOwnSource(string name)
		=> name.EndsWith(".html", StringComparison.Ordinal) || name.EndsWith(".inc", StringComparison.Ordinal) ||
			_ownResources.Any(resource => name.EndsWith(resource, StringComparison.Ordinal));

	// The addresses of the stylesheets and scripts of a page.
	private static string[] ThemeUrls(string html)
		=> new HtmlParser().ParseDocument(html).QuerySelectorAll("script[src], link[rel=stylesheet][href]")
			.Select(element => element.GetAttribute("src") ?? element.GetAttribute("href"))
			.ToArray();

	// The distinct bundle folders of a session.
	private static string[] Bundles(ThemeSession session)
		=> session.Assets.Select(asset => string.Join('/', asset.RelativePath.Split('/').Take(2))).Distinct().ToArray();

	// The text of the emitted file that a page loads for a theme file.
	private static string Content(ThemeSession session, string path)
		=> Encoding.UTF8.GetString(session.Assets.Single(asset => BaseUrl + "/" + asset.RelativePath == session.Tokens["theme://" + path].ToString()).Content.Span);

	// A session of an online page that hosts its own theme files.
	private ThemeSession Hosted(params string[] themes)
		=> _catalog.CreateSession(themes, RenderEnvironment.Online, RenderMode.ReadOnly, BaseUrl, ThemeHosting.Local);

	// Renders an online page that hosts its own theme files.
	private HtmlRenderResult Render(VisualPage document, RenderMode mode = RenderMode.ReadOnly)
		=> new HtmlRenderer(_catalog).Render(
			document,
			new RenderOptions { Environment = RenderEnvironment.Online, Mode = mode, AssetBaseUrl = BaseUrl, ThemeHosting = ThemeHosting.Local }
		);

	// Writes an override.
	private void Write(string path, string contents) {
		// Override directories appear with their first file.
		var fullPath = Path.Combine(_temporaryRoot, path.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
		File.WriteAllText(fullPath, contents);
	}
}
