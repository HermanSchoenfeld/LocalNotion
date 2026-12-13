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
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core;

// The library pages of the website: a page of a library inside the library's frame, the listing of a library or of one of its topics, and the
// library's hierarchy. They render with the cms_library theme.
public sealed partial class CmsRenderModelBuilder {

	/// <summary>
	/// Builds the whole hierarchy of a library as a fragment. The library's own page stores it in the file that every page of the library loads,
	/// so each page carries only the way to its own place and stays as it is when a page beside it changes.
	/// </summary>
	internal DocumentBlock BuildLibraryNavigation(CMSItem item) {
		ArgumentNullException.ThrowIfNull(item);

		// Only the library itself has the whole hierarchy. A topic is part of it.
		var content = _repository.CMSDatabase.GetContent(item.Slug);
		if (!CmsLibrary.TryFind(content, out var library) || !ReferenceEquals(library.Root, content))
			throw new InvalidOperationException($"CMS item '{item.Slug}' is not a library.");

		// A fragment has no frame and no page header around the hierarchy.
		var source = item.Parts.Select(_repository.Resources.GetPage).FirstOrDefault();
		return new DocumentBlock {
			Title = content.Title,
			Metadata = new() { SourceId = item.Slug, Type = "cms-library-navigation", ObjectType = "cms-library-navigation" },
			Themes = ["cms_library"],
			RenderFrame = false,
			ShowPageHeader = false,
			Children = [LibraryNavigation(library, null, source)]
		};
	}

	// The listing of a library or of one of its topics: the topic list beside the summaries of every page beneath it, in files of twenty.
	private DocumentBlock BuildLibraryListing(CMSItem item, int pageNumber, CmsArticleListing listing) {
		// Find the library and the pages that this file of the listing shows.
		var content = _repository.CMSDatabase.GetContent(item.Slug);
		if (!CmsLibrary.TryFind(content, out var library))
			throw new InvalidOperationException($"CMS item '{item.Slug}' is not inside a library.");
		listing ??= new CmsArticleListing(_repository, item);
		var articles = listing.Articles;
		var source = articles.SelectMany(node => node.Content).FirstOrDefault();

		// The library's own page has the header that the website gives it, so only a topic shows its way and its name.
		var topics = library.GetTopics(content).Length;
		var lead = Quantity(articles.Length, "article") + (topics > 0 ? " in " + Quantity(topics, "topic") : "");
		var header = ReferenceEquals(content, library.Root)
			? Template("library_header_root", new() { ["library_lead"] = lead })
			: Template("library_header", new() { ["library_heading"] = content.Title ?? "", ["library_lead"] = lead },
				new() { ["breadcrumb"] = LibraryBreadcrumb(library, content, source) });

		// The summaries and page links are the article theme's own component, so that the library's theme needs none of its files. The range line
		// and the page links read the listing's position from the block that contains them.
		var counts = ListingCounts(listing, pageNumber);
		var summaries = Template("articles_summaries", counts, new() {
			["summaries"] = Group(listing.GetPage(pageNumber).Select((node, index) => Summary(node, index % 2 == 1))),
			["pagination"] = Template("articles_pagination", counts, new() { ["links"] = Group(ListingPageLinks(item, listing, pageNumber, source)) })
		}) with { Themes = ["cms_articles"] };
		Sphere10.Framework.Web.VisualRenderer.TemplateBlock body = Template("library_listing", LibraryTokens(library, content, source), new() {
			["navigation"] = LibraryNavigation(library, content, source),
			["header"] = header,
			["summaries"] = summaries,
			["index"] = LibraryIndexReference(item, library)
		});
		return Shell(item, "cms_library", "cms-library", content.Title,
			articles.SelectMany(node => node.Content).ToArray(), [body]) with {
			Keywords = content.Keywords.ToArray(),
			Description = content.Summary
		};
	}

	// Puts the page of a library inside the library's frame: the topic list, "On this page" and previous and next around it. The frame takes the
	// page's place as the document, and the page keeps its own Themes inside it.
	private DocumentBlock BuildLibraryArticle(CMSItem item, DocumentBlock article, CmsLibrary library) {
		var node = _repository.CMSDatabase.GetContent(item.Slug);
		var source = node.Content.FirstOrDefault();
		Sphere10.Framework.Web.VisualRenderer.TemplateBlock body = Template("library_article", LibraryTokens(library, node, source), new() {
			["navigation"] = LibraryNavigation(library, node, source),
			["article"] = article with { RenderFrame = false },
			["index"] = LibraryIndexReference(item, library)
		});
		return article with {
			Themes = article.Themes.Select((theme, index) => index == 0 ? "cms_library" : theme).ToArray(),
			ShowPageHeader = false,
			Children = [body]
		};
	}

	// Whether the page of a website item belongs to a library, and to which. Only a Library row and the pages inside it can, so an ordinary
	// page never asks for the website's hierarchy.
	private bool TryFindLibrary(CMSItem item, out CmsLibrary library) {
		library = null;
		return IsOfLibraryRow(item) && _repository.CMSDatabase.TryGetContent(item.Slug, out var node) && node.Type == CMSContentType.Page &&
			CmsLibrary.TryFind(node, out library);
	}

	// Whether the page of a website item is a Library row or stands inside one, which the website's items tell without its hierarchy.
	private bool IsOfLibraryRow(CMSItem item) {
		var step = item;
		while (step is { ItemType: CMSItemType.Page, Parts.Length: 1 }) {
			// The row itself says that it is a Library page.
			var page = _repository.Resources.GetPage(step.Parts[0]);
			if (page.CMSProperties?.PageType == CMSPageType.Library)
				return true;

			// A page inside a page has that page one step up its address, and a row of a database that the page shows has it two steps up,
			// above the name of the database.
			var above = Tools.Url.CalculateBreadcrumbFromPath(step.Slug).Skip(CMSHelper.TryGetShownDatabase(_repository, page, out _, out _) ? 2 : 1).FirstOrDefault();
			if (above == null || !_repository.TryGetCMSItem(above, out step))
				return false;
		}
		return false;
	}

	// What the frame of every library page says about its library and its own place in it.
	private Dictionary<string, string> LibraryTokens(CmsLibrary library, CMSContentNode current, LocalNotionEditableResource source) => new() {
		["library_key"] = library.Key,
		["library_current"] = LocalNotionHelper.SanitizeSlug(current.Slug),
		["library_url"] = ResolveCmsUrl(source, library.Root.Slug),
		["library_title"] = library.Root.Title ?? ""
	};

	// The topic list of a library. Without a place it is the whole hierarchy, which the library's index file holds. With one it is the way from
	// the library down to that place. A topic's own listing adds what the topic holds, and a page adds the pages inside it. All of that changes
	// only when that page is rendered anyway.
	private Sphere10.Framework.Web.VisualRenderer.TemplateBlock LibraryNavigation(CmsLibrary library, CMSContentNode current, LocalNotionEditableResource source) {
		var trail = current == null ? [] : library.GetTrail(current);
		return Template("library_navigation", new() {
			["slug"] = library.Key,
			["url"] = ResolveCmsUrl(source, library.Root.Slug),
			["title"] = library.Root.Title ?? "",
			["current"] = ReferenceEquals(current, library.Root) ? "page" : "false"
		}, new() { ["entries"] = Group(Entries(library.Root, 1)) });

		// What the library or one of its topics holds, as far as this document lists it.
		IEnumerable<VisualNode> Entries(CMSContentNode topic, int depth) {
			if (depth > 128)
				throw new InvalidOperationException("Excessive depth in CMS library hierarchy.");

			// A topic's own pages come before its topics, which is also the order of previous and next.
			var everything = current == null || ReferenceEquals(topic, current);
			foreach (var page in library.GetPages(topic).Where(page => everything || trail.Contains(page)))
				yield return Entry(page, depth + 1);

			// The topics on the way to the place are open. A count is shown where it cannot go stale: in the index and beneath a listing's own topic.
			foreach (var child in library.GetTopics(topic).Where(child => everything || trail.Contains(child))) {
				var onTrail = trail.Contains(child);
				var isCurrent = ReferenceEquals(child, current);
				yield return Template("library_topic", new() {
					["slug"] = LocalNotionHelper.SanitizeSlug(child.Slug),
					["url"] = ResolveCmsUrl(source, child.Slug),
					["title"] = child.Title ?? "",
					["count"] = everything || isCurrent ? library.CountPages(child).ToString(CultureInfo.InvariantCulture) : "",
					["state"] = (onTrail ? " ln-library-open ln-library-on-path" : "") + (isCurrent ? " ln-library-current" : ""),
					["expanded"] = onTrail ? "true" : "false",
					["current"] = isCurrent ? "page" : "false"
				}, new() { ["children"] = Group(current == null || onTrail ? Entries(child, depth + 1) : []) });
			}
		}

		// One page of the library. A page that holds pages opens as a topic does, and takes its place in the order of previous and next before them.
		VisualNode Entry(CMSContentNode page, int depth) {
			if (depth > 128)
				throw new InvalidOperationException("Excessive depth in CMS library hierarchy.");

			// Most pages hold none and are a plain entry.
			var isCurrent = ReferenceEquals(page, current);
			var tokens = new Dictionary<string, string> {
				["slug"] = LocalNotionHelper.SanitizeSlug(page.Slug),
				["url"] = ResolveCmsUrl(page.Content.FirstOrDefault(), page.Slug),
				["title"] = page.Title ?? "",
				["current"] = isCurrent ? "page" : "false"
			};
			var inside = InsidePages(library, page);
			if (inside.Length == 0)
				return Template("library_entry", tokens);

			// The page's own document lists every page inside it, and a page inside it lists the way to itself.
			var onTrail = trail.Contains(page);
			tokens["state"] = (onTrail ? " ln-library-open ln-library-on-path" : "") + (isCurrent ? " ln-library-current" : "");
			tokens["expanded"] = onTrail ? "true" : "false";
			return Template("library_book", tokens, new() {
				["children"] = Group(inside.Where(child => current == null || isCurrent || trail.Contains(child)).Select(child => Entry(child, depth + 1)))
			});
		}
	}

	// The pages directly inside a page of the library, in the order in which that page shows them. A page that it does not show follows them in the
	// order of the website's hierarchy.
	private CMSContentNode[] InsidePages(CmsLibrary library, CMSContentNode page) {
		// Most pages hold none, and one page needs no order.
		var inside = library.GetInsidePages(page);
		if (inside.Length < 2 || !_sources.Graphs.TryGet(page.NonFramingContent.Single().ID, out var graph))
			return inside;

		// The page's own blocks name the pages inside it from top to bottom.
		var shown = EnumerateInternalNodes(graph).Select(node => node.ObjectID).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
		return inside.OrderBy(Position).ToArray();

		// Where the page shows one of the pages inside it, or the end when it does not.
		int Position(CMSContentNode child) {
			var position = shown.FindIndex(id => string.Equals(id, child.NonFramingContent.Single().ID, StringComparison.OrdinalIgnoreCase));
			return position < 0 ? int.MaxValue : position;
		}
	}

	// The way from the library down to one of its topics, as the breadcrumb of a page draws the way to the page.
	private Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock LibraryBreadcrumb(
		CmsLibrary library, CMSContentNode topic, LocalNotionEditableResource source
	) => new() {
		Items = library.GetTrail(topic).Select(step => new BreadcrumbItem {
			IsCurrent = ReferenceEquals(step, topic),
			Reference = new Sphere10.Framework.Web.VisualRenderer.Reference { Label = step.Title ?? "", Url = ResolveCmsUrl(source, step.Slug) }
		}).ToArray(),
		PlainTextOverride = string.Empty
	};

	// The reference to the file that holds the library's whole hierarchy. A page asks for it only when its own visitors may have it, because a
	// public page would otherwise ask them for the library's password.
	private VisualNode LibraryIndexReference(CMSItem item, CmsLibrary library) {
		// A library that has never been rendered has no index yet.
		if (!_repository.TryGetCMSItem(library.Root.Slug, out var owner) || string.IsNullOrWhiteSpace(owner.LibraryIndexPath))
			return new GroupBlock();

		// The index lists every page of the library, so it asks for what the library's own page asks for.
		var protection = LocalNotionHelper.NormalizeAuthentication(owner.Auth);
		if (!string.IsNullOrWhiteSpace(protection) && protection != LocalNotionHelper.NormalizeAuthentication(item.Auth))
			return new GroupBlock();

		// A hosted page names the file at the website, and an offline page names it beside itself.
		var url = _repository.Paths.Mode == LocalNotionMode.Online
			? _repository.Paths.GetRemoteHostedBaseUrl().TrimEnd('/') + "/" + owner.LibraryIndexPath.TrimStart('/')
			: Path.GetRelativePath(_outputDirectory, Path.GetFullPath(owner.LibraryIndexPath, _repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute)))
				.Replace('\\', '/');
		return Template("library_index", new() { ["url"] = url });
	}

	// A count with its noun, as the lead of a listing words it.
	private static string Quantity(int count, string noun) => count.ToString("N0", CultureInfo.InvariantCulture) + " " + noun + (count == 1 ? "" : "s");
}
