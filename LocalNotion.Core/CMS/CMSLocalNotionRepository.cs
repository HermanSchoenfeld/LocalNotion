// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;


namespace LocalNotion.Core;

public class CMSLocalNotionRepository : LocalNotionRepository, ICmsLocalNotionRepository {

	private readonly IFuture<CMSDatabase> _cmsDatabase;
	private CMSProperties _preUpdateCmsProperties;
	// Addresses of routable CMS pages removed in this session; a re-added page at another address keeps the old one as a redirect.
	private readonly Dictionary<string, string> _retiredPageAddresses = new(StringComparer.Ordinal);

	public CMSLocalNotionRepository(string registryFile, ILogger logger = null) 
		: base(registryFile, logger) {
		_cmsDatabase = Tools.Values.Future.LazyLoad( () =>  new CMSDatabase(this));
	}
	
	public CMSDatabase CMSDatabase => _cmsDatabase.Value;

	// An unregistered repository keeps its website pages as they are.
	private bool IsWebsite => CMSDatabaseID is not null;
	
	#region CMS Items

	public bool ContainsCmsItem(string slug) {
		CheckLoaded();
		return Registry.CMSItemsBySlug.ContainsKey(slug);
	}

	public bool TryGetCMSItem(string slug, out CMSItem cmsItem) {
		CheckLoaded();
		return Registry.CMSItemsBySlug.TryGetValue(slug, out cmsItem);
	}
	
	public void AddCMSItem(CMSItem cmsItem) {
		CheckLoaded();
		Registry.CMSItemsBySlug.Add(cmsItem.Slug, cmsItem);
		RemoveRedirect(cmsItem.Slug);
	}

	public void UpdateCMSItem(CMSItem cmsItem) {
		CheckLoaded();
		Guard.Ensure(Registry.CMSItemsBySlug.ContainsKey(cmsItem.Slug), $"CMS Item '{cmsItem.Slug}' does not exist");
		Registry.CMSItemsBySlug[cmsItem.Slug] = cmsItem;
		RemoveRedirect(cmsItem.Slug);
		RequiresSave = true;
	}

	public void AddOrUpdateCMSItem(CMSItem cmsItem) {
		CheckLoaded();
		Registry.CMSItemsBySlug[cmsItem.Slug] = cmsItem;
		RemoveRedirect(cmsItem.Slug);
		RequiresSave = true;
	}

	public void RemoveCmsItem(string slug) {
		CheckLoaded();
		DeleteCMSRenders(this.GetCMSItem(slug));
		Registry.CMSItemsBySlug.Remove(slug);
		RequiresSave = true;
	}


	#endregion


	#region Repository Handlers

	protected override void OnLoaded() {
		base.OnLoaded();
		// The framing that a page names is worked out again on opening, since a page that was hidden earlier, or whose publication is now due,
		// changes it without an edit that a pull would see.
		if (IsWebsite && RecalculateAllFraming())
			RequiresSave = true;
	}

	protected sealed override void OnResourceAdded(LocalNotionResource resource) {
		base.OnResourceAdded(resource);
		if (IsWebsite && resource is LocalNotionPage { CMSProperties: not null } page) {
			switch (page.CMSProperties.PageType) {
				case CMSPageType.Header:
				case CMSPageType.NavBar:
				case CMSPageType.Footer:
				case CMSPageType.Internal:
					RecalculateAllFraming();
					break;
				case CMSPageType.Page:
					OnAddedPage(page);
					break;
				case CMSPageType.Section:
					OnAddedSectionPage(page);
					break;
				case CMSPageType.Gallery:
					OnAddedGalleryPage(page);
					break;
				case CMSPageType.Library:
					OnAddedLibraryPage(page);
					break;
				default:
					throw new InvalidOperationException($"Unknown CMS Page Type '{page.CMSProperties.PageType}'");
			}
			if (_retiredPageAddresses.Remove(page.ID, out var previous))
				RedirectMovedPage(page, previous);
		}
	}

	protected sealed override void OnResourceRemoved(LocalNotionResource resource) {
		base.OnResourceRemoved(resource);
		if (IsWebsite && resource is LocalNotionPage { CMSProperties: not null } page) {
			if (page.CMSProperties.PageType is CMSPageType.Page or CMSPageType.Section or CMSPageType.Gallery or CMSPageType.Library &&
				!string.IsNullOrWhiteSpace(page.CMSProperties.CustomSlug))
				_retiredPageAddresses[page.ID] = page.CMSProperties.CustomSlug;
			switch (page.CMSProperties.PageType) {
				case CMSPageType.Header:
				case CMSPageType.NavBar:
				case CMSPageType.Footer:
				case CMSPageType.Internal:
					RecalculateAllFraming();
					break;
				case CMSPageType.Page:
					OnRemovedPage(page, page.CMSProperties);
					break;
				case CMSPageType.Section:
					OnRemovedSectionPage(page, page.CMSProperties);
					break;
				case CMSPageType.Gallery:
					OnRemovedGalleryPage(page, page.CMSProperties);
					break;
				case CMSPageType.Library:
					OnRemovedLibraryPage(page, page.CMSProperties);
					break;
				default:
					throw new InvalidOperationException($"Unknown CMS Page Type '{page.CMSProperties.PageType}'");
			}
		}
	}

	protected override void OnResourceUpdating(string resourceID) {
		base.OnResourceUpdating(resourceID);
		_preUpdateCmsProperties = (this.Resources.Get(resourceID) as LocalNotionEditableResource)?.CMSProperties;
	}

	protected sealed override void OnResourceUpdated(LocalNotionResource resource) {
		base.OnResourceUpdated(resource);
		var previous = _preUpdateCmsProperties;
		_preUpdateCmsProperties = null;
		if (!IsWebsite || resource is not LocalNotionPage page)
			return;

		// Retire only the old CMS membership before applying a changed role or address.
		var membershipChanged = previous != null && (page.CMSProperties == null ||
			previous.PageType != page.CMSProperties.PageType || previous.CustomSlug != page.CMSProperties.CustomSlug);
		if (membershipChanged)
			OnResourceRemoved(new LocalNotionPage { ID = page.ID, Title = page.Title, CMSProperties = previous });
		if (page.CMSProperties == null)
			return;
		if (previous == null || membershipChanged) {
			OnResourceAdded(page);
			return;
		}

		switch (page.CMSProperties.PageType) {
			case CMSPageType.Header:
			case CMSPageType.NavBar:
			case CMSPageType.Footer:
			case CMSPageType.Internal:
				// A change of status can take the page off the website, or put it back, so the pages that it frames are worked out again.
				MarkAnyCmsItemWhichReferencesPageAsDirty(page);
				RecalculateAllFraming();
				break;
			case CMSPageType.Page:
				OnUpdatedPage(page);
				break;
			case CMSPageType.Section:
				OnUpdatedSectionPage(page);
				break;
			case CMSPageType.Gallery:
				OnUpdatedGalleryPage(page);
				break;
			case CMSPageType.Library:
				OnUpdatedLibraryPage(page);
				break;
			default:
				throw new InvalidOperationException($"Unknown CMS Page Type '{page.CMSProperties.PageType}'");
		}
	}

	#endregion

	#region Page Logic

	protected virtual void OnAddedPage(LocalNotionPage page) {
		Guard.Ensure(page.CMSProperties.PageType == CMSPageType.Page, $"Not a {CMSPageType.Page}");

		// Create/update page render
		TouchSingularCmsItem(page);

		// Update any Categories pages which contain this page
		var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(page.CMSProperties.CustomSlug);
		breadCrumb = breadCrumb.Skip(1);   // skip head since: /category1/category2/article-name -> /category1/category2, /category1
		foreach (var url in breadCrumb)
			TouchContainerCmsItem(url);
		
	}

	protected virtual void OnUpdatedPage(LocalNotionPage page) {
		Guard.Ensure(page.CMSProperties.PageType == CMSPageType.Page, $"Not a {CMSPageType.Page}");

		TouchSingularCmsItem(page);
		MarkAnyCmsItemWhichReferencesPageAsDirty(page);

		var slug = page.CMSProperties.CustomSlug;
		var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(slug);
		breadCrumb = breadCrumb.Skip(1);   // skip head since: /category1/category2/article-name -> /category1/category2, /category1
		foreach(var url in breadCrumb)
			TouchContainerCmsItem(url);
	}
	
	protected virtual void OnRemovedPage(LocalNotionPage page, CMSProperties cmsProperties) {
		Guard.Ensure(cmsProperties.PageType == CMSPageType.Page, $"Not a {CMSPageType.Page}");

		// Remove the CMS Item for the page
		var renderSlug = cmsProperties.CustomSlug;
		if (ContainsCmsItem(renderSlug)) {
			RemoveCmsItem(renderSlug);
		}

		// Update/collect other CMS Items which reference this item
		RemoveCmsItemReferencesTo(page.ID);
	}

	#endregion
	
	#region Section Page Logic

	protected virtual void OnAddedSectionPage(LocalNotionPage sectionPage) {
		TouchSingularCmsItem(sectionPage);

		// Update any Categories pages which contain this page
		var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(sectionPage.CMSProperties.CustomSlug);
		breadCrumb = breadCrumb.Skip(1);   // skip head since: /category1/category2/page-name#section-name -> /category1/category2, /category1
		foreach (var url in breadCrumb)
			TouchContainerCmsItem(url);
	}
	protected virtual void OnUpdatedSectionPage(LocalNotionPage sectionPage) {
		TouchSingularCmsItem(sectionPage);
		MarkAnyCmsItemWhichReferencesPageAsDirty(sectionPage);

		// Update any Categories pages which contain this page
		var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(sectionPage.CMSProperties.CustomSlug);
		breadCrumb = breadCrumb.Skip(1);   // skip head since: /category1/category2/page-name#section-name -> /category1/category2, /category1
		foreach (var url in breadCrumb)
			TouchContainerCmsItem(url);
	}

	protected virtual void OnRemovedSectionPage(LocalNotionPage page, CMSProperties cmsProperties) {
		RemoveCmsItemReferencesTo(page.ID);

		// Remove entire sectioned page if no sections left
		var cmsItemSlug = cmsProperties.CustomSlug;
		if (TryGetCMSItem(cmsItemSlug, out var cmsItem) && cmsItem.Parts.Length == 0) {
			RemoveCmsItem(cmsItemSlug);

			// Update any Categories pages which contain this page
			var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(cmsItemSlug);
			breadCrumb = breadCrumb.Skip(1);   // skip head since: /category1/category2/page-name#section-name -> /category1/category2, /category1
			foreach (var url in breadCrumb)
				TouchContainerCmsItem(url);
		}
	}

	#endregion

	#region Gallery Page Logic

	protected virtual void OnAddedGalleryPage(LocalNotionPage galleryPage) {
		var galleryPageUrl = galleryPage.CMSProperties.CustomSlug;
		var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(galleryPageUrl).ToArray();
		var galleryUrl = breadCrumb.Skip(1).First();

		TouchSingularCmsItem(galleryPage); // article page
		TouchContainerCmsItem(galleryUrl); // gallery card which links to article page

		// Update any Categories pages which contain this page
		breadCrumb = breadCrumb.Skip(2).ToArray();   // skip head since: /category1/category2/gallery/card-page -> /category1/category2, /category1
		foreach (var url in breadCrumb)
			TouchContainerCmsItem(url);
	}

	protected virtual void OnUpdatedGalleryPage(LocalNotionPage galleryPage) {
		var galleryPageUrl = galleryPage.CMSProperties.CustomSlug;
		var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(galleryPageUrl).ToArray();
		var galleryUrl = breadCrumb.Skip(1).First();
		TouchSingularCmsItem(galleryPage);
		TouchContainerCmsItem(galleryUrl);
		MarkAnyCmsItemWhichReferencesPageAsDirty(galleryPage);

		// Update any Categories pages which contain this page
		breadCrumb = breadCrumb.Skip(2).ToArray();   // skip head since: /category1/category2/gallery/card-page -> /category1/category2, /category1
		foreach (var url in breadCrumb)
			TouchContainerCmsItem(url);
	}

	protected virtual void OnRemovedGalleryPage(LocalNotionPage galleryPage, CMSProperties cmsProperties) {
		var galleryPageUrl = galleryPage.CMSProperties.CustomSlug;
		var breadCrumb = Tools.Url.CalculateBreadcrumbFromPath(galleryPageUrl).ToArray();
		var galleryUrl = breadCrumb.Skip(1).First();

		RemoveCmsItemReferencesTo(galleryPage.ID);
		TouchContainerCmsItem(galleryUrl);

		// Refresh categories whether the gallery retains cards or becomes empty.
		breadCrumb = breadCrumb.Skip(2).ToArray();
		foreach (var url in breadCrumb)
			TouchContainerCmsItem(url);
	}

	#endregion 

	#region Library Page Logic

	/// <summary>Creates the website page of a new library page and updates the library around it.</summary>
	protected virtual void OnAddedLibraryPage(LocalNotionPage libraryPage) {
		Guard.Ensure(libraryPage.CMSProperties.PageType == CMSPageType.Library, $"Not a {CMSPageType.Library}");

		// Create the page's own website page
		TouchSingularCmsItem(libraryPage);

		// Update the topics and the library that hold it
		TouchLibraryContainers(libraryPage.CMSProperties.CustomSlug);
	}

	/// <summary>Updates the website page of a changed library page and the library around it.</summary>
	protected virtual void OnUpdatedLibraryPage(LocalNotionPage libraryPage) {
		Guard.Ensure(libraryPage.CMSProperties.PageType == CMSPageType.Library, $"Not a {CMSPageType.Library}");

		// Update the page's own website page and every page that shows it
		TouchSingularCmsItem(libraryPage);
		MarkAnyCmsItemWhichReferencesPageAsDirty(libraryPage);

		// Update the topics and the library that hold it
		TouchLibraryContainers(libraryPage.CMSProperties.CustomSlug);
	}

	/// <summary>Removes the website page of a library page and updates the library that held it.</summary>
	protected virtual void OnRemovedLibraryPage(LocalNotionPage libraryPage, CMSProperties cmsProperties) {
		Guard.Ensure(cmsProperties.PageType == CMSPageType.Library, $"Not a {CMSPageType.Library}");

		// Remove the page's own website page
		var renderSlug = cmsProperties.CustomSlug;
		if (ContainsCmsItem(renderSlug))
			RemoveCmsItem(renderSlug);

		// Update the topics and the library that held it
		RemoveCmsItemReferencesTo(libraryPage.ID);
		TouchLibraryContainers(renderSlug);
	}

	#endregion

	#region Aux Methods

	protected override bool IsLiveAddress(string address) => base.IsLiveAddress(address) || Registry.CMSItemsBySlug.ContainsKey(address);

	private void RedirectMovedPage(LocalNotionPage page, string previousSlug) {
		// A section's address is its page's; an old page address stays live while other sections remain there.
		var previous = NormalizeAddress(previousSlug);
		var current = NormalizeAddress(page.CMSProperties.CustomSlug);
		if (previous == current)
			return;
		AddRedirect(previous, current, RedirectType.Hard, page.ID);

		// Categories the page left keep their addresses once no page remains in them. Their pairing follows
		// the path from the root, so it applies only when the page stays at the same depth.
		var previousCategories = Tools.Url.CalculateBreadcrumbFromPath(previous).Skip(1).Reverse().ToArray();
		var currentCategories = Tools.Url.CalculateBreadcrumbFromPath(current).Skip(1).Reverse().ToArray();
		if (previousCategories.Length != currentCategories.Length)
			return;
		for (var i = 0; i < previousCategories.Length; i++)
			AddRedirect(previousCategories[i], currentCategories[i], RedirectType.Hard);
	}

	// Updates the topics and the library above a library page. The library's own page writes the hierarchy that every page of it loads,
	// so no page beside the changed one needs rendering again.
	private void TouchLibraryContainers(string libraryPageSlug) {
		// skip head since: /library/topic/page-name -> /library/topic, /library
		foreach (var url in Tools.Url.CalculateBreadcrumbFromPath(libraryPageSlug).Skip(1))
			TouchContainerCmsItem(url);
	}

	private void RemoveCmsItemReferencesTo(string pageID) {
		foreach(var render in CMSItems.ToArray()) {
			if (render.ReferencesResource(pageID)) {
				render.RemovePageReference(pageID);
				if (render.Parts.Length > 0)
					render.Dirty = true;
				else
					RemoveCmsItem(render.Slug);
			}
		}
	}
	
	private void TouchSingularCmsItem(LocalNotionPage page) {
		if (!CalculateCmsItem(page.CMSProperties.CustomSlug, out var slug, out var auth, out var type, out var title, out var description, out var image, out var parts, out var keywords)) {
			// Draft, hidden and scheduled pages remain renderable source resources without a public CMS item.
			Logger.Warning($"Skipping '{page.Title}' ({page.ID}): not a valid CMS item.");
			if (ContainsCmsItem(slug))
				RemoveCmsItem(slug);
			return;
		}
		AddOrUpdateCmsItem(type, slug, auth, title, description, image, parts, keywords);
	}

	private void TouchContainerCmsItem(string containerItemSlug) {
		if (!CalculateCmsItem(containerItemSlug, out var slug, out var auth, out var type, out var title, out var description, out var image, out var parts, out var keywords)) {
			if (ContainsCmsItem(slug))
				RemoveCmsItem(slug);
			return;
		}

		if (parts.Length > 0) {
			AddOrUpdateCmsItem(type, slug, auth, title, description, image, parts, keywords);
		} else {
			if (ContainsCmsItem(slug))
				RemoveCmsItem(slug);
		}
	}
	
	private void AddOrUpdateCmsItem(CMSItemType itemType, string slug, string auth, string title, string description, string image, string[] parts, string[] keywords) {
		var contentSlug = CMSDatabase.GetContent(slug);	
		TryGetCMSItem(slug, out var existingRender);
		AddOrUpdateCMSItem(new CMSItem {
			Slug = slug,
			Auth = auth,
			ItemType = itemType,
			Title = title ?? string.Empty,
			Description = description ?? string.Empty,
			Keywords = keywords,
			Image =  image ?? string.Empty,
			Author = string.Empty,
			HeaderID = contentSlug.Header?.ID,
			MenuID = contentSlug.NavBar?.ID,
			FooterID = contentSlug.Footer?.ID,
			InternalID = contentSlug.Internal?.ID,
			Parts = parts ?? [],
			Dirty = true,
			RenderPath = existingRender?.RenderPath,
			ListingRenderPaths = existingRender?.ListingRenderPaths?.ToArray() ?? [],
			LibraryIndexPath = existingRender?.LibraryIndexPath
		});
	}
	
	private void MarkAnyCmsItemWhichReferencesPageAsDirty(LocalNotionPage page) {
		// Mark any cms render that references this page as dirty
		foreach (var cmsItem in CMSItems) {
			if (cmsItem.ReferencesResource(page.ID)) {
				cmsItem.Dirty = true;
			}
		}
	}

	// Returns whether any item changed.
	private bool RecalculateAllFraming() {
		var changed = false;
		foreach (var render in CMSItems) {
			var content = CMSDatabase.GetContent(render.Slug);
			// A stored CMS item can outlive its published content node during a pull.
			var headerPageID = content?.Header?.ID;
			var menuPageID = content?.NavBar?.ID;
			var footerPageID = content?.Footer?.ID;
			var internalID = content?.Internal?.ID;

			if (render.HeaderID != headerPageID || render.MenuID != menuPageID || render.FooterID != footerPageID || render.InternalID != internalID ) {
				render.HeaderID = headerPageID;
				render.MenuID = menuPageID;
				render.FooterID = footerPageID;
				render.InternalID = internalID;
				render.Dirty = true;
				changed = true;
			}
		}
		return changed;
	}

	private bool CalculateCmsItem(string cmsItemSlug, out string slug, out string auth, out CMSItemType type, out string title, out string description, out string image, out string[] parts, out string[] keywords) {
		// Ensure slug has no anchor tag
		slug =  Tools.Url.StripAnchorTag(cmsItemSlug);
		
		// Defaults
		type = 0;
		auth = string.Empty;
		parts = Array.Empty<string>();
		keywords = Array.Empty<string>();
		title = string.Empty;
		description = string.Empty;
		image = string.Empty;

		// Get the CMS content node for slug
		if (!CMSDatabase.TryGetContent(slug, out var contentNode)) 
			return false;

		title = contentNode.Title ?? string.Empty;
		description = string.Empty;
		image = string.Empty;
		LocalNotionPage[] pageParts;
		switch (contentNode.Type) {
			case CMSContentType.Book:
			case CMSContentType.Library:
				// A library lists what an article collection lists, and an article collection also lists the libraries inside it.
				type = contentNode.Type == CMSContentType.Library ? CMSItemType.LibraryPage : CMSItemType.CategoryPage;
				var contentNodes = contentNode.Visit(x => x.Children, x => x.IsListing || x.Parent?.IsListing == true).ToArray();
				var contentParts = contentNodes.SelectMany(x => x.Content).Where(CMSHelper.IsPublicContent).ToArray();
				pageParts = contentParts.Where(CMSHelper.IsPublicContent).ToArray();
				if (pageParts.Any()) {
					image = pageParts[0] is { CMSProperties: { }, Thumbnail.Type: ThumbnailType.Image } ? pageParts[0].Thumbnail.Data : string.Empty;
					auth = LocalNotionHelper.CombineMultiPageAuthentication(pageParts.Select(x => x.CMSProperties?.Authentication));
					keywords = LocalNotionHelper.CombineMultiPageKeyWords(pageParts.Select(x => x.Keywords)).ToArray();
				}
				// A library's hierarchy names the pages inside its pages, so the library refers to them and is rendered again when one of them
				// changes. They are no articles of its listing.
				if (contentNode.Type == CMSContentType.Library)
					pageParts = pageParts.Concat(contentNodes.Where(x => x.IsLibraryPage).SelectMany(x => x.InsidePages).SelectMany(x => x.Content)
						.Where(CMSHelper.IsPublicContent)).ToArray();
				break;
			case CMSContentType.Gallery:
				type = CMSItemType.GalleryPage;
				pageParts = contentNode.Children.SelectMany(x => x.Content).Where(CMSHelper.IsPublicContent).ToArray();
				if (pageParts.Any()) {
					auth = LocalNotionHelper.CombineMultiPageAuthentication(pageParts.Select(x => x.CMSProperties?.Authentication));
					keywords = pageParts.Select(x => x.Title.ToLowerInvariant()).ToArray();
				}
				break;
			case CMSContentType.Page:
				type = CMSItemType.Page;
				pageParts = contentNode.Content.Where(CMSHelper.IsPublicContent).ToArray();
				if (pageParts.Any()) {
					var page = pageParts.First();
					auth = page.CMSProperties?.Authentication;
					description = page.CMSProperties?.Summary ?? page.Title;
					image = page is { CMSProperties: { }, Thumbnail.Type: ThumbnailType.Image } ? page.Thumbnail.Data : string.Empty;
					keywords = page.Keywords;
				}
				break;
			case CMSContentType.SectionedPage:
				type = CMSItemType.SectionedPage;
				pageParts = contentNode.Content.Where(x => x.CMSProperties.PageType == CMSPageType.Section).Where(CMSHelper.IsPublicContent).ToArray();
				if (pageParts.Any()) {
					var primaryPage = this.Resources.Get(pageParts[0].ID) as LocalNotionPage;
					title = primaryPage.Title;
					description = primaryPage.CMSProperties?.Summary ?? primaryPage.Title;
					image = primaryPage is { CMSProperties: { }, Thumbnail.Type: ThumbnailType.Image } ? primaryPage.Thumbnail.Data : string.Empty;
					keywords = LocalNotionHelper.CombineMultiPageKeyWords(pageParts.Select(x => x.Keywords)).ToArray();
					auth = LocalNotionHelper.CombineMultiPageAuthentication(pageParts.Select(x => x.CMSProperties?.Authentication));
				}
				break;
			case CMSContentType.Database:
				// The name of a database has no page of its own. The page that shows the database is its place.
			case CMSContentType.None:
				// this will be a unpublished item
				type = 0;
				title = string.Empty;
				description = string.Empty;
				image = string.Empty;
				parts = Array.Empty<string>();
				keywords = Array.Empty<string>();
				return false;
				break;
			case CMSContentType.File:
			default:
				throw new NotImplementedException(contentNode.Type.ToString());
		}
		parts = pageParts.Select(x => x.ID).ToArray();
		return true;

	}
	

	#endregion
}
