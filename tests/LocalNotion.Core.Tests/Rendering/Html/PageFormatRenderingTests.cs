// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Linq;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using NUnit.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// Local Notion's Page is nearer than the renderer's, so the renderer's is named here.
using Page = Sphere10.Framework.Web.VisualRenderer.Page;

/// <summary>
/// How the width that a page has in Notion is drawn. A backup, which renders with the default theme, shows a full-width page as wide as
/// the window and a page of normal width as the narrow column of a document, as Notion does, and keeps the width of its theme for a page
/// that was pulled without the private API. A website keeps one width for every page, because its CMS theme switches this off, so a page
/// looks the same whether or not its author made it full width. The text size and the font of a page are shown by both.
/// </summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.Children)]
public class PageFormatRenderingTests {
	private static readonly string[] FormatClasses = ["ln-page-full-width", "ln-page-normal-width", "ln-page-small-text", "ln-page-font-serif", "ln-page-font-mono"];

	/// <summary>A backup shows a full-width page as wide as the window, a page of normal width as a document, and any other as it always was.</summary>
	[Test]
	public void ABackupShowsTheWidthAPageHasInNotion() {
		var wide = Content(new Page { Title = "Wide", Width = PageWidth.Full, Themes = ["default"] });
		var normal = Content(new Page { Title = "Normal", Width = PageWidth.Normal, Themes = ["default"] });
		var unknown = Content(new Page { Title = "Pulled without the private API", Themes = ["default"] });
		Assert.That(wide.ClassList.Intersect(FormatClasses), Is.EqualTo(new[] { "ln-page-full-width" }));
		Assert.That(normal.ClassList.Intersect(FormatClasses), Is.EqualTo(new[] { "ln-page-normal-width" }));
		Assert.That(unknown.ClassList.Intersect(FormatClasses), Is.Empty);

		// Apart from the class, the three are drawn by the same markup.
		Assert.That(wide.GetAttribute("class").Replace(" ln-page-full-width", string.Empty), Is.EqualTo(unknown.GetAttribute("class")));
		Assert.That(normal.GetAttribute("class").Replace(" ln-page-normal-width", string.Empty), Is.EqualTo(unknown.GetAttribute("class")));
	}

	/// <summary>A website draws a full-width page exactly as one of normal width and as one whose width is not known, as a page and as a section.</summary>
	/// <param name="themes">The themes of the page, separated by commas.</param>
	[TestCase("cms")]
	[TestCase("cms,header_cover")]
	[TestCase("cms,cms_section")]
	public void AWebsiteDrawsAFullWidthPageAsAnyOther(string themes) {
		var page = new Page { Title = "A page of the website", Themes = themes.Split(',') };
		var options = new RenderOptions { AssetBaseUrl = "/render-assets" };
		var wide = new HtmlRenderer().Render(page with { Width = PageWidth.Full }, options).Html;
		var normal = new HtmlRenderer().Render(page with { Width = PageWidth.Normal }, options).Html;
		var unknown = new HtmlRenderer().Render(page, options).Html;
		Assert.That(wide, Is.EqualTo(unknown));
		Assert.That(normal, Is.EqualTo(unknown));
		Assert.That(unknown, Does.Not.Contain("ln-page-full-width").And.Not.Contain("ln-page-normal-width"));
	}

	/// <summary>Every theme a website frames its pages with keeps one width, because each takes the switch from the CMS theme.</summary>
	/// <param name="theme">The theme.</param>
	[TestCase("cms")]
	[TestCase("cms_section")]
	[TestCase("cms_articles")]
	[TestCase("cms_library")]
	[TestCase("cms_gallery")]
	[TestCase("cms_header")]
	[TestCase("cms_footer")]
	[TestCase("cms_navbar")]
	public void EveryWebsiteThemeKeepsOneWidth(string theme) {
		foreach (var environment in new[] { RenderEnvironment.Offline, RenderEnvironment.Online }) {
			var session = new ThemeCatalog().CreateSession([theme], environment, Sphere10.Framework.Web.VisualRenderer.RenderMode.ReadOnly);
			Assert.That(session.Tokens.TryGetValue("page_full_width", out var value) ? Convert.ToString(value) : null, Is.EqualTo("off"), environment.ToString());
		}

		// The default theme, which a backup renders with, has no such switch.
		var backup = new ThemeCatalog().CreateSession(["default"], RenderEnvironment.Offline, Sphere10.Framework.Web.VisualRenderer.RenderMode.ReadOnly);
		Assert.That(backup.Tokens.ContainsKey("page_full_width"), Is.False);
	}

	/// <summary>A website and a backup both show the text size and the font that the author gave a page.</summary>
	/// <param name="themes">The themes of the page, separated by commas.</param>
	[TestCase("default")]
	[TestCase("cms")]
	[TestCase("cms,cms_section")]
	public void TheTextSizeAndFontOfAPageAreShownEverywhere(string themes) {
		var content = Content(new Page { Title = "Set in small serif", Width = PageWidth.Full, SmallText = true, Font = PageFont.Serif, Themes = themes.Split(',') });
		Assert.That(content.ClassList, Does.Contain("ln-page-small-text").And.Contain("ln-page-font-serif"));
	}

	// The element that holds the content of a rendered page.
	private static IElement Content(Page page) {
		var html = new HtmlRenderer().Render(page, new RenderOptions { AssetBaseUrl = "/render-assets" }).Html;
		return new HtmlParser().ParseDocument(html).QuerySelector(".ln-page-content");
	}
}
