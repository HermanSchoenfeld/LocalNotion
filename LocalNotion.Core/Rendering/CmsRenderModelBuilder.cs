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
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>Prepares CMS content and framing before the independent renderer is invoked.</summary>
public sealed partial class CmsRenderModelBuilder {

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

	/// <summary>Builds the document that the renderer draws for a page of the website.</summary>
	/// <param name="pageNumber">The file of a listing to build. Any other page has only the first.</param>
	public DocumentBlock Build(CMSItem item, int pageNumber = 1) => Build(item, pageNumber, null);

	/// <summary>
	/// Builds the document that the renderer draws for a page of the website. A listing that the caller has already read is used as it is, and one that
	/// is not given is read when the item needs it.
	/// </summary>
	internal DocumentBlock Build(CMSItem item, int pageNumber, CmsArticleListing listing) {
		// Only a listing has more than one file.
		ArgumentNullException.ThrowIfNull(item);
		if (pageNumber < 1 || (!item.IsListing && pageNumber != 1))
			throw new ArgumentOutOfRangeException(nameof(pageNumber));

		// The forms of the item's content and framing post to the forms service that the Internal page names.
		var tokens = ReadSiteTokens(item);
		_pages.FormEndpoint = tokens["forms_endpoint"];
		_pages.FormSiteKey = tokens["forms_site_key"];

		// The type of the item decides what its content is built from.
		DocumentBlock document = item.ItemType switch {
			CMSItemType.Page when item.Parts.Length == 1 => BuildPart(item.Parts[0], CMSPageType.Page),
			CMSItemType.Page => throw new InvalidOperationException("Page-based CMS items must have exactly one part."),
			CMSItemType.SectionedPage => BuildSections(item),
			CMSItemType.CategoryPage or CMSItemType.LibraryPage => BuildListing(item, pageNumber, listing),
			CMSItemType.GalleryPage => BuildGallery(item),
			_ => throw new NotSupportedException($"Unsupported CMS item type '{item.ItemType}'.")
		};

		// Empty parts remain empty without loading inherited framing.
		if (document.Themes.Contains("empty", StringComparer.OrdinalIgnoreCase))
			return document with { RenderFrame = false, ShowPageHeader = false, Children = [] };

		// A page that a listing holds is an article and gets the navigation of one. Every page gets the framing of the site.
		if (item.ItemType == CMSItemType.Page && _repository.CMSItems.Any(listingItem =>
			listingItem.IsListing && listingItem.Parts.Contains(item.Parts[0], StringComparer.OrdinalIgnoreCase)))
			document = AddArticleNavigation(item, document);
		var slots = BuildSlots(item);

		// Standalone native child pages can opt into modifiers without inheriting section layout themes.
		if (item.ItemType == CMSItemType.Page) {
			var page = _repository.Resources.GetPage(item.Parts[0]);
			if (StandsInsidePage(page)) {
				var commonThemes = tokens.TryGetValue("embedded_page_themes", out var common) ? common : null;
				var pageThemes = Guid.TryParse(page.ID, out var pageID) && tokens.TryGetValue($"embedded_page_themes:{pageID:D}", out var scoped) ? scoped : null;
				if (commonThemes != null || pageThemes != null)
					document = document with { Themes = document.Themes
						.Concat(new[] { commonThemes, pageThemes }.Where(value => value != null)
							.SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
						.Distinct(StringComparer.Ordinal).ToArray() };
			}
		}

		// Empty parts remain empty, including framing, as with the existing empty theme.
		if (document.Themes.Contains("empty", StringComparer.OrdinalIgnoreCase))
			return document with { RenderFrame = false, ShowPageHeader = false, Children = [] };

		// A page of a library stands inside the library's frame.
		if (item.ItemType == CMSItemType.Page && TryFindLibrary(item, out var library))
			document = BuildLibraryArticle(item, document, library);
		return document with { Tokens = tokens, Slots = slots, Author = string.IsNullOrWhiteSpace(item.Author) ? "Local Notion" : item.Author };
	}

	// Gives an article the breadcrumb and the table of contents that its author left out.
	private DocumentBlock AddArticleNavigation(CMSItem item, DocumentBlock document) {
		// A breadcrumb is added unless the article has one. A table of contents is added when the article has none and has a heading of the first
		// three levels with text.
		var nodes = document.Children.SelectMany(Descendants).ToArray();
		var navigation = new List<VisualNode>();
		if (!nodes.OfType<Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock>().Any())
			navigation.Add(_pages.BuildBreadcrumb(item.Parts[0], _outputDirectory));
		if (!nodes.OfType<Sphere10.Framework.Web.VisualRenderer.TableOfContentsBlock>().Any() && nodes.OfType<HeadingBlock>().Any(heading =>
			heading.Level is >= 1 and <= 3 && heading.Text.Any(inline => !string.IsNullOrWhiteSpace(inline switch {
				TextInline text => text.Text,
				EquationInline equation => equation.Expression,
				_ => inline.PlainTextOverride
			}))))
			navigation.Add(new Sphere10.Framework.Web.VisualRenderer.TableOfContentsBlock { PlainTextOverride = "Table of Contents" + Environment.NewLine });

		// A generated TOC follows the authored breadcrumb's owner without moving native content.
		if (navigation.Count == 1 && navigation[0] is Sphere10.Framework.Web.VisualRenderer.TableOfContentsBlock) {
			var breadcrumbIndex = Array.FindIndex(document.Children, child => Descendants(child).OfType<Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock>().Any());
			return document with {
				Children = document.Children.Take(breadcrumbIndex + 1).Concat(navigation).Concat(document.Children.Skip(breadcrumbIndex + 1)).ToArray()
			};
		}
		return navigation.Count == 0 ? document : document with { Children = navigation.Concat(document.Children).ToArray() };

		// A node and everything beneath it that belongs to the same document.
		IEnumerable<VisualNode> Descendants(VisualNode node) {
			// Embedded documents have their own navigation and heading scope.
			if (node is DocumentBlock)
				yield break;
			yield return node;
			var children = node switch {
				ContainerVisual container => container.Children,
				Sphere10.Framework.Web.VisualRenderer.ColumnListBlock columns => columns.Columns.Cast<VisualNode>().ToArray(),
				_ => Array.Empty<VisualNode>()
			};
			foreach (var child in children.SelectMany(Descendants))
				yield return child;
		}
	}

	// The document of a page that is made of sections, which are the parts of the item in their order.
	private DocumentBlock BuildSections(CMSItem item) {
		// The page is titled by the last category of its first section, or by the title of that section.
		var pages = item.Parts.Select(_repository.Resources.GetPage).ToArray();
		var first = pages.FirstOrDefault();
		var title = first?.CMSProperties?.Categories.LastOrDefault() ?? first?.Title ?? Constants.DefaultResourceTitle;
		return Shell(item, "cms", "cms-sectioned-page", title, pages,
			pages.Select(page => (VisualNode)BuildPart(page.ID, CMSPageType.Section)).ToArray());
	}

	// A listing is drawn as what its branch is now, which is a library when every page beneath it is a Library page and an article collection
	// otherwise. The stored item keeps its type until a page beneath it changes, which the removal of the last ordinary page does not do.
	private DocumentBlock BuildListing(CMSItem item, int pageNumber, CmsArticleListing listing)
		=> _repository.CMSDatabase.TryGetContent(item.Slug, out var content) && content.Type == CMSContentType.Library
			? BuildLibraryListing(item, pageNumber, listing)
			: BuildArticles(item, pageNumber, listing);

	// The document of one file of an article listing, which shows the categories of the site beside the summaries of its articles.
	private DocumentBlock BuildArticles(CMSItem item, int pageNumber, CmsArticleListing listing) {
		// The listing supplies the articles of this file, and the logical root of the content supplies the categories.
		var content = _repository.CMSDatabase.GetContent(item.Slug);
		listing ??= new CmsArticleListing(_repository, item);
		var articles = listing.Articles;
		var pageArticles = listing.GetPage(pageNumber);
		var root = content.GetLogicalContentRoot();
		var source = articles.SelectMany(node => node.Content).FirstOrDefault();
		var all = new CMSContentNode { Slug = root.Slug, TitleOverride = root.Title.ToUpperInvariant() };
		var counts = ListingCounts(listing, pageNumber);
		Sphere10.Framework.Web.VisualRenderer.TemplateBlock body = Template("articles", counts, new() {
			["category_root"] = Category(all, 1, new HashSet<CMSContentNode>()),
			["categories"] = Group(root.Children.Where(node => node.IsListing)
				.Select(node => Category(node, 1, new HashSet<CMSContentNode>()))),
			["summaries"] = Group(pageArticles.Select((node, index) => Summary(node, index % 2 == 1))),
			["pagination"] = Template("articles_pagination", counts, new() { ["links"] = Group(ListingPageLinks(item, listing, pageNumber, source)) })
		});
		return Shell(item, "cms_articles", "cms-articles", content.Title,
			articles.SelectMany(node => node.Content).ToArray(), [body]) with {
			Keywords = content.Keywords.ToArray(),
			Description = content.Summary
		};

		// One category of the listing's hierarchy, with the categories beneath it.
		VisualNode Category(CMSContentNode node, int indent, HashSet<CMSContentNode> ancestry) {
			if (indent > 128 || !ancestry.Add(node))
				throw new InvalidOperationException("Cycle or excessive depth in CMS category hierarchy.");
			try {
				return Template(node.Slug.Equals(content.Slug, StringComparison.OrdinalIgnoreCase) ? "articles_category_active" : "articles_category",
					new() {
						["indent_level"] = indent.ToString(CultureInfo.InvariantCulture),
						// Existing theme overrides prepend '/' to the slug, and resolved destinations use the separate url token.
						["slug"] = LocalNotionHelper.SanitizeSlug(node.Slug),
						["url"] = ResolveCmsUrl(source, node.Slug),
						["title"] = node.Title
					},
					new() { ["children"] = Group(node.Children.Where(child => child.IsListing).Select(child => Category(child, indent + 1, ancestry))) });
			} finally { ancestry.Remove(node); }
		}
	}

	// The position of one file of a listing, which its range line and its page links show.
	private static Dictionary<string, string> ListingCounts(CmsArticleListing listing, int pageNumber) => new() {
		["range_start"] = (listing.Articles.Length == 0 ? 0 : (pageNumber - 1) * CmsArticleListing.PageSize + 1).ToString(CultureInfo.InvariantCulture),
		["range_end"] = Math.Min(pageNumber * CmsArticleListing.PageSize, listing.Articles.Length).ToString(CultureInfo.InvariantCulture),
		["total_count"] = listing.Articles.Length.ToString(CultureInfo.InvariantCulture),
		["page_number"] = pageNumber.ToString(CultureInfo.InvariantCulture),
		["page_count"] = listing.PageCount.ToString(CultureInfo.InvariantCulture)
	};

	// The links to the other files of a listing, bounded for a large one.
	private IEnumerable<VisualNode> ListingPageLinks(CMSItem item, CmsArticleListing listing, int pageNumber, LocalNotionEditableResource source) {
		// A listing of one file has no links, and its first file has no link back.
		if (listing.PageCount == 1)
			yield break;
		if (pageNumber > 1)
			yield return PageLink(pageNumber - 1, "Previous");

		// Keep the control bounded even for large publications, with the first and last page always reachable.
		var previous = 0;
		foreach (var number in Enumerable.Range(Math.Max(1, pageNumber - 2), Math.Min(listing.PageCount, pageNumber + 2) - Math.Max(1, pageNumber - 2) + 1)
			.Prepend(1).Append(listing.PageCount).Distinct()) {
			if (previous != 0 && number > previous + 1)
				yield return Template("articles_page_gap");
			yield return number == pageNumber
				? Template("articles_page_active", new() { ["label"] = number.ToString(CultureInfo.InvariantCulture) })
				: PageLink(number, number.ToString(CultureInfo.InvariantCulture));
			previous = number;
		}
		if (pageNumber < listing.PageCount)
			yield return PageLink(pageNumber + 1, "Next");

		// The link to one file of the listing. Online the files share the address of the listing and differ by a query, and for viewing from disk
		// each file has the path that was reserved for it.
		VisualNode PageLink(int number, string label) {
			string url;
			if (_repository.Paths.Mode == LocalNotionMode.Online) {
				url = ResolveCmsUrl(source, item.Slug);
				if (number > 1)
					url += "?page=" + number.ToString(CultureInfo.InvariantCulture);
			} else {
				if (item.ListingRenderPaths == null || item.ListingRenderPaths.Length != listing.PageCount)
					throw new InvalidOperationException("Offline article listing paths must be reserved before projection.");
				url = Path.GetRelativePath(_outputDirectory, Path.GetFullPath(item.ListingRenderPaths[number - 1],
					_repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute))).Replace('\\', '/');
			}
			return Template("articles_page_link", new() { ["url"] = url, ["label"] = label });
		}
	}

	// One article of a listing: its title, date, feature and summary, as one link to the article.
	private VisualNode Summary(CMSContentNode node, bool alternate) {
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
		VisualNode thumbnailNode = thumbnail.Type switch {
			ThumbnailType.Emoji => Template("articles_summary_thumbnail_emoji", new() { ["emoji"] = thumbnail.Data }),
			ThumbnailType.Image => Template("articles_summary_thumbnail_image", new() { ["url"] = thumbnailUrl }),
			_ => new GroupBlock()
		};
		var feature = Template("articles_summary_feature", new() { ["url"] = CssUrl(image) }, new() { ["thumbnail"] = thumbnailNode });

		// Only the cover-fit modifier belongs on the feature. Page layout Themes must not enter the collection.
		if (primary?.CMSProperties?.Themes?.Contains("header_cover_contain", StringComparer.Ordinal) == true)
			feature = feature with { Themes = ["cms_articles", "header_cover_contain"] };
		return Template(alternate ? "articles_summary_alt" : "articles_summary", new() {
			["title"] = node.Title ?? "",
			["created_on"] = node.CreatedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			["created_on_formatted"] = node.CreatedOn.ToString("D"),
			["summary"] = node.Summary ?? "",
			["slug"] = LocalNotionHelper.SanitizeSlug(node.Slug),
			["url"] = ResolveCmsUrl(primary, node.Slug)
		}, new() {
			["feature"] = feature
		});
	}

	// The document of a gallery, which shows a card for every public page beneath it and a badge for every category of those pages.
	private DocumentBlock BuildGallery(CMSItem item) {
		// The gallery is titled by the root of its first page, and the identifier made from that title prefixes the names of its badges.
		var content = _repository.CMSDatabase.GetContent(item.Slug);
		var pages = content.Children.SelectMany(node => node.Content).Where(CMSHelper.IsPublicContent).ToArray();
		var title = pages.FirstOrDefault()?.CMSProperties?.Root ?? pages.FirstOrDefault()?.Title ?? Constants.DefaultResourceTitle;
		var galleryId = Tools.Text.ToCasing(TextCasing.KebabCase, title, FirstCharacterPolicy.HtmlDomObj);
		Sphere10.Framework.Web.VisualRenderer.TemplateBlock body = Template("gallery", new() { ["gallery_id"] = galleryId }, new() {
			["badges"] = Group(pages.SelectMany(Badges).DistinctBy(badge => badge.Name).Select(badge => Template("gallery_badge", new() {
				["gallery_id"] = galleryId,
				["badge_name"] = badge.Name,
				["badge_title"] = badge.Title
			}))),
			["cards"] = Group(pages.Select(Card))
		});
		return Shell(item, "cms_gallery", "cms-gallery", title, pages, [body]);

		// The badges of a page, one for each category that it has.
		IEnumerable<(string Title, string Name)> Badges(LocalNotionPage page) {
			var properties = page.CMSProperties;
			if (properties == null)
				yield break;
			foreach (var category in new[] { properties.Category1, properties.Category2, properties.Category3, properties.Category4, properties.Category5 })
				if (!string.IsNullOrWhiteSpace(category))
					yield return (category, galleryId + "-" + Tools.Text.ToCasing(TextCasing.KebabCase, category, FirstCharacterPolicy.HtmlDomObj));
		}

		// The card of a page, which links the page, names its badges and shows its feature as the cover.
		VisualNode Card(LocalNotionPage page) {
			var image = Feature(page);
			return Template("gallery_card", new() {
				["gallery_id"] = galleryId,
				["badges"] = string.Join(" ", Badges(page).Select(badge => badge.Name)),
				["url"] = ResolveCmsUrl(page, page.CMSProperties?.CustomSlug ?? (page.TryGetRender(RenderType.HTML, out var render) ? render.Slug : "/")),
				["title"] = page.Title ?? "",
				["summary"] = page.CMSProperties?.Summary ?? ""
			}, new() {
				["cover"] = string.IsNullOrEmpty(image) ? new GroupBlock() : Template("gallery_card_cover", new() { ["title"] = page.Title ?? "", ["url"] = image })
			});
		}
	}

	// The document of a page that the website composes from several pages of the database, which carries their combined keywords, dates and identifiers.
	private DocumentBlock Shell(CMSItem item, string theme, string type, string title, LocalNotionPage[] pages, VisualNode[] children) => new() {
		Title = title ?? Constants.DefaultResourceTitle,
		Description = item.Description ?? "",
		Author = string.IsNullOrWhiteSpace(item.Author) ? "Local Notion" : item.Author,
		Keywords = LocalNotionHelper.CombineMultiPageKeyWords(pages.Select(page => page.Keywords ?? [])).ToArray(),
		CreatedTime = pages.Length == 0 ? null : Timestamp(pages.Min(page => page.CreatedOn)),
		UpdatedTime = pages.Length == 0 ? null : Timestamp(pages.Min(page => page.LastEditedOn)),
		Metadata = new() { SourceId = string.Join(", ", pages.Select(page => page.ID)), Type = type, ObjectType = type },
		Themes = [theme],
		ShowPageHeader = false,
		Children = children
	};

	// Whether a page stands inside another page: as its native child page, or as a row of a database that a page of the website shows.
	private bool StandsInsidePage(LocalNotionPage page)
		=> page.ParentResourceID != null && _repository.Resources.TryGet(page.ParentResourceID, out var parent) && parent.Type == LocalNotionResourceType.Page ||
			CMSHelper.TryGetShownDatabase(_repository, page, out _, out _);

	// The document of one page of the database in the role that it plays on the website.
	private DocumentBlock BuildPart(string pageId, CMSPageType type) {
		// The role decides whether the part is a fragment and which theme it starts with. A page that lies inside another page also takes the themes
		// of the pages above it, and the theme "empty" leaves the part without content.
		var page = _repository.Resources.GetPage(pageId);
		var (fragment, theme) = type switch {
			CMSPageType.Header => (true, "cms_header"),
			CMSPageType.NavBar => (true, "cms_navbar"),
			CMSPageType.Page => (false, "cms"),
			CMSPageType.Section => (true, "cms_section"),
			CMSPageType.Gallery => (false, "cms_gallery"),
			CMSPageType.Footer => (true, "cms_footer"),
			_ => throw new NotSupportedException($"Unsupported CMS part '{type}'.")
		};
		var themes = new[] { theme }.Union(page.CMSProperties?.Themes ?? []).ToList();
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
		if (themes.Contains("empty", StringComparer.OrdinalIgnoreCase))
			return new DocumentBlock { RenderFrame = false, ShowPageHeader = false, Themes = themes.ToArray() };
		return _pages.Build(page.ID, _outputDirectory) with { RenderFrame = !fragment, Themes = themes.ToArray() };
	}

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

	// The slots that frame a page of the website, which are the header, the menu and the footer that the item names.
	private IReadOnlyDictionary<string, VisualNode> BuildSlots(CMSItem item) {
		var slots = new Dictionary<string, VisualNode>();
		if (!string.IsNullOrWhiteSpace(item.HeaderID))
			slots["page_header"] = BuildPart(item.HeaderID, CMSPageType.Header);
		if (!string.IsNullOrWhiteSpace(item.MenuID))
			slots["page_navbar"] = BuildPart(item.MenuID, CMSPageType.NavBar);
		if (!string.IsNullOrWhiteSpace(item.FooterID))
			slots["page_footer"] = BuildPart(item.FooterID, CMSPageType.Footer);
		return slots;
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

	private static DateTimeOffset? Timestamp(DateTime value)
		=> value == default ? null : new DateTimeOffset(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value);

	// This value is embedded in a quoted CSS url() before the enclosing HTML attribute is encoded.
	private static string CssUrl(string urlValue) => (urlValue ?? "").Replace("'", "%27").Replace("\\", "%5C")
		.Replace("\r", "%0D").Replace("\n", "%0A").Replace("\f", "%0C");

	// Several nodes as the one node that a slot takes.
	private static GroupBlock Group(IEnumerable<VisualNode> nodes) => new() { Children = nodes.ToArray() };

	// A block that the template of that name draws, with the values of its tokens encoded for HTML.
	private static Sphere10.Framework.Web.VisualRenderer.TemplateBlock Template(
		string name, Dictionary<string, string> tokens = null, Dictionary<string, VisualNode> slots = null
	) => new() {
		Template = name,
		Tokens = (tokens ?? new()).ToDictionary(token => token.Key, token => WebUtility.HtmlEncode(token.Value ?? "")),
		Slots = slots ?? new()
	};
}
