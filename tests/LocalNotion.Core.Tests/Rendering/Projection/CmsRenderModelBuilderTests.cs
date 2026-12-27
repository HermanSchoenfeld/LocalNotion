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
using AngleSharp.Html.Parser;
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework.Data.Forms;
using Sphere10.Framework.Web.VisualRenderer.Forms;
using File = System.IO.File;
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;

namespace LocalNotion.Core.Tests;

[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class CmsRenderModelBuilderTests {
	private string _fixtureRoot;
	private CMSLocalNotionRepository _repository;

	[SetUp]
	public void SetUp() {
		_fixtureRoot = Path.Combine(Path.GetTempPath(), "localnotion-cms-projection-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_fixtureRoot);
	}

	[TearDown]
	public void TearDown() {
		try {
			_repository?.Dispose();
		} finally {
			var fullPath = Path.GetFullPath(_fixtureRoot);
			if (!fullPath.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
				throw new InvalidOperationException("Fixture path escaped its temporary parent.");
			if (Directory.Exists(fullPath))
				Directory.Delete(fullPath, true);
		}
	}

	/// <summary>Of an article's themes, a listing gives only the cover fit modifier to the feature of that article's summary, and to nothing else.</summary>
	[Test]
	public async Task ArticleFeatureProjectsOnlyTheExplicitCoverFitModifier([Values(false, true)] bool selected) {
		// The first of the two listed articles selects the modifier among its other themes, or leaves it out.
		await CreateDocument(LocalNotionMode.Online, "/");
		var item = _repository.GetCMSItem("docs");
		var first = _repository.Resources.GetPage(item.Parts[0]);
		var second = _repository.Resources.GetPage(item.Parts[1]);
		first.CMSProperties.Themes = selected ? ["header_small", "header_cover_contain", "table_scroll"] : ["header_small", "table_scroll"];
		second.CMSProperties.Themes = ["header_small"];
		var document = new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export")).Build(item);
		var summaries = Listing(document).Articles;
		Assert.That(summaries[0].Themes, Is.EqualTo(selected ? new[] { "cms_articles", "header_cover_contain" } : Array.Empty<string>()));
		Assert.That(summaries[1].Themes, Is.Empty, "Another article must retain its existing feature crop.");
		Assert.That(document.Themes, Is.EqualTo(new[] { "cms_articles" }), "Collection framing remains independent of article page Themes.");
		Assert.That(first.CMSProperties.Themes, Is.EqualTo(selected
			? new[] { "header_small", "header_cover_contain", "table_scroll" }
			: new[] { "header_small", "table_scroll" }), "Projection must preserve authored selections.");

		// The real renderer must enter and leave the feature's Theme scope without changing its sibling.
		var themesDirectory = Path.Combine(_fixtureRoot, "feature-overrides");
		var modifierDirectory = Path.Combine(themesDirectory, "header_cover_contain");
		Directory.CreateDirectory(modifierDirectory);
		await File.WriteAllTextAsync(Path.Combine(modifierDirectory, ".config.json"), "{\"type\":\"html\"}");
		await File.WriteAllTextAsync(
			Path.Combine(modifierDirectory, "articles_summary_feature.html"),
			"<div data-test-feature-fit=\"contain\" data-feature-url=\"{url}\">{thumbnail}</div>"
		);
		var renderer = new HtmlRenderer(new ThemeCatalog(new ThemeOptions { ThemesDirectory = themesDirectory }));
		var html = renderer.Render(document, new RenderOptions { Environment = RenderEnvironment.Online }).Html;
		var parsed = new HtmlParser().ParseDocument(html);
		// The renderer composes the summaries of the listing, so the scope of the modifier is read from the templates that it draws.
		Assert.That(Composed(document, catalog: new ThemeCatalog(new ThemeOptions { ThemesDirectory = themesDirectory }))
			.Where(block => block.Name is "articles_summary" or "articles_summary_alt").SelectMany(summary => summary.Themes), Is.Empty,
			"The modifier is scoped to the feature widget.");
		Assert.That(parsed.QuerySelectorAll("[data-test-feature-fit=contain]"), Has.Length.EqualTo(selected ? 1 : 0));
		Assert.That(parsed.QuerySelectorAll(".article-summary"), Has.Length.EqualTo(2));
		if (!selected)
			Assert.That(html, Is.EqualTo(new HtmlRenderer().Render(document, new RenderOptions { Environment = RenderEnvironment.Online }).Html),
				"Installing the modifier must leave an unselected collection's full HTML unchanged.");
	}

	/// <summary>
	/// A page inside a section takes the themes that the Internal page names for embedded pages, once each, and none of the section's own themes. A page
	/// outside a section takes neither.
	/// </summary>
	[Test]
	public async Task NativeChildModifiersComeFromInternalWithoutInheritingSectionLayout([Values(false, true)] bool nativeChild) {
		// Use real repository graphs so the inherited Internal token and native parent are projected together.
		await CreateDocument(LocalNotionMode.Online, "/");
		var item = _repository.GetCMSItem("docs/first");
		var page = _repository.Resources.GetPage(item.Parts[0]);
		var parent = AddArticle(page.ParentResourceID, "Parent section", "docs#parent", 3);
		parent.CMSProperties.PageType = CMSPageType.Section;
		parent.CMSProperties.Themes = ["business1", "shape_lineup"];
		page.CMSProperties.Themes = [];
		page.CMSProperties.Tags = [Constants.TagHideEmbeddedPages];
		if (nativeChild)
			page.ParentResourceID = parent.ID;
		var source = new Page { Id = page.ID };
		var paragraph = new LocalNotion.Core.ParagraphBlock {
			Id = Guid.NewGuid().ToString(),
			Paragraph = new() { RichText = [Run("Independent destination body")] }
		};
		_repository.Objects.Create(source);
		_repository.Objects.Create(paragraph);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = source.Id, Children = [new() { ObjectID = paragraph.Id }] });
		var internalId = Guid.NewGuid().ToString();
		var setting = new LocalNotion.Core.CodeBlock { Id = Guid.NewGuid().ToString(), Code = new() {
			Language = "plain text", Caption = [Run("embedded_page_themes")], RichText = [Run("h3_typed, h3_color_aux, h3_typed,,")]
		} };
		_repository.Objects.Create(setting);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = internalId, Children = [new() { ObjectID = setting.Id }] });
		item.InternalID = internalId;
		var document = (VisualPage)new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export")).Build(item);
		Assert.That(document.Themes, Is.EqualTo(nativeChild
			? new[] { "cms", "h3_typed", "h3_color_aux" }
			: new[] { "cms" }));
		Assert.That(document.HideEmbeddedPages, Is.True);
		Assert.That(document.Frame, Is.True, "A hidden reference must not hide the independently rendered child document.");
		Assert.That(document.Children.OfType<Sphere10.Framework.Web.VisualRenderer.Paragraph>().Count(), Is.EqualTo(1));
		Assert.That(Token(document, "embedded_page_themes"), Is.EqualTo("h3_typed, h3_color_aux, h3_typed,,"), "Source settings remain intact.");
	}

	/// <summary>
	/// Themes that the Internal page names for one page by its identifier reach that page only when it is inside a section, and never another page that
	/// shares the Internal page.
	/// </summary>
	[Test]
	public async Task PageScopedInternalModifiersDoNotLeakToOtherPagesOrDatasourceRows([Values(false, true)] bool nativeChild) {
		// Two pages share one Internal page, which names themes for the first of them only.
		await CreateDocument(LocalNotionMode.Online, "/");
		var firstItem = _repository.GetCMSItem("docs/first");
		var secondItem = _repository.GetCMSItem("docs/second");
		var first = _repository.Resources.GetPage(firstItem.Parts[0]);
		var second = _repository.Resources.GetPage(secondItem.Parts[0]);
		var parent = AddArticle(first.ParentResourceID, "Parent section", "docs#parent", 3);
		parent.CMSProperties.PageType = CMSPageType.Section;
		foreach (var page in new[] { first, second }) {
			if (nativeChild)
				page.ParentResourceID = parent.ID;
			AddSourcePage(page);
		}
		var caption = $"embedded_page_themes:{Guid.Parse(first.ID):D}";
		SetInternal(firstItem, (caption, "link_button, link_button,,"));
		secondItem.InternalID = firstItem.InternalID;
		var builder = new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export"));
		var firstDocument = builder.Build(firstItem);
		var secondDocument = builder.Build(secondItem);
		Assert.That(firstDocument.Themes, Is.EqualTo(nativeChild ? new[] { "cms", "link_button" } : new[] { "cms" }));
		Assert.That(secondDocument.Themes, Is.EqualTo(new[] { "cms" }), "Sharing an Internal source must not share another child's scoped Theme selection.");
		Assert.That(Token(firstDocument, caption), Is.EqualTo("link_button, link_button,,"), "The authored setting remains intact.");
	}

	[Test]
	public async Task CommonAndPageScopedInternalModifiersPreserveOrderAndNormalizePageIDs([Values("D", "N")] string pageIdFormat) {
		await CreateDocument(LocalNotionMode.Online, "/");
		var item = _repository.GetCMSItem("docs/first");
		var parent = AddArticle(_repository.CMSDatabaseID, "Parent section", "docs#parent", 3);
		parent.CMSProperties.PageType = CMSPageType.Section;
		var page = AddArticle(parent.ID, "Native child", "docs/native", 4, pageIdFormat);
		page.CMSProperties.Themes = ["h2_color_primary"];
		item.Parts = [page.ID];
		AddSourcePage(page);
		var caption = $"embedded_page_themes:{Guid.Parse(page.ID):D}";
		SetInternal(item, ("embedded_page_themes", "h3_typed,h3_color_aux,h3_typed"), (caption, "h3_color_aux, link_button, h3_typed,,link_button"));
		var document = new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export")).Build(item);
		Assert.That(document.Themes, Is.EqualTo(new[] { "cms", "h2_color_primary", "h3_typed", "h3_color_aux", "link_button" }));
		Assert.That(Token(document, caption), Is.EqualTo("h3_color_aux, link_button, h3_typed,,link_button"));
	}

	/// <summary>
	/// The forms of a page post to the forms service that the website's Internal page names, with its captcha site key. A form written without
	/// a captcha shows one beside its submit button, since the service checks a captcha for every form of a website that has a key.
	/// </summary>
	[Test]
	public async Task FormsPostToTheServiceThatTheInternalPageNames() {
		// The article holds a form without a captcha, and the Internal page names the service and its key.
		var block = await BuildFormAsync(ContactForm, ("forms_endpoint", "https://forms.example.test/\n"), ("forms_site_key", " site-key "));

		// The form posts to the service, and the captcha beside its button carries the key.
		Assert.That(block.Action, Is.EqualTo("https://forms.example.test/api/forms/v1/contact/submissions"));
		Assert.That(block.SubmitCaptcha?.SiteKey, Is.EqualTo("site-key"));
		Assert.That(Descendants(block).OfType<CaptchaView>(), Is.Empty, "The captcha stands beside the button, not among the fields");
	}

	/// <summary>A captcha that the author wrote among the fields stays where it is written, and the form shows no other.</summary>
	[Test]
	public async Task ACaptchaTheAuthorWroteStandsWhereItIsWritten() {
		// The form has its own captcha after its field, and the website has a key.
		var block = await BuildFormAsync(
			"""{ "name": "contact", "sections": [ { "fields": [ { "type": "textBox", "id": "Name", "label": "Name" }, { "type": "captcha", "id": "Robot" } ] } ] }""",
			("forms_endpoint", "https://forms.example.test/"),
			("forms_site_key", "site-key")
		);

		// The one captcha is the author's, among the fields, with the key.
		Assert.That(block.SubmitCaptcha, Is.Null);
		Assert.That(Descendants(block).OfType<CaptchaView>().Select(captcha => (captcha.Id, captcha.SiteKey)), Is.EqualTo(new[] { ("Robot", "site-key") }));
	}

	/// <summary>A website without a captcha site key adds no captcha to its forms.</summary>
	[TestCase(null)]
	[TestCase("  ")]
	public async Task AWebsiteWithoutASiteKeyAddsNoCaptcha(string siteKey) {
		// The website names the service, and its key is missing or blank.
		var block = siteKey == null
			? await BuildFormAsync(ContactForm, ("forms_endpoint", "https://forms.example.test/"))
			: await BuildFormAsync(ContactForm, ("forms_endpoint", "https://forms.example.test/"), ("forms_site_key", siteKey));

		// The form shows no captcha.
		Assert.That(block.SubmitCaptcha, Is.Null);
		Assert.That(Descendants(block).OfType<CaptchaView>(), Is.Empty);
	}

	/// <summary>
	/// Only the tag as it is spelled, with its at sign, hides the embedded pages of a section, and the section itself is still projected inside its page
	/// without a frame of its own.
	/// </summary>
	[TestCase("@HideEmbeddedPages", true)]
	[TestCase("HideEmbeddedPages", false)]
	[TestCase("hide_embedded_pages", false)]
	public async Task HideEmbeddedPagesTagAppliesToSectionWithoutHidingSectionContent(string tagName, bool hidesEmbeddedPages) {
		// A section that carries the tag is the only part of its page.
		await CreateDocument(LocalNotionMode.Online, "/");
		var item = _repository.GetCMSItem("docs/first");
		var page = _repository.Resources.GetPage(item.Parts[0]);
		page.CMSProperties.PageType = CMSPageType.Section;
		page.CMSProperties.Tags = [tagName];
		var source = new Page { Id = page.ID };
		_repository.Objects.Create(source);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = source.Id });
		item.ItemType = CMSItemType.SectionedPage;
		var document = new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export")).Build(item);
		var section = ((SectionedPage)document).Sections.Single();
		Assert.That(section.HideEmbeddedPages, Is.EqualTo(hidesEmbeddedPages));
		Assert.That(section.Themes, Does.Not.Contain(Constants.TagHideEmbeddedPages));
		Assert.That(section.Themes, Does.Contain("cms_section"));
		Assert.That(section, Is.InstanceOf<PagePart>(), "A section is a part of its page, which has no frame of its own.");
		Assert.That(document.Frame, Is.True);
	}

	/// <summary>A theme that is named like the tag that hides embedded pages stays a theme of the page and hides nothing.</summary>
	[TestCase("@HideEmbeddedPages")]
	[TestCase("HideEmbeddedPages")]
	[TestCase("hide_embedded_pages")]
	public async Task ThemeSelectionDoesNotActAsAControlTag(string themeName) {
		// The page selects the name as a theme and carries no tag.
		await CreateDocument(LocalNotionMode.Online, "/");
		var item = _repository.GetCMSItem("docs/first");
		var page = _repository.Resources.GetPage(item.Parts[0]);
		page.CMSProperties.Themes = [themeName];
		page.CMSProperties.Tags = [];
		_repository.Objects.Create(new Page { Id = page.ID });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = page.ID });
		var document = (VisualPage)new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export")).Build(item);
		Assert.That(document.HideEmbeddedPages, Is.False, "A Theme name must not be interpreted as a behavior Tag; old selections need explicit CMS migration.");
		Assert.That(document.Themes, Does.Contain(themeName), "Projection preserves authored Theme names without silently moving them between fields.");
	}

	[Test]
	public async Task ArticleProjectionPreservesSlugAndProvidesResolvedUrl(
		[Values("articles_category", "articles_category_active", "articles_summary", "articles_summary_alt")] string templateName,
		[Values("/", "https://example.test/content/")] string baseUrl
	) {
		var document = await CreateDocument(LocalNotionMode.Online, baseUrl);
		var (slug, url) = Destination(document, templateName);
		var expectedSlug = ExpectedSlug(templateName);
		Assert.That(slug, Is.EqualTo(expectedSlug), "Legacy themes prepend '/' to this slug.");
		Assert.That(url, Is.EqualTo(baseUrl.TrimEnd('/') + "/" + expectedSlug), "Resolved URLs retain the configured hosting prefix.");
	}

	/// <summary>
	/// An override of an article template that puts a slash before the slug, as the older themes did, still links the article from the root of the site,
	/// and its file is left as it was.
	/// </summary>
	[Test]
	public async Task LegacyArticleOverridesKeepRootRelativeSlugLinks(
		[Values("articles_category", "articles_category_active", "articles_summary", "articles_summary_alt")] string templateName,
		[Values("/", "https://example.test/content/")] string baseUrl
	) {
		// One article template of the listing is rendered alone, with an override from a themes folder of the test.
		var document = await CreateDocument(LocalNotionMode.Online, baseUrl);
		var template = Composed(document).Single(block => block.Name == templateName);
		var themesDirectory = Path.Combine(_fixtureRoot, "overrides");
		var themeDirectory = Path.Combine(themesDirectory, "cms_articles");
		Directory.CreateDirectory(themeDirectory);
		// This is the pre-extraction theme's slug contract, including its explicit slash.
		var templatePath = Path.Combine(themeDirectory, templateName + ".html");
		const string legacyTemplate = "<a href=\"/{slug}\">{title}</a>";
		await File.WriteAllTextAsync(templatePath, legacyTemplate);
		var renderer = new HtmlRenderer(new ThemeCatalog(new ThemeOptions { ThemesDirectory = themesDirectory }));
		var html = renderer.Render(Fragment(template), new RenderOptions { Environment = RenderEnvironment.Online }).Html;
		var links = new HtmlParser().ParseDocument(html).QuerySelectorAll("a[href]");
		Assert.That(links, Has.Length.EqualTo(1));
		Assert.That(links[0].GetAttribute("href"), Is.EqualTo("/" + ExpectedSlug(templateName)));
		Assert.That(await File.ReadAllTextAsync(templatePath), Is.EqualTo(legacyTemplate), "Existing template files must remain unchanged.");
	}

	/// <summary>A listing without an author, or with a blank one, is rendered with the default author, and the stored author is left as it was.</summary>
	[TestCase(null, "Local Notion")]
	[TestCase("", "Local Notion")]
	[TestCase(" ", "Local Notion")]
	[TestCase("\t\r\n", "Local Notion")]
	[TestCase("Sphere10", "Sphere10")]
	[TestCase("  Named & Co.  ", "  Named & Co.  ")]
	public async Task AuthorUsesLegacyDefaultOnlyWhenMissing(string author, string expectedAuthor) {
		// The projected document and the meta tag of its page have the expected author, and the stored item keeps the one it was given.
		var document = await CreateDocument(LocalNotionMode.Online, "/", author);
		Assert.That(document.Author, Is.EqualTo(expectedAuthor));
		var html = new HtmlRenderer().Render(document, new RenderOptions { Environment = RenderEnvironment.Online }).Html;
		var parsed = new HtmlParser().ParseDocument(html);
		Assert.That(parsed.QuerySelector("meta[name=author]")?.GetAttribute("content"), Is.EqualTo(expectedAuthor));
		Assert.That(_repository.GetCMSItem("docs").Author, Is.EqualTo(author), "Rendering defaults must not mutate the stored author.");
	}

	/// <summary>Each article template of a listing links the address that the mode and the base address of the repository resolve to.</summary>
	[TestCaseSource(nameof(EmbeddedLinkCases))]
	public async Task EmbeddedArticleTemplatesUseResolvedUrls(string templateName, LocalNotionMode mode, string baseUrl, string expectedUrl) {
		// The template is rendered alone, for the environment that matches the mode of the repository.
		var document = await CreateDocument(mode, baseUrl);
		var options = new RenderOptions {
			Environment = mode == LocalNotionMode.Online ? RenderEnvironment.Online : RenderEnvironment.Offline
		};
		var template = Composed(document, options).Single(block => block.Name == templateName);
		var html = new HtmlRenderer().Render(Fragment(template), options).Html;
		var links = new HtmlParser().ParseDocument(html).QuerySelectorAll("a[href]");
		Assert.That(links, Has.Length.EqualTo(1));
		Assert.That(links.Select(link => link.GetAttribute("href")), Is.All.EqualTo(expectedUrl));
	}

	/// <summary>Creates a website of two articles with its listing pages, and projects the listing at "docs", which gets the author given.</summary>
	private async Task<PageBase> CreateDocument(LocalNotionMode mode, string baseUrl, string author = null) {
		// The database of the website comes first, then the articles and the pages that the website publishes.
		var databaseId = Guid.NewGuid().ToString();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(
			_fixtureRoot, cmsDatabaseID: databaseId,
			pathProfile: new LocalNotionPathProfile { Mode = mode, BaseUrl = baseUrl }, logger: new NoOpLogger()
		);
		_repository.Objects.Create(new Database { Id = databaseId });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = databaseId });
		_repository.Resources.Create(new LocalNotionDatabase { ID = databaseId, Name = "cms", Title = "CMS", PrimaryDataSourceID = Guid.NewGuid().ToString("N") });
		var first = AddArticle(databaseId, "First article", "docs/first", 1);
		var second = AddArticle(databaseId, "Second article", "docs/second", 2);
		var items = new[] {
			new CMSItem { ItemType = CMSItemType.CategoryPage, Slug = "", Title = "All articles", Parts = [first.ID, second.ID], RenderPath = "cms/export/index.html" },
			new CMSItem { ItemType = CMSItemType.CategoryPage, Slug = "docs", Title = "Docs", Parts = [first.ID, second.ID], RenderPath = "cms/export/docs.html" },
			new CMSItem { ItemType = CMSItemType.Page, Slug = "docs/first", Title = first.Title, Parts = [first.ID], RenderPath = "cms/export/first-article.html" },
			new CMSItem { ItemType = CMSItemType.Page, Slug = "docs/second", Title = second.Title, Parts = [second.ID], RenderPath = "cms/export/second-article.html" }
		};
		items[1].Author = author;
		foreach (var item in items)
			_repository.AddOrUpdateCMSItem(item);
		return new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export")).Build(items[1]);
	}

	/// <summary>Gives a page its Notion object and a graph without blocks.</summary>
	private void AddSourcePage(LocalNotionPage page) {
		// The graph names the page alone, so the page has no blocks.
		_repository.Objects.Create(new Page { Id = page.ID });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = page.ID });
	}

	/// <summary>Gives an item an Internal page that holds one captioned code block for each setting.</summary>
	private void SetInternal(CMSItem item, params (string Caption, string Themes)[] settings) {
		// The caption of a block names the setting and its text lists the themes.
		var internalId = Guid.NewGuid().ToString("D");
		var blocks = settings.Select(setting => new LocalNotion.Core.CodeBlock {
			Id = Guid.NewGuid().ToString("D"),
			Code = new() { Language = "plain text", Caption = [Run(setting.Caption)], RichText = [Run(setting.Themes)] }
		}).ToArray();
		foreach (var block in blocks)
			_repository.Objects.Create(block);
		_repository.Graphs.Create(new NotionObjectGraph {
			ObjectID = internalId,
			Children = blocks.Select(block => new NotionObjectGraph { ObjectID = block.Id }).ToArray()
		});
		item.InternalID = internalId;
	}

	/// <summary>Adds a published article under a parent, with the slug and sequence given and an identifier in the format given.</summary>
	private LocalNotionPage AddArticle(string databaseId, string title, string slug, int sequence, string idFormat = "D") {
		// The page is stored first and gets its website properties afterwards.
		var pageId = Guid.NewGuid().ToString(idFormat);
		var page = new LocalNotionPage {
			ID = pageId, Name = title, Title = title, ParentResourceID = databaseId, Keywords = [],
			CreatedOn = new DateTime(2026, 1, 1), LastEditedOn = new DateTime(2026, 1, 2), Sequence = sequence
		};
		_repository.Resources.Create(page);
		page.CMSProperties = new CMSProperties {
			PageType = CMSPageType.Page, CustomSlug = slug, Root = "Docs", Category1 = "Articles",
			Status = CMSPageStatus.Published, Themes = [], Tags = [], Summary = "Article summary"
		};
		return page;
	}

	/// <summary>Wraps a template in a document of the articles theme without a frame or a page header, so that the template can be rendered alone.</summary>
	private static VisualPage Fragment(Template template) => new() {
		Frame = false, ShowTitle = false, Themes = ["cms_articles"], Children = [template]
	};

	private static RichTextText Run(string text) => new() { Text = new() { Content = text }, PlainText = text };

	// A form of one field, with no captcha and no submit button.
	private const string ContactForm = """{ "name": "contact", "sections": [ { "fields": [ { "type": "textBox", "id": "Name", "label": "Name" } ] } ] }""";

	/// <summary>Builds the first article with a form in a JSON code block, and the Internal page's settings, and returns the drawn form.</summary>
	private async Task<FormView> BuildFormAsync(string json, params (string Caption, string Text)[] settings) {
		await CreateDocument(LocalNotionMode.Online, "/");
		var item = _repository.GetCMSItem("docs/first");
		var page = _repository.Resources.GetPage(item.Parts[0]);
		var form = new LocalNotion.Core.CodeBlock {
			Id = Guid.NewGuid().ToString("D"),
			Code = new() { Language = "json", Caption = [Run(NotionRenderModelBuilder.FormCaption)], RichText = [Run(json)] }
		};
		_repository.Objects.Create(new Page { Id = page.ID });
		_repository.Objects.Create(form);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = page.ID, Children = [new NotionObjectGraph { ObjectID = form.Id }] });
		SetInternal(item, settings);
		var document = new CmsRenderModelBuilder(_repository, Path.Combine(_fixtureRoot, "cms", "export")).Build(item);
		return Descendants(document).OfType<FormView>().Single();
	}

	/// <summary>The value of a token of a page.</summary>
	private static string Token(PageBase page, string name) => page.Tokens.Single(token => token.Name == name).Value;

	/// <summary>The listing of articles that the builder projects for a listing item.</summary>
	private static ArticlesPage Listing(PageBase page) {
		Assert.That(page, Is.InstanceOf<ArticlesPage>());
		return (ArticlesPage)page;
	}

	/// <summary>The slug and the address of the category or the summary of a listing that an article template draws.</summary>
	private static (string Slug, string Url) Destination(PageBase page, string templateName) {
		// Each of the listing's categories, from its root down, and each of its summaries is drawn by one of the templates.
		var listing = Listing(page);
		var categories = Categories(new[] { listing.Root }.Concat(listing.Categories)).ToArray();
		return templateName switch {
			"articles_category" => categories.Where(category => !category.Current).Select(category => (category.Slug, category.Url)).Single(),
			"articles_category_active" => categories.Where(category => category.Current).Select(category => (category.Slug, category.Url)).Single(),
			"articles_summary" => listing.Articles.Where(summary => !summary.Alternate).Select(summary => (summary.Slug, summary.Url)).Single(),
			"articles_summary_alt" => listing.Articles.Where(summary => summary.Alternate).Select(summary => (summary.Slug, summary.Url)).Single(),
			_ => throw new ArgumentOutOfRangeException(nameof(templateName))
		};

		static IEnumerable<Category> Categories(IEnumerable<Category> categories)
			=> categories.SelectMany(category => Categories(category.Children).Prepend(category));
	}

	/// <summary>Lists a node and every node beneath it, in pages and containers.</summary>
	private static IEnumerable<Sphere10.Framework.Web.VisualRenderer.Node> Descendants(Sphere10.Framework.Web.VisualRenderer.Node node) {
		yield return node;
		var children = node switch {
			VisualPage page => page.Children,
			Container container => container.Children,
			_ => []
		};
		foreach (var descendant in children.SelectMany(Descendants))
			yield return descendant;
	}

	/// <summary>Every template that the renderer composes and draws for a page, in the order in which it draws them.</summary>
	private static Template[] Composed(PageBase page, RenderOptions options = null, ThemeCatalog catalog = null) {
		var renderer = new TemplateRecorder(catalog);
		renderer.Render(page, options ?? new RenderOptions { Environment = RenderEnvironment.Online });
		return renderer.Templates.ToArray();
	}

	/// <summary>A renderer that records the templates that it draws.</summary>
	private sealed class TemplateRecorder(ThemeCatalog catalog) : HtmlRenderer(catalog) {
		public List<Template> Templates { get; } = [];

		protected override string Render(Template template) {
			Templates.Add(template);
			return base.Render(template);
		}
	}

	private static string ExpectedSlug(string templateName) => templateName switch {
		"articles_category" => "",
		"articles_category_active" => "docs",
		"articles_summary" => "docs/first",
		"articles_summary_alt" => "docs/second",
		_ => throw new ArgumentOutOfRangeException(nameof(templateName))
	};

	private static IEnumerable<TestCaseData> EmbeddedLinkCases() {
		foreach (var (templateName, slug, file) in new[] {
			("articles_category", "", "index.html"),
			("articles_category_active", "docs", "docs.html"),
			("articles_summary", "docs/first", "first-article.html"),
			("articles_summary_alt", "docs/second", "second-article.html")
		}) {
			yield return new TestCaseData(templateName, LocalNotionMode.Online, "/", "/" + slug);
			yield return new TestCaseData(templateName, LocalNotionMode.Online, "https://example.test/content/", "https://example.test/content/" + slug);
			yield return new TestCaseData(templateName, LocalNotionMode.Offline, "", file);
		}
	}
}
