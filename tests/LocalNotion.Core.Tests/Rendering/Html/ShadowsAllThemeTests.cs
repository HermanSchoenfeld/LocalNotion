// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using AngleSharp.Html.Parser;
using NUnit.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// Other types of these names are in scope too, so the renderer's are named here.
using Node = Sphere10.Framework.Web.VisualRenderer.Node;

[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class ShadowsAllThemeTests {

	[Test]
	public void ShadowsAllGivesHeadingsImagesAndCalloutsTheSharedShadow() {
		var page = new Group {
			Children = [
				new Heading { Id = "title", Level = 1, Content = ["Title"] },
				new Heading { Id = "section", Level = 2, Content = ["Section"] },
				new Image { Id = "photo", Url = "https://example.test/photo.png", Alt = "Photo" },
				new Callout { Id = "note", Content = ["Note"] }
			]
		};
		var plain = Parse(page, "cms");
		var shadowed = Parse(page, "cms", "shadows_all", "shadow_md");

		Assert.That(Classes(plain, "#photo img"), Does.Not.Contain("shadow"), "Without the theme the CMS adds no shadow.");
		Assert.That(Classes(shadowed, "#photo img"), Does.Contain("shadow"));
		Assert.That(Classes(shadowed, "#title"), Does.Contain("text-shadow-md"), "Headings take the shared text shadow at the chosen strength.");
		Assert.That(Classes(shadowed, "#section"), Does.Contain("text-shadow-md"));
		Assert.That(shadowed.QuerySelector("#note")?.OuterHtml ?? string.Empty, Does.Contain("shadow"));
	}

	private static AngleSharp.Html.Dom.IHtmlDocument Parse(Node page, params string[] themes)
		=> new HtmlParser().ParseDocument(new HtmlRenderer().RenderSnippet(page, new RenderOptions { Themes = themes, Environment = RenderEnvironment.Online }).Html);

	private static string Classes(AngleSharp.Html.Dom.IHtmlDocument document, string selector) {
		var element = document.QuerySelector(selector);
		if (element == null)
			return string.Empty;
		// The anchor can sit on a wrapper; the classes of the element and its descendants are what render the shadow.
		return element.ClassName + " " + string.Join(" ", System.Linq.Enumerable.Select(element.QuerySelectorAll("*"), child => child.ClassName));
	}
}
