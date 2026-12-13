// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

public class CMSContentNode {

	public string Slug { get; set; } = string.Empty;

	public CMSContentType Type {
		get {
			var rawContent = NonFramingContent.ToArray(); // filter out menus/footers
			if (rawContent.Length == 0 && !Children.Any())
				return CMSContentType.None;
			// The name of a database stands between a page and the rows of the database. A page at the same address keeps it.
			if (rawContent.Length == 0 && Database != null)
				return CMSContentType.Database;
			// A Section keeps its section renderer even before its siblings are downloaded.
			if (rawContent.Any() && rawContent.All(x => x.CMSProperties.PageType == CMSPageType.Section))
				return CMSContentType.SectionedPage;
			if (rawContent.Length == 1 && rawContent.Single().Type == LocalNotionResourceType.Page)
				return CMSContentType.Page;
			if (Children.Any() && Children.All(x => x.NonFramingContent.Any() && x.NonFramingContent.All(y => y.CMSProperties.PageType == CMSPageType.Gallery)))
				return CMSContentType.Gallery;
			// A branch that holds Library pages alone is a library, so one ordinary page in it leaves an article collection.
			if (IsLibraryBranch)
				return CMSContentType.Library;
			if (Children.Any())
				return CMSContentType.Book;
			return CMSContentType.None;
		}
	}

	/// <summary>Whether this node lists the pages beneath it, as an article collection or as a library.</summary>
	public bool IsListing => Type is CMSContentType.Book or CMSContentType.Library;
	
	public string Title {
		get {
			var titleOverride = TitleOverride;
			if (titleOverride != null)
				return titleOverride;

			var rawContent = NonFramingContent.ToArray(); // filter out menus/footers
			switch(Type) {
				case CMSContentType.None:
					return string.Empty;
				case CMSContentType.Page:
					return rawContent.FirstOrDefault()?.Title ?? "Untitled";
				case CMSContentType.SectionedPage:
					return rawContent.FirstOrDefault()?.CMSProperties.Categories.LastOrDefault() ?? rawContent.FirstOrDefault()?.Title ?? "Untitled";
				case CMSContentType.Gallery:
					return rawContent.FirstOrDefault()?.CMSProperties.Root ?? "Untitled";
				case CMSContentType.Book:
				case CMSContentType.Library:
					var firstChild = this.Visit(x => x.Children).FirstOrDefault(child => child.NonFramingContent.Any());
					if (firstChild != null) {
						var childCategories = firstChild.NonFramingContent.First().CMSProperties.Categories.ToArray();
						var stepsToRoot = this.Visit(x => x.Parent).Count() - 2;
						return stepsToRoot >= 0 && stepsToRoot < childCategories.Length ? childCategories[stepsToRoot] : "Untitled";
					}
					return "Untitled";
				case CMSContentType.Database:
					return Database.Title ?? "Untitled";
				case CMSContentType.File:
				default:
					throw new NotSupportedException(Type.ToString());
			}
		}
	}

	public string TitleOverride { get; set; } = null;

	public DateTime CreatedOn => Content.Any() ? Content.Min(x => x.CreatedOn) : DateTime.MinValue;

	public DateTime LastEditedOn => Content.Any() ? Content.Min(x => x.LastEditedOn) : DateTime.MinValue;

	public string Summary => Content.FirstOrDefault(x => !x.CMSProperties.Summary.IsNullOrWhiteSpace())?.CMSProperties.Summary ?? string.Empty;

	public int Sequence => Content.Min(x => x.Sequence) ?? int.MaxValue;

	public LocalNotionThumbnail Thumbnail => Content.FirstOrDefault(x => x.Thumbnail.Type != ThumbnailType.None)?.Thumbnail ?? LocalNotionThumbnail.None;

	public IEnumerable<string> Keywords => Content.SelectMany(x => x.Keywords).Distinct();

	//public IEnumerable<string> Tags => Content.SelectMany(x => x.CMSProperties.Tags).Distinct();

	public IEnumerable<string> Tags => Type switch {
		CMSContentType.Gallery => Children.SelectMany(x => x.Tags)
			.Concat(Content.SelectMany(x => x.CMSProperties.Tags))
			.Concat(Content.SelectMany(x => x.CMSProperties.Categories).Distinct()),
		_ => Content.SelectMany(x => x.CMSProperties.Tags).Distinct()
	};

	public IEnumerable<string> FeatureImageBlocks => Content.Where(x => !string.IsNullOrWhiteSpace(x.FeatureImageID)).Select(x => x.FeatureImageID);

	public CMSContentNode Root => this.Visit(x => x.Parent).Last();

	public CMSContentNode Parent { get; set; }

	/// <summary>
	/// Gets whether this node or any ancestor is tagged with @Private.
	/// Private nodes should never be exposed in sitemaps, feeds, or public listings.
	/// </summary>
	public bool IsPrivate =>
		Tags.Contains(Constants.TagPrivate) ||
		(Parent?.IsPrivate ?? false);

	/// <summary>
	/// Gets whether this node or any ancestor requires authentication.
	/// Authentication is inherited down the content hierarchy.
	/// </summary>
	public bool RequiresAuthentication =>
		!string.IsNullOrWhiteSpace(Authentication) ||
		(Parent?.RequiresAuthentication ?? false);

	/// <summary>
	/// Gets the authentication credentials for this node, combining with ancestors if needed.
	/// </summary>
	public string Authentication {
		get {
			var authValues = new List<string>();
			authValues.AddRange(Content.Select(x => x.CMSProperties?.Authentication));
			if (Parent != null)
				authValues.Add(Parent.Authentication);
			return LocalNotionHelper.CombineMultiPageAuthentication(authValues);
		}
	}

	public List<LocalNotionPage> Content { get; } = [];

	internal IEnumerable<LocalNotionPage> NonFramingContent => Content.Where(x => !CMSHelper.IsFramingContent(x.CMSProperties.PageType));

	/// <summary>Whether this node is a single page of a library.</summary>
	internal bool IsLibraryPage => Type == CMSContentType.Page && NonFramingContent.Single().CMSProperties.PageType == CMSPageType.Library;

	/// <summary>The database that a page of the website shows and whose rows are the pages beneath this node, or null for any other node.</summary>
	public LocalNotionDatabase Database { get; set; }

	/// <summary>The node that holds this one as a page holds what is inside it: the node above it, or the one above the database whose row it is.</summary>
	public CMSContentNode Holder => Parent?.Type == CMSContentType.Database ? Parent.Parent : Parent;

	/// <summary>
	/// Whether this node is a page that stands inside another page, as the native child page of a row does and as a row of a database that the
	/// page shows does.
	/// </summary>
	public bool IsInsidePage => Type == CMSContentType.Page && Holder?.Type == CMSContentType.Page;

	/// <summary>The pages directly inside this page: the pages that it holds, and the rows of the databases that it shows.</summary>
	public IEnumerable<CMSContentNode> DirectInsidePages
		=> Children.SelectMany(child => child.Type == CMSContentType.Database ? child.Children : [child]).Where(child => child.IsInsidePage);

	/// <summary>The pages that stand inside this page at every depth, each before the pages inside it.</summary>
	internal IEnumerable<CMSContentNode> InsidePages
		=> DirectInsidePages.SelectMany(child => child.InsidePages.Prepend(child));

	// Whether this node has no page of its own and every page in the nodes beneath it is a Library page. What a page contains belongs to that page.
	private bool IsLibraryBranch {
		get {
			if (NonFramingContent.Any())
				return false;
			var members = Children.Where(child => child.Type is not (CMSContentType.None or CMSContentType.Database)).ToArray();
			return members.Length > 0 && members.All(child => child.Type == CMSContentType.Library || child.IsLibraryPage);
		}
	}

	public List<CMSContentNode> Children { get; } = [];
	
	public LocalNotionPage Header {
		get {
			if (Tags.Contains(Constants.TagHideHeader))
				return default;

			if (Tags.Contains(Constants.TagUseParentHeader))
				return  Parent?.Header;

			return Content.FirstOrDefault(x => x.CMSProperties.PageType == CMSPageType.Header) ?? default;
		}
	}
		
	public LocalNotionPage NavBar => 
			!Tags.Contains(Constants.TagHideNavBar) ?
			Content.FirstOrDefault(x => x.CMSProperties.PageType == CMSPageType.NavBar) ?? Parent?.NavBar :
			default;

	public LocalNotionPage Footer => 
		!Tags.Contains(Constants.TagHideFooter) ?
			Content.FirstOrDefault(x => x.CMSProperties.PageType == CMSPageType.Footer) ?? Parent?.Footer :
			default;

	public LocalNotionPage Internal => 
		!Tags.Contains(Constants.TagHideInternal) ?
			Content.FirstOrDefault(x => x.CMSProperties.PageType == CMSPageType.Internal) ?? Parent?.Internal :
			default;

	public CMSContentNode GetLogicalContentRoot() {
		// Consider scenario:
		// /product/local-notion        <-- sectioned page (or normal page)
		// /product/local-notion/docs   <-- this is the logical content root 
		// /product/local-notion/docs/configuration <-- this a category
		// /product/local-notion/docs/configuration/setup-windows <-- this an article
		
		var result = this;
		foreach(var ancestor in this.Visit(x => x.Parent)) {
			// If a previous ancestor had content, it means it's a page/sectioned page/gallery page, thus we do not consider that 
			if (ancestor.NonFramingContent.Any()) {
				break;
			}
			result = ancestor;
		}

		return result;
	}

}
