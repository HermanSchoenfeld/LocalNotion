// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using Sphere10.Framework.Web.VisualRenderer;
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>
/// Builds the pages of the website for the renderer: a page, a page of sections, a listing of articles, a library or a gallery, framed by
/// the header, the menu and the footer that the item names. The renderer draws each kind from the templates of the cms themes.
/// </summary>
public sealed partial class CmsRenderModelBuilder {

	// The theme that a page names to leave the part without content.
	private const string EmptyTheme = "empty";

	// The prefix of the themes that give a part of the website its separator. Authors name them so in Notion, and the renderer draws the
	// separator by the theme separator_ and its name.
	private const string ShapeThemePrefix = "shape_";

	// The prefix of the renderer's separator themes, which a page that is not a part keeps as a theme.
	private const string SeparatorThemePrefix = "separator_";

	private readonly CMSLocalNotionRepository _repository;

	private readonly ILocalNotionRepository _sources;

	private readonly NotionRenderModelBuilder _pages;

	private readonly string _outputDirectory;

	public CmsRenderModelBuilder(CMSLocalNotionRepository repository, string outputDirectory, ILogger logger = null)
		: this(repository, outputDirectory, logger, repository) {
	}

	internal CmsRenderModelBuilder(CMSLocalNotionRepository repository, string outputDirectory, ILogger logger, ILocalNotionRepository sources) {
		_repository = repository ?? throw new ArgumentNullException(nameof(repository));
		_sources = sources ?? throw new ArgumentNullException(nameof(sources));
		_outputDirectory = Path.GetFullPath(outputDirectory);
		_pages = new NotionRenderModelBuilder(_sources, logger);
	}

	/// <summary>Builds the page that the renderer draws for an item of the website.</summary>
	/// <param name="pageNumber">The file of a listing to build. Any other page has only the first.</param>
	public PageBase Build(CMSItem item, int pageNumber = 1) => Build(item, pageNumber, null);

	/// <summary>
	/// Builds the page that the renderer draws for an item of the website. A listing that the caller has already read is used as it is, and one
	/// that is not given is read when the item needs it.
	/// </summary>
	internal PageBase Build(CMSItem item, int pageNumber, CmsArticleListing listing) {
		// Only a listing has more than one file.
		ArgumentNullException.ThrowIfNull(item);
		if (pageNumber < 1 || (!item.IsListing && pageNumber != 1))
			throw new ArgumentOutOfRangeException(nameof(pageNumber));

		// The forms of the item's content and framing post to the forms service that the Internal page names.
		var tokens = ReadSiteTokens(item);
		_pages.FormEndpoint = tokens["forms_endpoint"];
		_pages.FormSiteKey = tokens["forms_site_key"];

		// The type of the item decides what kind of page it is.
		PageBase page = item.ItemType switch {
			CMSItemType.Page when item.Parts.Length == 1 => BuildPage(item.Parts[0]),
			CMSItemType.Page => throw new InvalidOperationException("Page-based CMS items must have exactly one part."),
			CMSItemType.SectionedPage => BuildSections(item),
			CMSItemType.CategoryPage or CMSItemType.LibraryPage => BuildListing(item, pageNumber, listing),
			CMSItemType.GalleryPage => BuildGallery(item),
			_ => throw new NotSupportedException($"Unsupported CMS item type '{item.ItemType}'.")
		};

		// Empty parts remain empty without loading inherited framing.
		if (page is VisualPage empty && IsEmpty(empty.Themes))
			return Empty(empty);

		// A page that a listing holds is an article and gets the navigation of one.
		if (page is VisualPage article && _repository.CMSItems.Any(listingItem =>
			listingItem.IsListing && listingItem.Parts.Contains(item.Parts[0], StringComparer.OrdinalIgnoreCase)))
			page = AddArticleNavigation(item, article);

		// Standalone native child pages can opt into modifiers without inheriting section layout themes.
		if (page is VisualPage child) {
			var source = _repository.Resources.GetPage(item.Parts[0]);
			if (StandsInsidePage(source)) {
				var commonThemes = tokens.TryGetValue("embedded_page_themes", out var common) ? common : null;
				var pageThemes = Guid.TryParse(source.ID, out var pageID) && tokens.TryGetValue($"embedded_page_themes:{pageID:D}", out var scoped) ? scoped : null;
				if (commonThemes != null || pageThemes != null)
					page = child = child with { Themes = PageThemes(child.Themes
						.Concat(new[] { commonThemes, pageThemes }.Where(value => value != null)
							.SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
						.Distinct(StringComparer.Ordinal)) };
			}

			// Empty parts remain empty, including framing, as with the existing empty theme.
			if (IsEmpty(child.Themes))
				return Empty(child);

			// A page of a library stands inside the library's frame.
			if (TryFindLibrary(item, out var library))
				page = BuildLibraryArticle(item, child, library);
		}

		// Every page gets the framing and the tokens of the site, and what its authors wrote by convention becomes the blocks it stands for.
		return ApplyConventions(page with {
			Tokens = tokens.Select(token => new Token { Name = token.Key, Value = token.Value }).ToArray(),
			Header = string.IsNullOrWhiteSpace(item.HeaderID) ? null : BuildPart<Header>(item.HeaderID, CMSPageType.Header),
			NavBar = string.IsNullOrWhiteSpace(item.MenuID) ? null : BuildPart<NavBar>(item.MenuID, CMSPageType.NavBar),
			Footer = string.IsNullOrWhiteSpace(item.FooterID) ? null : BuildPart<Footer>(item.FooterID, CMSPageType.Footer),
			Author = string.IsNullOrWhiteSpace(item.Author) ? "Local Notion" : item.Author
		});
	}

	// Gives an article the breadcrumb and the table of contents that its author left out.
	private VisualPage AddArticleNavigation(CMSItem item, VisualPage page) {
		// A breadcrumb is added unless the article has one. A table of contents is added when the article has none and has a heading of the first
		// three levels with text.
		var blocks = page.Children.SelectMany(Descendants).ToArray();
		var navigation = new List<Block>();
		if (!blocks.OfType<Breadcrumb>().Any())
			navigation.Add(_pages.BuildBreadcrumb(item.Parts[0], _outputDirectory));
		if (!blocks.OfType<TableOfContents>().Any() && blocks.OfType<Heading>().Any(heading =>
			heading.Level is >= 1 and <= 3 && heading.Content.Any(HasText)))
			navigation.Add(new TableOfContents { PlainText = "Table of Contents" + Environment.NewLine });

		// A generated table of contents follows the authored breadcrumb's owner without moving native content.
		if (navigation.Count == 1 && navigation[0] is TableOfContents) {
			var breadcrumbIndex = Array.FindIndex(page.Children, child => Descendants(child).OfType<Breadcrumb>().Any());
			return page with {
				Children = page.Children.Take(breadcrumbIndex + 1).Concat(navigation).Concat(page.Children.Skip(breadcrumbIndex + 1)).ToArray()
			};
		}
		return navigation.Count == 0 ? page : page with { Children = navigation.Concat(page.Children).ToArray() };

		// A block and everything beneath it.
		static IEnumerable<Block> Descendants(Block block) {
			yield return block;
			if (block is Container container)
				foreach (var child in container.Children.SelectMany(Descendants))
					yield return child;
		}

		// Whether a piece of mixed text shows any text: a string, an equation or an inline's own plain text.
		static bool HasText(object content) => content switch {
			string text => !string.IsNullOrWhiteSpace(text),
			Equation equation => !string.IsNullOrWhiteSpace(equation.Expression),
			InlineContainer container => container.Content.Any(HasText),
			Inline inline => !string.IsNullOrWhiteSpace(inline.PlainText),
			_ => false
		};
	}

	// The page that is made of sections, which are the parts of the item in their order.
	private SectionedPage BuildSections(CMSItem item) {
		// The page is titled by the last category of its first section, or by the title of that section.
		var pages = item.Parts.Select(_repository.Resources.GetPage).ToArray();
		var first = pages.FirstOrDefault();
		var title = first?.CMSProperties?.Categories.LastOrDefault() ?? first?.Title ?? Constants.DefaultResourceTitle;
		return Shell(new SectionedPage { Sections = pages.Select(page => BuildPart<Section>(page.ID, CMSPageType.Section)).ToArray() },
			item, "cms", "cms-sectioned-page", title, pages);
	}

	// A listing is drawn as what its branch is now, which is a library when every page beneath it is a Library page and an article collection
	// otherwise. The stored item keeps its type until a page beneath it changes, which the removal of the last ordinary page does not do.
	private ListingPage BuildListing(CMSItem item, int pageNumber, CmsArticleListing listing)
		=> _repository.CMSDatabase.TryGetContent(item.Slug, out var content) && content.Type == CMSContentType.Library
			? BuildLibraryListing(item, pageNumber, listing)
			: BuildArticles(item, pageNumber, listing);

	// One file of an article listing, which shows the categories of the site beside the summaries of its articles.
	private ArticlesPage BuildArticles(CMSItem item, int pageNumber, CmsArticleListing listing) {
		// The listing supplies the articles of this file, and the logical root of the content supplies the categories.
		var content = _repository.CMSDatabase.GetContent(item.Slug);
		listing ??= new CmsArticleListing(_repository, item);
		var articles = listing.Articles;
		var root = content.GetLogicalContentRoot();
		var source = articles.SelectMany(node => node.Content).FirstOrDefault();
		var page = Shell(new ArticlesPage {
			Root = new Category {
				Title = root.Title.ToUpperInvariant(),
				Slug = LocalNotionHelper.SanitizeSlug(root.Slug),
				Url = ResolveCmsUrl(source, root.Slug),
				Current = root.Slug.Equals(content.Slug, StringComparison.OrdinalIgnoreCase)
			},
			Categories = root.Children.Where(node => node.IsListing).Select(node => Category(node, 1, new HashSet<CMSContentNode>())).ToArray()
		}, item, "cms_articles", "cms-articles", content.Title, articles.SelectMany(node => node.Content).ToArray());
		return Listing(page, item, pageNumber, listing, source) with {
			Keywords = content.Keywords.ToArray(),
			Description = content.Summary
		};

		// One category of the listing's hierarchy, with the categories beneath it.
		Category Category(CMSContentNode node, int indent, HashSet<CMSContentNode> ancestry) {
			if (indent > 128 || !ancestry.Add(node))
				throw new InvalidOperationException("Cycle or excessive depth in CMS category hierarchy.");
			try {
				return new Category {
					// Existing theme overrides prepend '/' to the slug, and resolved destinations use the separate url token.
					Slug = LocalNotionHelper.SanitizeSlug(node.Slug),
					Url = ResolveCmsUrl(source, node.Slug),
					Title = node.Title ?? "",
					Current = node.Slug.Equals(content.Slug, StringComparison.OrdinalIgnoreCase),
					Children = node.Children.Where(child => child.IsListing).Select(child => Category(child, indent + 1, ancestry)).ToArray()
				};
			} finally { ancestry.Remove(node); }
		}
	}

	// A listing with the summaries of one of its files and the addresses of all of them.
	private T Listing<T>(T page, CMSItem item, int pageNumber, CmsArticleListing listing, LocalNotionEditableResource source) where T : ListingPage
		=> (T)(((ListingPage)page) with {
			Articles = listing.GetPage(pageNumber).Select((node, index) => Summary(node, index % 2 == 1)).ToArray(),
			PageNumber = pageNumber,
			PageCount = listing.PageCount,
			PageSize = CmsArticleListing.PageSize,
			TotalCount = listing.Articles.Length,
			PageUrls = listing.PageCount == 1 ? [] : Enumerable.Range(1, listing.PageCount).Select(number => ListingPageUrl(item, listing, number, source)).ToArray()
		});

	// The address of one file of a listing. Online the files share the address of the listing and differ by a query, and for viewing from disk
	// each file has the path that was reserved for it.
	private string ListingPageUrl(CMSItem item, CmsArticleListing listing, int number, LocalNotionEditableResource source) {
		if (_repository.Paths.Mode == LocalNotionMode.Online) {
			var url = ResolveCmsUrl(source, item.Slug);
			return number > 1 ? url + "?page=" + number.ToString(CultureInfo.InvariantCulture) : url;
		}
		if (item.ListingRenderPaths == null || item.ListingRenderPaths.Length != listing.PageCount)
			throw new InvalidOperationException("Offline article listing paths must be reserved before projection.");
		return Path.GetRelativePath(_outputDirectory, Path.GetFullPath(item.ListingRenderPaths[number - 1],
			_repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute))).Replace('\\', '/');
	}

	// One article of a listing: its title, date, feature and summary, as one link to the article.
	private ArticleSummary Summary(CMSContentNode node, bool alternate) {
		// The feature must not repeat the thumbnail. When both name the same file the cover is tried instead, and no feature is shown when that
		// leads to the same file again.
		var primary = node.Content.FirstOrDefault();
		var image = primary == null ? "" : Feature(primary);
		var thumbnail = node.Thumbnail;
		var thumbnailUrl = thumbnail.Type == ThumbnailType.Image ? Resolve(primary, thumbnail.Data) : "";
		if (!string.IsNullOrWhiteSpace(image) && !string.IsNullOrWhiteSpace(thumbnailUrl) && Tools.FileSystem.DoPathsReferToSameFileName(image, thumbnailUrl)) {
			image = Feature(primary, preferCover: true);
			if (!string.IsNullOrWhiteSpace(image) && Tools.FileSystem.DoPathsReferToSameFileName(image, thumbnailUrl))
				image = "";
		}
		return new ArticleSummary {
			Title = node.Title ?? "",
			Created = ListingDate(node.CreatedOn),
			Summary = node.Summary ?? "",
			Slug = LocalNotionHelper.SanitizeSlug(node.Slug),
			Url = ResolveCmsUrl(primary, node.Slug),
			Icon = thumbnail.Type switch {
				ThumbnailType.Emoji => thumbnail.Data,
				ThumbnailType.Image => thumbnailUrl,
				_ => null
			},
			Image = image,
			Alternate = alternate,
			// Only the cover-fit modifier belongs on the feature. Page layout Themes must not enter the collection.
			Themes = primary?.CMSProperties?.Themes?.Contains("header_cover_contain", StringComparer.Ordinal) == true ? ["cms_articles", "header_cover_contain"] : []
		};
	}

	// The gallery, which shows a card for every public page beneath it and a badge for every category of those pages.
	private GalleryPage BuildGallery(CMSItem item) {
		// The gallery is titled by the root of its first page, and the identifier made from that title prefixes the names of its badges.
		var content = _repository.CMSDatabase.GetContent(item.Slug);
		var pages = content.Children.SelectMany(node => node.Content).Where(CMSHelper.IsPublicContent).ToArray();
		var title = pages.FirstOrDefault()?.CMSProperties?.Root ?? pages.FirstOrDefault()?.Title ?? Constants.DefaultResourceTitle;
		var galleryId = Tools.Text.ToCasing(TextCasing.KebabCase, title, FirstCharacterPolicy.HtmlDomObj);
		return Shell(new GalleryPage {
			Badges = pages.SelectMany(Badges).DistinctBy(badge => badge.Name).ToArray(),
			Cards = pages.Select(Card).ToArray()
		}, item, "cms_gallery", "cms-gallery", title, pages);

		// The badges of a page, one for each category that it has.
		IEnumerable<GalleryBadge> Badges(LocalNotionPage page) {
			var properties = page.CMSProperties;
			if (properties == null)
				yield break;
			foreach (var category in new[] { properties.Category1, properties.Category2, properties.Category3, properties.Category4, properties.Category5 })
				if (!string.IsNullOrWhiteSpace(category))
					yield return new GalleryBadge { Title = category, Name = galleryId + "-" + Tools.Text.ToCasing(TextCasing.KebabCase, category, FirstCharacterPolicy.HtmlDomObj) };
		}

		// The card of a page, which links the page, names its badges and shows its feature as the cover.
		Card Card(LocalNotionPage page) {
			var image = Feature(page);
			return new Card {
				Badges = Badges(page).Select(badge => badge.Name).ToArray(),
				Url = ResolveCmsUrl(page, page.CMSProperties?.CustomSlug ?? (page.TryGetRender(RenderType.HTML, out var render) ? render.Slug : "/")),
				Title = page.Title ?? "",
				Summary = page.CMSProperties?.Summary ?? "",
				Cover = string.IsNullOrEmpty(image) ? null : image
			};
		}
	}

	// A page that the website composes from several pages of the database, which carries their combined keywords, dates and identifiers.
	private T Shell<T>(T page, CMSItem item, string theme, string type, string title, LocalNotionPage[] pages) where T : PageBase
		=> (T)(((PageBase)page) with {
			Title = title ?? Constants.DefaultResourceTitle,
			Description = item.Description ?? "",
			Author = string.IsNullOrWhiteSpace(item.Author) ? "Local Notion" : item.Author,
			Keywords = LocalNotionHelper.CombineMultiPageKeyWords(pages.Select(value => value.Keywords ?? [])).ToArray(),
			Created = pages.Length == 0 ? DateTimeOffset.MinValue : Timestamp(pages.Min(value => value.CreatedOn)),
			Updated = pages.Length == 0 ? DateTimeOffset.MinValue : Timestamp(pages.Min(value => value.LastEditedOn)),
			SourceId = string.Join(", ", pages.Select(value => value.ID)),
			SourceType = type,
			ObjectType = type,
			Themes = [theme]
		});

	// Whether a page stands inside another page: as its native child page, or as a row of a database that a page of the website shows.
	private bool StandsInsidePage(LocalNotionPage page)
		=> page.ParentResourceID != null && _repository.Resources.TryGet(page.ParentResourceID, out var parent) && parent.Type == LocalNotionResourceType.Page ||
			CMSHelper.TryGetShownDatabase(_repository, page, out _, out _);

	// A page of the database that is a page of the website on its own.
	private VisualPage BuildPage(string pageId) {
		var themes = Themes(pageId, "cms");
		if (IsEmpty(themes))
			return new VisualPage { Frame = false, ShowTitle = false, Themes = PageThemes(themes) };
		return _pages.Build(pageId, _outputDirectory) with { Frame = true, Themes = PageThemes(themes) };
	}

	// A page of the database in the role of a part of a page of the website: a section, the header, the menu or the footer. Its shape theme is
	// its separator.
	private T BuildPart<T>(string pageId, CMSPageType type) where T : PagePart, new() {
		var themes = Themes(pageId, type switch {
			CMSPageType.Header => "cms_header",
			CMSPageType.NavBar => "cms_navbar",
			CMSPageType.Section => "cms_section",
			CMSPageType.Footer => "cms_footer",
			_ => throw new NotSupportedException($"Unsupported CMS part '{type}'.")
		});
		var separator = themes.LastOrDefault(IsSeparatorTheme);
		var partThemes = themes.Where(theme => !IsSeparatorTheme(theme)).ToArray();
		var part = new T {
			Themes = partThemes,
			Separator = separator == null ? null : separator[(separator.StartsWith(ShapeThemePrefix, StringComparison.Ordinal) ? ShapeThemePrefix : SeparatorThemePrefix).Length..]
		};
		if (IsEmpty(themes))
			return (T)(((PagePart)part) with { ShowTitle = false });
		var page = _pages.Build(pageId, _outputDirectory);
		return (T)(((PagePart)part) with {
			Id = page.Id,
			SourceId = page.SourceId,
			SourceType = page.SourceType,
			ObjectType = page.ObjectType,
			PlainText = page.PlainText,
			Title = page.Title,
			Name = page.Name,
			Description = page.Description,
			Icon = page.Icon,
			Cover = page.Cover,
			CoverPosition = page.CoverPosition,
			Font = page.Font,
			Width = page.Width,
			SmallText = page.SmallText,
			TitleOnCover = page.TitleOnCover,
			ShowTitle = page.ShowTitle,
			HideEmbeddedPages = page.HideEmbeddedPages,
			Created = page.Created,
			Updated = page.Updated,
			Subtitle = page.Subtitle,
			Children = page.Children
		});
	}

	// The themes of a page of the database in a role: the role's own theme, then the page's themes. A page that lies inside another page also
	// takes the themes of the pages above it.
	private List<string> Themes(string pageId, string roleTheme) {
		var page = _repository.Resources.GetPage(pageId);
		var themes = new[] { roleTheme }.Union(page.CMSProperties?.Themes ?? []).ToList();
		var ancestry = new List<LocalNotionResource>();
		var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		LocalNotionResource ancestor = page;
		while (ancestor != null && visited.Add(ancestor.ID)) {
			ancestry.Add(ancestor);
			if (ancestor.ParentResourceID == null || !_repository.Resources.TryGet(ancestor.ParentResourceID, out ancestor))
				break;
		}
		if (StandsInsidePage(page))
			themes.AddRange(ancestry.OfType<LocalNotionEditableResource>()
				.Where(value => value.CMSProperties is { PageType: CMSPageType.Page or CMSPageType.Library, Themes: not null })
				.SelectMany(value => value.CMSProperties.Themes).Distinct());
		return themes;
	}

	// The themes of a page that is not a part, which keeps a shape theme as the renderer's separator theme of the same name.
	private static string[] PageThemes(IEnumerable<string> themes)
		=> themes.Select(theme => theme.StartsWith(ShapeThemePrefix, StringComparison.Ordinal) ? SeparatorThemePrefix + theme[ShapeThemePrefix.Length..] : theme).ToArray();

	private static bool IsSeparatorTheme(string theme)
		=> theme.StartsWith(ShapeThemePrefix, StringComparison.Ordinal) || theme.StartsWith(SeparatorThemePrefix, StringComparison.Ordinal);

	private static bool IsEmpty(IEnumerable<string> themes) => themes.Contains(EmptyTheme, StringComparer.OrdinalIgnoreCase);

	// A page without content and without a frame, as the empty theme asks.
	private static VisualPage Empty(VisualPage page) => page with { Frame = false, ShowTitle = false, Children = [] };

	// The tokens of a page of the website, which are the values that its Internal page sets and the icon of the site.
	private Dictionary<string, string> ReadSiteTokens(CMSItem item) {
		// Every token has a default, and a code block of the Internal page sets the token that its caption names.
		var tokens = new Dictionary<string, string> {
			["html_body_start"] = "",
			["html_body_end"] = "",
			["html_head_start"] = "",
			["html_head_end"] = "",
			["google_tag"] = "",
			// The site navigation of the pages: empty for its defaults, "off" for ordinary page loads, or a JSON object of its settings.
			["page_navigation"] = "",
			["page_header"] = "",
			["page_navbar"] = "",
			["page_footer"] = "",
			["color"] = "default",
			["site_icon_url"] = "",
			// The forms service that the forms of the site post to, and its captcha site key.
			["forms_endpoint"] = "",
			["forms_site_key"] = ""
		};
		if (!string.IsNullOrWhiteSpace(item.InternalID))
			foreach (var graphNode in EnumerateInternalNodes(_sources.Graphs.Get(item.InternalID))) {
				if (string.IsNullOrWhiteSpace(graphNode.ObjectID) || !_sources.Objects.TryGet(graphNode.ObjectID, out var source)
					|| source is not LocalNotion.Core.CodeBlock block)
					continue;
				var caption = block.Code.Caption.ToPlainText();
				if (!string.IsNullOrWhiteSpace(caption))
					tokens[caption.Trim()] = block.Code.RichText.ToPlainText();
			}
		if (_repository.Resources.TryGet(_repository.CMSDatabaseID, out var resource) && resource is LocalNotionEditableResource database
			&& database.Thumbnail.Type == ThumbnailType.Image)
			tokens["site_icon_url"] = WebUtility.HtmlEncode(Resolve(database, database.Thumbnail.Data));
		return tokens;
	}

	private static IEnumerable<NotionObjectGraph> EnumerateInternalNodes(NotionObjectGraph root) {
		var pending = new Stack<(NotionObjectGraph Node, int Depth)>();
		var seen = new HashSet<NotionObjectGraph>(ReferenceEqualityComparer.Instance);
		pending.Push((root, 0));
		while (pending.TryPop(out var next)) {
			if (next.Node == null || next.Depth > 96 || !seen.Add(next.Node))
				continue;
			yield return next.Node;
			var children = next.Node.Children ?? [];
			for (var index = children.Length - 1; index >= 0; index--)
				pending.Push((children[index], next.Depth + 1));
		}
	}

	// The address of the image that stands for a page in a listing or a gallery, which is its first image, its cover or its thumbnail.
	private string Feature(LocalNotionPage page, bool preferCover = false) {
		// The candidates are tried in the order that the tags of the page ask for, and the first one that has an address is taken.
		var tags = page.CMSProperties?.Tags ?? [];
		string FirstImage() => !string.IsNullOrWhiteSpace(page.FeatureImageID) && _sources.Objects.TryGet(page.FeatureImageID, out var value) && value is ImageBlock image
			? _pages.ResolveMediaUrl(page, image.Image, _outputDirectory) : "";
		string Cover() => Resolve(page, page.Cover);
		string Thumbnail() => page.Thumbnail.Type == ThumbnailType.Image ? Resolve(page, page.Thumbnail.Data) : "";
		var candidates = preferCover ? new Func<string>[] { Cover, Thumbnail }
			: tags.Contains(Constants.TagUseFirstImageAsFeature) ? [FirstImage, Cover, Thumbnail]
			: tags.Contains(Constants.TagUseCoverAsFeature) ? [Cover, Thumbnail]
			: tags.Contains(Constants.TagUseThumbnailAsFeature) ? [Thumbnail]
			: [FirstImage, Cover, Thumbnail];
		return candidates.Select(candidate => candidate()).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";
	}

	private string Resolve(LocalNotionEditableResource source, string urlValue)
		=> string.IsNullOrWhiteSpace(urlValue) ? "" : source == null ? urlValue : _pages.ResolveUrl(source, urlValue, _outputDirectory);

	private string ResolveCmsUrl(LocalNotionEditableResource source, string slug) {
		if (string.IsNullOrWhiteSpace(slug))
			slug = "";
		if (Uri.TryCreate(slug, UriKind.Absolute, out var external) && external.Scheme is "http" or "https")
			return slug;
		var anchorIndex = slug.IndexOf('#');
		var anchor = anchorIndex >= 0 ? slug[anchorIndex..] : "";
		var targetSlug = anchorIndex >= 0 ? slug[..anchorIndex] : slug;
		if (_repository.Paths.Mode == LocalNotionMode.Online)
			return _repository.Paths.GetRemoteHostedBaseUrl().TrimEnd('/') + "/" + LocalNotionHelper.SanitizeSlug(targetSlug).TrimStart('/') + anchor;
		var target = _repository.CMSItems.FirstOrDefault(
			candidate => string.Equals(Tools.Url.StripAnchorTag(candidate.Slug ?? ""), targetSlug, StringComparison.OrdinalIgnoreCase)
		);
		if (!string.IsNullOrWhiteSpace(target?.RenderPath))
			return Path.GetRelativePath(_outputDirectory, Path.GetFullPath(target.RenderPath, _repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute)))
				.Replace('\\', '/') + anchor;
		return Resolve(source, slug);
	}

	// A time of the database as the renderer takes it, with a time that has no zone read as universal time and no time as not set.
	private static DateTimeOffset Timestamp(DateTime value)
		=> value == default ? DateTimeOffset.MinValue : new DateTimeOffset(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value);

	// The date of an article in a listing, which keeps the day that the database holds whatever its zone.
	private static DateTimeOffset ListingDate(DateTime value)
		=> value == default ? DateTimeOffset.MinValue : new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Unspecified), TimeSpan.Zero);
}
