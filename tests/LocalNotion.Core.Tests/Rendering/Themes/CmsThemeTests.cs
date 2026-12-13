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
using AngleSharp.Html.Parser;
using NUnit.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// Local Notion's own RenderMode is nearer than the renderer's, so the renderer's is named here.
using RenderMode = Sphere10.Framework.Web.VisualRenderer.RenderMode;

// Local Notion's Notion blocks of these names are nearer than the renderer's, so the renderer's are named here.
using CodeBlock = Sphere10.Framework.Web.VisualRenderer.CodeBlock;
using EquationBlock = Sphere10.Framework.Web.VisualRenderer.EquationBlock;
using ParagraphBlock = Sphere10.Framework.Web.VisualRenderer.ParagraphBlock;

/// <summary>The website themes that Local Notion puts in front of the renderer's built-in themes, as the started Framework reads them.</summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class CmsThemeTests {

	/// <summary>The site frame combines with every theme of the chain, and every template's asset reference resolves in the combination.</summary>
	[TestCaseSource(nameof(ChainThemes))]
	public void EveryThemeCombinesWithTheSiteFrameAndResolvesItsAssetTokens(string theme) {
		// The site frame alone brings far more than forty files.
		var session = new ThemeCatalog().CreateSession(["cms", theme], RenderEnvironment.Offline, RenderMode.ReadOnly);
		Assert.That(session.Assets.Count, Is.GreaterThan(40), "Bundle exists for theme " + theme);
		foreach (var (template, token) in AssetReferences(session))
			Assert.That(session.Tokens.ContainsKey(token), Is.True, theme + " template " + template + " references " + token);
	}

	/// <summary>Every file that a website theme's templates refer to offline is part of the bundle.</summary>
	[TestCase("cms")]
	[TestCase("cms_gallery")]
	[TestCase("cms_articles")]
	[TestCase("cms_library")]
	public void OfflineTemplateAssetsAreIncludedInOutputBundle(string theme) {
		// Each reference names a token, and the token's path is one of the bundle's.
		var session = new ThemeCatalog().CreateSession([theme], RenderEnvironment.Offline, RenderMode.ReadOnly);
		var assetPaths = session.Assets.Select(asset => asset.RelativePath).ToArray();
		foreach (var (template, token) in AssetReferences(session)) {
			Assert.That(session.Tokens.ContainsKey(token), Is.True, theme + " template " + template + " references " + token);
			Assert.That(assetPaths, Does.Contain(session.Tokens[token].ToString()), "Referenced offline asset is included in the bundle");
		}
	}

	/// <summary>An article widget links to the address it is given, without making it absolute.</summary>
	[Test]
	public void ArticleWidgetsPreserveFinalUrl(
		[Values("articles_summary", "articles_summary_alt", "articles_category", "articles_category_active")] string widget,
		[Values("../cms/article.html", "https://example.test/articles/a")] string url
	) {
		// The widget's link is the address as given.
		var session = new ThemeCatalog().CreateSession(["cms_articles"], RenderEnvironment.Offline, RenderMode.ReadOnly);
		var html = session.Expand(session.GetTemplate(widget), new Dictionary<string, object> { ["slug"] = "articles/a", ["url"] = url });
		Assert.That(html, Does.Contain("href=\"" + url + "\""));
		Assert.That(html, Does.Not.Contain("href=\"/" + url + "\""));
	}

	/// <summary>The site frames of the website themes hold the rendered document offline.</summary>
	[TestCase("cms")]
	[TestCase("cms_gallery")]
	[TestCase("cms_articles")]
	[TestCase("cms_library")]
	public void OfflineCmsFramesContainRenderedDocument(string theme) {
		// The document stands in the frame's main element, with no slot left behind.
		var result = new HtmlRenderer().Render(CreateDemo() with { Themes = [theme] }, new RenderOptions { Environment = RenderEnvironment.Offline });
		var main = new HtmlParser().ParseDocument(result.Html).QuerySelector("main");
		Assert.That(main, Is.Not.Null);
		Assert.That(main.TextContent, Does.Contain("A page served entirely from memory."));
		Assert.That(main.TextContent, Does.Not.Contain("{content}"));
	}

	/// <summary>An online site page loads every file from the CDN of the theme that owns it, the built-in default theme's included, and writes no files.</summary>
	[Test]
	public void OnlineRenderingUsesOwningThemeCdnWithoutThemeFiles([Values] bool specifyMissingThemesDirectory) {
		// A themes folder that does not exist stays absent.
		var missingDirectory = Path.Combine(Path.GetTempPath(), "localnotion-online-theme-tests-" + Guid.NewGuid().ToString("N"));
		var catalog = specifyMissingThemesDirectory ? new ThemeCatalog(new ThemeOptions { ThemesDirectory = missingDirectory }) : new ThemeCatalog();
		var result = new HtmlRenderer(catalog).Render(
			CreateDemo() with { Themes = ["cms"] },
			new RenderOptions { Environment = RenderEnvironment.Online, AssetBaseUrl = "/.localnotion/render-assets" }
		);
		var parsed = new HtmlParser().ParseDocument(result.Html);
		var assetUrls = parsed.QuerySelectorAll("script[src], link[rel=stylesheet][href]")
			.Select(element => element.GetAttribute("src") ?? element.GetAttribute("href"))
			.ToArray();

		// The default theme's files and the site frame's own come from their themes' folders on the CDN.
		string[] defaultAssets = [
			"resources/bootstrap/bootstrap.min.css",
			"resources/datatables/datatables.min.css",
			"resources/prism/prism.css",
			"resources/local-notion/css/ln.css",
			"resources/local-notion/css/readonly.css",
			"resources/jquery/jquery-3.7.1.min.js",
			"resources/bootstrap/bootstrap.bundle.min.js",
			"resources/local-notion/js/ln.js",
			"resources/datatables/datatables.min.js",
			"resources/mathjax/es5/tex-mml-chtml.js",
			"resources/prism/prism.js",
			"resources/x/widgets.js"
		];
		string[] cmsAssets = [
			"resources/css/aos.css",
			"resources/css/cms.css",
			"resources/js/cms_pre.js",
			"resources/js/feather.min.js",
			"resources/js/aos.min.js",
			"resources/js/typed.umd.js",
			"resources/js/imagesloaded.pkgd.min.js",
			"resources/js/isotope.pkgd.min.js",
			"resources/js/BigPicture.min.js",
			"resources/js/cms_post.js",
			"resources/swup/swup-4.10.0.bundle.min.js",
			"resources/js/cms_navigation.js"
		];
		const string cdnBaseUrl = "https://cdn.jsdelivr.net/gh/sphere10/cdn/local-notion/themes/";
		var expectedUrls = defaultAssets.Select(path => cdnBaseUrl + "default/" + path).Concat(cmsAssets.Select(path => cdnBaseUrl + "cms/" + path));
		Assert.That(assetUrls, Is.EquivalentTo(expectedUrls), "Every stylesheet and script must use its owning theme's CDN, including inherited default assets");
		Assert.That(parsed.GetElementById("ln-navigation-config")?.TextContent, Is.Empty, "Online CMS pages navigate with the default site navigation settings");
		Assert.That(parsed.QuerySelector("main").TextContent, Does.Contain("A page served entirely from memory."));
		Assert.That(result.Assets, Is.Empty, "Standalone online rendering requires no exported local assets");
		Assert.That(result.Html, Does.Not.Contain("render-assets").And.Not.Contain("file://").And.Not.Contain("{theme://"));
		Assert.That(Directory.Exists(missingDirectory), Is.False, "Rendering must not deploy the themes to disk");
	}

	/// <summary>The names of the themes of the chain that have a configuration. Tests are named before the Framework starts, so the chain is built here.</summary>
	public static IEnumerable<string> ChainThemes() {
		var themes = new CMSThemeProvider(new BuiltInThemeProvider());
		return themes.GetThemeNames().Where(theme => themes.ReadTheme(theme).ContainsKey(".config.json")).ToArray();
	}

	// The theme tokens that a session's templates and includes refer to.
	private static IEnumerable<(string Template, string Token)> AssetReferences(ThemeSession session) {
		foreach (var (key, value) in session.Tokens.Where(item => item.Key.StartsWith("include://") && (item.Key.EndsWith(".html") || item.Key.EndsWith(".inc")))) {
			var text = value.ToString().Replace("{render_mode}", "readonly");
			foreach (Match reference in Regex.Matches(text, @"\{theme://([^{}]+)\}"))
				yield return (key, "theme://" + reference.Groups[1].Value);
		}
	}

	// A small document of text, code, an equation and a numbered list.
	private static DocumentBlock CreateDemo() => new() {
		Title = "Standalone embedded renderer",
		Children = [
			new ParagraphBlock { Text = [new TextInline { Text = "A page served entirely from memory." }] },
			new CodeBlock { Language = CodeLanguage.CSharp, Code = "Console.WriteLine(42);" },
			new EquationBlock { Expression = "x^2 + y^2 = z^2" },
			new ListBlock { Type = ListType.Numbered, Start = 7, Items = [new ListItemBlock { Text = [new TextInline { Text = "Seventh item" }] }] }
		]
	};
}
