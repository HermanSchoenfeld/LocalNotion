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
using BookmarkBlock = Sphere10.Framework.Web.VisualRenderer.BookmarkBlock;
using CalloutBlock = Sphere10.Framework.Web.VisualRenderer.CalloutBlock;
using CodeBlock = Sphere10.Framework.Web.VisualRenderer.CodeBlock;
using ParagraphBlock = Sphere10.Framework.Web.VisualRenderer.ParagraphBlock;
using TabBlock = Sphere10.Framework.Web.VisualRenderer.TabBlock;

/// <summary>The renderer's blocks inside the site frame of the <c>cms</c> theme, which keeps what the renderer's own tests check of them.</summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class CmsBlockRenderingTests {

	private const string Caption = "Café “Locked Out” interview — 東京 & <friends>";

	/// <summary>A bookmark card in the site frame encodes its metadata and keeps the caption outside its link.</summary>
	[Test]
	public void CardEncodesMetadataAndKeepsCaptionOutsideTheLink() {
		// The card's text is the bookmark's, as text.
		var block = new BookmarkBlock {
			Url = "https://example.test/?q=a&b=c", Title = "<script>literal</script>", Description = "A & B",
			ImageUrl = "https://example.test/preview.webp", IconUrl = "https://example.test/icon.png",
			Caption = [new TextInline { Text = "Authored caption" }]
		};
		var document = new HtmlParser().ParseDocument(new HtmlRenderer().RenderSnippet(block, new RenderOptions { Themes = ["cms"] }).Html);
		Assert.That(document.QuerySelectorAll(".ln-bookmark-block > a"), Has.Length.EqualTo(1));
		Assert.That(document.QuerySelector(".ln-bookmark-title").TextContent, Is.EqualTo(block.Title));
		Assert.That(document.QuerySelector(".ln-bookmark-description").TextContent, Is.EqualTo(block.Description));
		Assert.That(document.QuerySelector(".ln-bookmark").GetAttribute("href"), Is.EqualTo(block.Url));
		Assert.That(document.QuerySelector(".ln-bookmark-image img").GetAttribute("src"), Is.EqualTo(block.ImageUrl));
		Assert.That(document.QuerySelector(".ln-bookmark-block > figcaption").TextContent, Is.EqualTo("Authored caption"));
		Assert.That(document.QuerySelectorAll(".ln-bookmark-block script"), Is.Empty);
	}

	/// <summary>The site frame inherits the code header, which a diagram does not show.</summary>
	[Test]
	public void CodeHeaderIsInheritedWithoutExposingMermaidSource() {
		// One code block and one diagram.
		var document = new DocumentBlock { Children = [
			new CodeBlock { Language = CodeLanguage.CSharp, Code = "Console.WriteLine(42);" },
			new CodeBlock { Language = CodeLanguage.Mermaid, Code = "flowchart LR\nA --> B" }
		] };
		var parsed = new HtmlParser().ParseDocument(new HtmlRenderer().Render(document, new RenderOptions { Themes = ["cms"] }).Html);
		Assert.That(parsed.QuerySelectorAll("[data-ln-code-copy]"), Has.Length.EqualTo(1));
		Assert.That(parsed.QuerySelector(".ln-mermaid [data-ln-code-copy], .ln-mermaid details"), Is.Null);
		Assert.That(parsed.QuerySelector(".ln-mermaid-code").HasAttribute("hidden"), Is.True);
	}

	/// <summary>A site page is a standards-mode document in every environment and mode.</summary>
	[Test]
	public void FullDocumentUsesStandardsMode([Values] RenderEnvironment environment, [Values] RenderMode mode) {
		// One document type, and the content inside the body.
		var document = new DocumentBlock { Title = "Standards document", Children = [new ParagraphBlock { Text = [new TextInline { Text = "Preserved content" }] }] };
		var result = new HtmlRenderer().Render(document, new RenderOptions { Themes = ["cms"], Environment = environment, Mode = mode });
		var parsed = new HtmlParser().ParseDocument(result.Html);
		Assert.That(result.Html.TrimStart('﻿'), Does.StartWith("<!DOCTYPE html>"));
		Assert.That(Regex.Matches(result.Html, "<!doctype", RegexOptions.IgnoreCase).Count, Is.EqualTo(1));
		Assert.That(parsed.Doctype?.Name, Is.EqualTo("html"));
		Assert.That(parsed.CompatMode, Is.EqualTo("CSS1Compat"));
		Assert.That(parsed.Body.TextContent, Does.Contain("Preserved content"));
	}

	/// <summary>A site page's header comment follows its document type and its footer comment ends it.</summary>
	[Test]
	public void HeaderFollowsTheDocumentTypeAndFooterEndsThePage([Values] RenderEnvironment environment, [Values] RenderMode mode) {
		// The comments stand outside the html element.
		var document = new DocumentBlock { Title = "Framed document", Children = [new ParagraphBlock { Text = [new TextInline { Text = "Framed content" }] }] };
		var result = new HtmlRenderer().Render(document, new RenderOptions {
			Themes = ["cms"], Environment = environment, Mode = mode, DocumentHeader = "<!-- Generated by Test 1.0 -->", DocumentFooter = "<!-- Source: page-1 -->"
		});
		var html = result.Html.TrimStart('﻿');
		var parsed = new HtmlParser().ParseDocument(result.Html);
		Assert.That(html, Does.Match(@"^<!DOCTYPE html>\r?\n<!-- Generated by Test 1\.0 -->\r?\n<html"));
		Assert.That(html, Does.Match(@"</html>\r?\n<!-- Source: page-1 -->\r?\n$"));
		Assert.That(parsed.CompatMode, Is.EqualTo("CSS1Compat"));
		Assert.That(parsed.Body.TextContent, Does.Contain("Framed content"));
	}

	/// <summary>A site page without a header or footer has no document comment.</summary>
	[Test]
	public void PageWithoutHeaderOrFooterHasNoDocumentComment([Values] RenderEnvironment environment, [Values] RenderMode mode) {
		// The page ends with its html element.
		var document = new DocumentBlock { Title = "Plain document", Metadata = new Metadata { SourceId = "page-1" } };
		var html = new HtmlRenderer().Render(document, new RenderOptions { Themes = ["cms"], Environment = environment, Mode = mode }).Html;
		Assert.That(html, Does.Not.Contain("Last Edited").And.Not.Contain("Document:"));
		Assert.That(html.TrimEnd(), Does.EndWith("</html>"));
	}

	/// <summary>A theme selected after the site frame that replaces the page frame keeps the frame's head slots and main content.</summary>
	[Test]
	public void SelectedFrameModifierPreservesInnerCmsComposition([Values] RenderEnvironment environment) {
		// The modifier wraps the frame's own page template.
		var directory = Path.Combine(Path.GetTempPath(), "localnotion-standards-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(directory, "standards", "readonly"));
		try {
			File.WriteAllText(Path.Combine(directory, "standards", ".config.json"), """{"type":"html"}""");
			var variant = environment == RenderEnvironment.Online ? "online" : "offline";
			File.WriteAllText(Path.Combine(directory, "standards", "readonly", "page." + variant + ".html"),
				"<!DOCTYPE html><html lang=\"en\" data-frame-owner=\"modifier\">{include://page." + variant + ".html}</html>");
			var document = new DocumentBlock {
				Title = "Selected Article",
				Tokens = new Dictionary<string, string> { ["html_head_start"] = "", ["google_tag"] = "", ["html_head_end"] = "<meta name=\"preserved-head-slot\" content=\"existing-composition\">" },
				Children = [new ParagraphBlock { Text = [new TextInline { Text = "Preserved Article body" }] }]
			};
			var result = new HtmlRenderer(new ThemeCatalog(new ThemeOptions { ThemesDirectory = directory })).Render(document,
				new RenderOptions { Themes = ["cms", "standards"], Environment = environment });
			var parsed = new HtmlParser().ParseDocument(result.Html);

			// One standards-mode document that holds the frame's head slot and content.
			Assert.That(parsed.CompatMode, Is.EqualTo("CSS1Compat"));
			Assert.That(parsed.DocumentElement.GetAttribute("data-frame-owner"), Is.EqualTo("modifier"));
			Assert.That(parsed.Head.QuerySelector("meta[name=preserved-head-slot]")?.GetAttribute("content"), Is.EqualTo("existing-composition"));
			Assert.That(parsed.QuerySelector("main")?.TextContent, Does.Contain("Preserved Article body"));
			Assert.That(Regex.Matches(result.Html, "<!doctype", RegexOptions.IgnoreCase).Count, Is.EqualTo(1));
		} finally {
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>Only an offline site page is marked offline on its body.</summary>
	[Test]
	public void OnlyAnOfflinePageIsMarkedOffline() {
		// Render the same page for both environments.
		var document = new DocumentBlock { Title = "Marked", RenderFrame = true, Children = [] };
		string Body(RenderEnvironment environment)
			=> new HtmlParser().ParseDocument(new HtmlRenderer().Render(document, new RenderOptions { Themes = ["cms"], Environment = environment }).Html).Body.ClassName;
		Assert.That(Body(RenderEnvironment.Offline).Split(' '), Does.Contain("ln-offline"));
		Assert.That(Body(RenderEnvironment.Online).Split(' '), Does.Not.Contain("ln-offline"));
	}

	/// <summary>An image caption in the site frame keeps its characters, and its markup characters stay encoded.</summary>
	[Test]
	public void CaptionsKeepTheirCharacters() {
		// Characters are written as themselves in UTF-8 pages: a numeric reference shows literally wherever text is encoded again.
		var result = new HtmlRenderer().RenderSnippet(Image(), new RenderOptions { Themes = ["cms"], Environment = RenderEnvironment.Online });
		var parsed = new HtmlParser().ParseDocument(result.Html);
		Assert.That(parsed.QuerySelector("#photo figcaption")?.TextContent ?? parsed.QuerySelector("#photo")?.TextContent, Does.Contain(Caption));
		Assert.That(result.Html, Does.Contain("Café").And.Not.Contain("&#233;"));
		Assert.That(result.Html, Does.Contain("&amp; &lt;friends&gt;"), "Markup characters are still encoded.");
	}

	/// <summary>A site image takes its plain alternative text, not the styled caption's markup.</summary>
	[Test]
	public void CmsImagesUseThePlainAltTextInTheirAltAttribute() {
		// The attribute holds text only.
		var result = new HtmlRenderer().RenderSnippet(Image(), new RenderOptions { Themes = ["cms"], Environment = RenderEnvironment.Online });
		var parsed = new HtmlParser().ParseDocument(result.Html);
		Assert.That(parsed.QuerySelector("#photo img")?.GetAttribute("alt"), Is.EqualTo(Caption), "The styled caption's markup stays out of the attribute.");
	}

	/// <summary>A diagram in the site frame keeps its source as text and loads its own runtime, which the page emits.</summary>
	[Test]
	public void MermaidRendersEncodedSourceWithItsOwnRuntime([Values] RenderEnvironment environment, [Values] RenderMode mode, [Values] bool snippet) {
		// The source holds markup and template braces.
		const string source = "flowchart LR\n    A[\"<script>alert('literal')</script> & {title}\"] --> B{Ready?}";
		var document = new DocumentBlock { Children = [new CodeBlock { Language = CodeLanguage.Mermaid, Code = source }] };
		var options = new RenderOptions { Themes = ["cms"], Environment = environment, Mode = mode, AssetBaseUrl = "/render-assets" };
		var renderer = new HtmlRenderer();
		var result = snippet ? renderer.RenderSnippet(document, options) : renderer.Render(document, options);
		var parsed = new HtmlParser().ParseDocument(result.Html);
		var figure = parsed.QuerySelector("figure[data-ln-mermaid]");
		Assert.That(figure, Is.Not.Null);
		Assert.That(figure.QuerySelector(".ln-mermaid-code code").TextContent, Is.EqualTo(source));
		Assert.That(figure.QuerySelectorAll("script, img"), Is.Empty, "Diagram source must remain text, never executable markup");
		Assert.That(figure.QuerySelector(".ln-mermaid-code").HasAttribute("hidden"), Is.True);
		Assert.That(parsed.QuerySelector("code.language-mermaid"), Is.Null, "Prism must not modify the Mermaid source");

		// The runtime's two scripts are deferred and emitted with the page.
		var runtimeScripts = parsed.QuerySelectorAll("script[src]").Where(element => element.GetAttribute("src").Contains("/resources/mermaid/", StringComparison.Ordinal)).ToArray();
		Assert.That(runtimeScripts, Has.Length.EqualTo(2));
		Assert.That(runtimeScripts.All(element => element.HasAttribute("defer")), Is.True);
		Assert.That(runtimeScripts[0].GetAttribute("src"), Does.EndWith("/mermaid-11.12.0.min.js"));
		Assert.That(runtimeScripts[1].GetAttribute("src"), Does.EndWith("/mermaid-init.js"));
		foreach (var url in runtimeScripts.Select(element => element.GetAttribute("src"))) {
			Assert.That(url, Does.StartWith("/render-assets/assets/"), "Runtime resources are exported in both online and offline mode");
			Assert.That(result.Assets.Any(asset => "/render-assets/" + asset.RelativePath == url), Is.True, url);
		}
	}

	/// <summary>A diagram on a plain page and one in a nested site part load the runtime once.</summary>
	[Test]
	public void MultipleAndNestedMermaidBlocksLoadTheRuntimeOnce() {
		// The nested part selects the site frame.
		var document = new DocumentBlock { Children = [
			new CodeBlock { Language = CodeLanguage.Mermaid, Code = "flowchart LR\nA --> B" },
			new DocumentBlock { RenderFrame = false, Themes = ["cms"], Children = [new CodeBlock { Language = CodeLanguage.Mermaid, Code = "sequenceDiagram\nAlice->>Bob: Hello" }] }
		] };
		var result = new HtmlRenderer().Render(document, new RenderOptions { Environment = RenderEnvironment.Online });
		var parsed = new HtmlParser().ParseDocument(result.Html);
		Assert.That(parsed.QuerySelectorAll("[data-ln-mermaid]"), Has.Length.EqualTo(2));
		Assert.That(parsed.QuerySelectorAll("script[src$='/mermaid-11.12.0.min.js']"), Has.Length.EqualTo(1));
		Assert.That(parsed.QuerySelectorAll("script[src$='/mermaid-init.js']"), Has.Length.EqualTo(1));
		Assert.That(result.Assets.Count(asset => asset.RelativePath.EndsWith("/mermaid-11.12.0.min.js", StringComparison.Ordinal)), Is.EqualTo(1));
	}

	/// <summary>An online site snippet reads the themes from the chain and writes no theme files.</summary>
	[Test]
	public void OnlineSnippetUsesEmbeddedThemesWithoutDeployingFiles() {
		// A themes folder that does not exist stays absent.
		var themesDirectory = Path.Combine(Path.GetTempPath(), "localnotion-snippet-" + Guid.NewGuid().ToString("N"));
		var renderer = new HtmlRenderer(new ThemeCatalog(new ThemeOptions { ThemesDirectory = themesDirectory }));
		var result = renderer.RenderSnippet(
			new CalloutBlock { Text = [new TextInline { Text = "No theme deployment needed" }] },
			new RenderOptions { Environment = RenderEnvironment.Online, Themes = ["cms"] }
		);
		Assert.That(result.Html, Does.Contain("No theme deployment needed").And.Not.Contain("render-assets").And.Not.Contain("theme://").And.Not.Contain("include://"));
		Assert.That(result.Assets, Is.Empty);
		Assert.That(Directory.Exists(themesDirectory), Is.False);
	}

	/// <summary>Tabs in the site frame use the page's own script and stylesheet, which the default theme supplies.</summary>
	[Test]
	public void TabsUseExistingPageResources([Values] RenderEnvironment environment) {
		// Two tab sets, one inside the other.
		var result = new HtmlRenderer().Render(new DocumentBlock { Children = [Tabs()] }, new RenderOptions { Themes = ["cms"], Environment = environment });
		var html = new HtmlParser().ParseDocument(result.Html);
		Assert.That(html.QuerySelectorAll("[data-ln-tabs]"), Has.Count.EqualTo(2));
		Assert.That(html.QuerySelectorAll("[data-ln-tab]"), Has.Count.EqualTo(4));
		Assert.That(html.QuerySelectorAll("[data-ln-tab][hidden]"), Is.Empty, "Every panel is readable without JavaScript.");
		Assert.That(html.QuerySelectorAll("script[src*='/tabs/'],link[href*='/tabs/']"), Is.Empty, "Tabs must not add separate CSS or JavaScript requests.");
		Assert.That(html.QuerySelectorAll("script[src$='/local-notion/js/ln.js']"), Has.Count.EqualTo(1));
		Assert.That(html.QuerySelectorAll("link[href$='/local-notion/css/ln.css']"), Has.Count.EqualTo(1));
		Assert.That(html.QuerySelector("[data-ln-tab-label]").TextContent, Does.Contain("<script>literal</script>"));

		// Offline pages carry the files, and online pages load them from the default theme on the CDN.
		foreach (var link in html.QuerySelectorAll("script[src$='/local-notion/js/ln.js'],link[href$='/local-notion/css/ln.css']")) {
			var url = link.GetAttribute("src") ?? link.GetAttribute("href");
			if (environment == RenderEnvironment.Offline)
				Assert.That(result.Assets.Any(asset => url.EndsWith(asset.RelativePath, StringComparison.Ordinal)), Is.True);
			else
				Assert.That(url, Does.StartWith("https://cdn.jsdelivr.net/gh/sphere10/cdn/local-notion/themes/default/resources/local-notion/"));
		}
		Assert.That(result.Assets.Any(asset => asset.RelativePath.Contains("/tabs/")), Is.False);
	}

	// An image whose caption is styled and whose alternative text is the same text.
	private static MediaBlock Image() => new() {
		Metadata = new Metadata { Anchor = "photo" },
		Type = MediaType.Image,
		Url = "https://example.test/photo.png",
		AltText = Caption,
		Caption = [new TextInline { Text = Caption, Style = new TextStyle { Bold = true } }]
	};

	// Two tabs, the second holding two tabs of its own.
	private static TabsBlock Tabs() => new() {
		Children = [
			new TabBlock { Text = [new TextInline { Text = "Overview <script>literal</script>" }], Icon = new Icon { Emoji = "📋" }, Children = [new ParagraphBlock { Text = [new TextInline { Text = "First body" }] }] },
			new TabBlock { Text = [new TextInline { Text = "Details" }], Children = [
				new ParagraphBlock { Text = [new TextInline { Text = "Second body" }] },
				new TabsBlock { Children = [
					new TabBlock { Text = [new TextInline { Text = "Nested one" }], Children = [new ParagraphBlock { Text = [new TextInline { Text = "Nested body" }] }] },
					new TabBlock { Text = [new TextInline { Text = "Nested two" }], Children = [new HeadingBlock { Metadata = new Metadata { Anchor = "deep-heading" }, Level = 2, Text = [new TextInline { Text = "Deep heading" }] }] }
				] }
			] }
		]
	};
}
