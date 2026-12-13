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
using System.Text;
using AngleSharp.Html.Parser;
using NUnit.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// Local Notion's own RenderMode is nearer than the renderer's, so the renderer's is named here.
using RenderMode = Sphere10.Framework.Web.VisualRenderer.RenderMode;

// Local Notion's Notion blocks of these names are nearer than the renderer's, so the renderer's are named here.
using ColumnBlock = Sphere10.Framework.Web.VisualRenderer.ColumnBlock;
using ColumnListBlock = Sphere10.Framework.Web.VisualRenderer.ColumnListBlock;
using ParagraphBlock = Sphere10.Framework.Web.VisualRenderer.ParagraphBlock;
using ToggleBlock = Sphere10.Framework.Web.VisualRenderer.ToggleBlock;

/// <summary>The website themes combined with the renderer's decorations, and the CDN addresses of their files when a site overrides them.</summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CmsThemeCascadeTests {

	private const string Cdn = "https://cdn.jsdelivr.net/gh/sphere10/cdn/local-notion/themes/";

	private string _temporaryRoot;

	private ThemeCatalog _catalog;

	/// <summary>Gives each test an override directory of its own.</summary>
	[SetUp]
	public void SetUp() {
		// The directory is created by the tests that override a file.
		_temporaryRoot = Path.Combine(Path.GetTempPath(), "localnotion-cms-cascade-" + Guid.NewGuid().ToString("N"));
		_catalog = new ThemeCatalog(new ThemeOptions { ThemesDirectory = _temporaryRoot });
	}

	/// <summary>Removes the overrides of the test.</summary>
	[TearDown]
	public void TearDown() {
		// A test without overrides has nothing to remove.
		if (Directory.Exists(_temporaryRoot))
			Directory.Delete(_temporaryRoot, recursive: true);
	}

	/// <summary>The decorations of the header keep its carousel slides, with the particles and the shape.</summary>
	[Test]
	public void DecorativeHeaderThemesPreserveCarouselSlides([Values] RenderEnvironment environment) {
		// A toggle is a slide of the header's carousel.
		var document = new DocumentBlock {
			RenderFrame = false,
			Themes = ["cms_header", "carousel_particles", "color_text_white", "shape_curve_down", "carousel_fade"],
			Children = [new ToggleBlock { Text = [new TextInline { Text = "Slide title" }], Children = [new ParagraphBlock { Text = [new TextInline { Text = "Slide body" }] }] }]
		};
		var parsed = new HtmlParser().ParseDocument(new HtmlRenderer().Render(document, new RenderOptions { Environment = environment }).Html);
		Assert.That(parsed.QuerySelector(".carousel.carousel-fade"), Is.Not.Null);
		Assert.That(parsed.QuerySelector(".carousel-inner > .carousel-item.text-white .carousel-caption").TextContent, Does.Contain("Slide body"));
		Assert.That(parsed.QuerySelector(".accordion"), Is.Null);
		Assert.That(parsed.QuerySelector(".carousel #particles-js"), Is.Not.Null);
		Assert.That(parsed.QuerySelector(".carousel .shape-bottom svg"), Is.Not.Null);
	}

	/// <summary>A typed heading of the site frame takes its shadow from the heading shadow decoration only.</summary>
	[TestCase(false)]
	[TestCase(true)]
	public void TypedHeadingTakesItsShadowFromTheHeadingShadowInclude(bool shadow) {
		// The typed decoration replaces the heading's text with its typed span.
		var document = new DocumentBlock {
			RenderFrame = false,
			Themes = shadow ? ["cms", "h1_typed", "h1_shadow"] : ["cms", "h1_typed"],
			Children = [new HeadingBlock { Level = 1, Text = [new TextInline { Text = "First|Second" }] }]
		};
		var html = new HtmlRenderer().Render(document, new RenderOptions { Environment = RenderEnvironment.Offline }).Html;
		var typed = new HtmlParser().ParseDocument(html).QuerySelector("span[data-typed]");
		Assert.That(typed, Is.Not.Null, "The typed theme replaces the heading text with its typed span");
		Assert.That(typed.ParentElement.LocalName, Is.EqualTo("h1"));
		Assert.That(typed.ParentElement.ClassList.Contains("text-shadow"), Is.EqualTo(shadow), "Only a selected heading shadow theme adds the shadow class");
	}

	/// <summary>The decorations of the footer keep its columns, typography and spacing.</summary>
	[Test]
	public void DecorativeFooterThemesPreserveColumnTypographyAndSpacing([Values] RenderEnvironment environment) {
		// Two columns of a heading and a link.
		var document = new DocumentBlock {
			RenderFrame = false,
			Themes = ["cms_footer", "columns_md", "h3_as_h6", "link_muted", "image_maxwidth_sm", "text_small", "text_muted", "color_text_dark",
				"color_bg_body_secondary", "section_padding_bottom_none", "section_padding_top_xxs"],
			Children = [
				new ColumnListBlock {
					Columns = [
						new ColumnBlock { Children = [new HeadingBlock { Level = 3, Text = [new TextInline { Text = "Footer heading" }] }] },
						new ColumnBlock { Children = [new ParagraphBlock { Text = [new TextInline { Text = "Footer link", Url = "https://example.test/footer" }] }] }
					]
				}
			]
		};
		var parsed = new HtmlParser().ParseDocument(new HtmlRenderer().Render(document, new RenderOptions { Environment = environment }).Html);
		Assert.That(parsed.QuerySelectorAll(".ln-page-content .row > .col-md").Length, Is.EqualTo(2));
		Assert.That(parsed.QuerySelector("h3.fs-6").TextContent, Is.EqualTo("Footer heading"));
		Assert.That(parsed.QuerySelector("p.small.text-dark a.text-muted").GetAttribute("href"), Is.EqualTo("https://example.test/footer"));
		Assert.That(parsed.QuerySelector(".ln-page-content.bg-body-secondary.pt-xxs.pb-0"), Is.Not.Null);
	}

	/// <summary>A site that overrides a file of the site frame or of the default theme still loads it from its owning theme's CDN folder online.</summary>
	[TestCase("default", "resources/local-notion/css/ln.css", false)]
	[TestCase("default", "resources/local-notion/css/ln.css", true)]
	[TestCase("cms", "resources/js/feather.min.js", false)]
	[TestCase("cms", "resources/js/feather.min.js", true)]
	public void OnlineAssetOverridesPreserveOwningThemeCdn(string theme, string assetPath, bool changeContents) {
		// The override holds the same or changed bytes.
		var original = _catalog.CreateSession(["cms"], RenderEnvironment.Offline, RenderMode.ReadOnly);
		var asset = original.Assets.Single(item => item.RelativePath.EndsWith("/" + assetPath, StringComparison.Ordinal));
		var contents = changeContents ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(asset.Content.Span) + "\n/* changed override */") : asset.Content.ToArray();
		Write(theme + "/" + assetPath, contents);

		// Online, every file keeps its owning theme's CDN address and nothing is emitted.
		var session = _catalog.CreateSession(["cms"], RenderEnvironment.Online, RenderMode.ReadOnly, "/.localnotion/render-assets");
		Assert.That(session.Tokens["theme://" + assetPath], Is.EqualTo(Cdn + theme + "/" + assetPath));
		Assert.That(session.Tokens["theme://resources/local-notion/js/ln.js"], Is.EqualTo(Cdn + "default/resources/local-notion/js/ln.js"));
		Assert.That(session.Tokens["theme://resources/js/cms_post.js"], Is.EqualTo(Cdn + "cms/resources/js/cms_post.js"));
		Assert.That(session.Assets, Is.Empty, "Disk overrides do not replace an explicitly configured online asset location");
	}

	/// <summary>An online site page whose site overrides files of both themes loads them from the CDN.</summary>
	[Test]
	public void OnlineCmsHtmlUsesOwningThemeCdnWithDiskOverrides() {
		// One file of each theme is overridden.
		Write("default/resources/local-notion/js/ln.js", Encoding.UTF8.GetBytes("/* default override */"));
		Write("cms/resources/js/feather.min.js", Encoding.UTF8.GetBytes("/* cms override */"));
		var document = new DocumentBlock { Title = "CMS CDN regression", Themes = ["cms"] };
		var result = new HtmlRenderer(_catalog).Render(document, new RenderOptions { Environment = RenderEnvironment.Online, AssetBaseUrl = "/.localnotion/render-assets" });
		var scripts = new HtmlParser().ParseDocument(result.Html).QuerySelectorAll("script[src]").Select(script => script.GetAttribute("src")).ToArray();
		Assert.That(scripts, Does.Contain(Cdn + "default/resources/local-notion/js/ln.js"));
		Assert.That(scripts, Does.Contain(Cdn + "cms/resources/js/feather.min.js"));
		Assert.That(scripts, Does.Contain(Cdn + "cms/resources/js/cms_post.js"));
		Assert.That(result.Html, Does.Not.Contain("/.localnotion/render-assets/").And.Not.Contain("{theme://"));
		Assert.That(result.Assets, Is.Empty);
	}

	// Writes an override.
	private void Write(string path, byte[] contents) {
		// Override directories appear with their first file.
		var fullPath = Path.Combine(_temporaryRoot, path.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
		File.WriteAllBytes(fullPath, contents);
	}
}
