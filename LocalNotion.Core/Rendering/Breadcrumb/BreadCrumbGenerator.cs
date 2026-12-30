// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

public class BreadCrumbGenerator : IBreadCrumbGenerator {

	public BreadCrumbGenerator(ILocalNotionRepository repository, ILinkGenerator linkGenerator) {
		Guard.ArgumentNotNull(repository, nameof(repository));
		Guard.ArgumentNotNull(linkGenerator, nameof(linkGenerator));
		Repository = repository;
		LinkGenerator = linkGenerator;
	}

	protected ILocalNotionRepository Repository { get; }

	protected ILinkGenerator LinkGenerator { get; }

	public virtual BreadCrumb CalculateBreadcrumb(LocalNotionResource from)
		=> CalculateBreadcrumb(from, (from as LocalNotionEditableResource)?.CMSProperties);

	/// <summary>
	/// Builds the trail that leads to a resource. The trail follows the parents of the resource in the repository, and from a page of the website
	/// onwards it follows the parts of that page's slug.
	/// </summary>
	public virtual BreadCrumb CalculateBreadcrumb(LocalNotionResource from, CMSProperties cmsProperties) {
		// The trail is collected from the resource up to its furthest ancestor and reversed at the end. A resource without ancestry has none.
		const string DefaultUrl = "#";
		var ancestors = Repository.Resources.GetAncestry(from).ToArray();
		if (ancestors.Length == 0)
			return BreadCrumb.Empty;
		var trail = new List<BreadCrumbItem>();

		// When generating crumb to inline database, we want to link to it's parent page + anchor to database
		var skippedCrumbName = string.Empty;
		var skippedCrumbID = string.Empty;
		foreach (var (item, i) in ancestors.WithIndex()) {
			// Record what the item is. A database whose parent is in the repository gets no crumb of its own, and its name and anchor go to the
			// crumb of that parent, which comes next.
			BreadCrumbItemTraits traits = 0;
			if (i == 0)
				traits.SetFlags(BreadCrumbItemTraits.IsCurrentPage, true);
			if (item.Type == LocalNotionResourceType.Page)
				traits.SetFlags(BreadCrumbItemTraits.IsPage, true);
			if (item.Type == LocalNotionResourceType.Database) {
				traits.SetFlags(BreadCrumbItemTraits.IsDatabase, true);
				var isInternalDB = item.ParentResourceID != null &&  Repository.Resources.Contains(item.ParentResourceID);
				if (isInternalDB) {
					skippedCrumbName = item.Title;
					skippedCrumbID = item.ID;
					continue;
				}
			}
			var isCmsPage = item is LocalNotionPage { CMSProperties: not null } itemPage;
			if (isCmsPage)
				traits.SetFlags(BreadCrumbItemTraits.IsCMSPage, true);
			var isPartialPage =
				isCmsPage && ((LocalNotionPage)item).CMSProperties.PageType.IsIn(CMSPageType.Section, CMSPageType.NavBar, CMSPageType.Header, CMSPageType.Footer);

			// The crumb links the item when a link to it can be generated, and holds a placeholder otherwise.
			var hasUrl = LinkGenerator.TryGenerate(from, item.ID, RenderType.HTML, out var url, out var resource);
			traits.SetFlags(BreadCrumbItemTraits.HasUrl, hasUrl);
			if (!hasUrl)
				url = DefaultUrl;

			// The thumbnail of the linked resource gives the crumb its icon.
			var data = string.Empty;
			if (resource is LocalNotionEditableResource lner) {
				data = lner.Thumbnail.Data;
				switch (lner.Thumbnail.Type) {
					case ThumbnailType.None:
						break;
					case ThumbnailType.Emoji:
						traits.SetFlags(BreadCrumbItemTraits.HasIcon, true);
						traits.SetFlags(BreadCrumbItemTraits.HasEmojiIcon, true);
						break;
					case ThumbnailType.Image:
						traits.SetFlags(BreadCrumbItemTraits.HasIcon, true);
						traits.SetFlags(BreadCrumbItemTraits.HasImageIcon, true);
						break;
					default:
						throw new ArgumentOutOfRangeException();
				}
			}

			// TODO: when implementing databases, the check is
			var parentIsCmsDatabase = item.ParentResourceID != null  && Repository.Resources.TryGetDatabase(item.ParentResourceID, out var database) &&
				CMSHelper.IsCMSDatabase(database);   // note: properties can be null when only downloading pages
			//var parentIsCmsDatabase = item.ParentResourceID.IsIn(Repository.CMSDatabaseID, Repository.CMSDataSourceID);
			var repoContainsParentResource = item.ParentResourceID != null && Repository.Resources.Contains(item.ParentResourceID);
			//var parentIsCmsDatabase = item.ParentResourceID != null && !repoContainsParentResource;
			// currently CMS database doesn't exist as a resource, but if it was page parent, it would
			var parentIsPartial =
				repoContainsParentResource &&
				Repository.Resources.TryGet(item.ParentResourceID, out var parentResource) &&
				parentResource is LocalNotionEditableResource {
					CMSProperties.PageType: CMSPageType.Section or CMSPageType.NavBar or CMSPageType.Header or CMSPageType.Footer
				};

			// Name the crumb and add it to the trail. A partial page is named by its tip category with its title in brackets, and any other item
			// by its title with the name of a skipped database in brackets. The anchor of a skipped database ends the link, in place of the anchor
			// that the link of a section already has, because the database stands inside it.
			var title = isPartialPage ?
				 BuildCompositeSlugPartTitle(((LocalNotionEditableResource)item).CMSProperties.GetTipCategory(), item.Title) :
				 BuildCompositeSlugPartTitle(item.Title, skippedCrumbName);
			var breadCrumbItem = new BreadCrumbItem() {
				Type = item.Type,
				Text = title,
				Data = data,
				Traits = traits,
				Url = !string.IsNullOrWhiteSpace(skippedCrumbID) ? $"{Tools.Url.StripAnchorTag(url)}#{skippedCrumbID.Replace("-", string.Empty)}" : url
			};
			trail.Add(breadCrumbItem);
			skippedCrumbName = string.Empty;
			skippedCrumbID = string.Empty;

			#region Process CMS-based slug
			
			// If the current item is a page of the website, the remainder of the trail is extracted from the slug. A website rendered for viewing
			// from disk has the same trail as the online one, because its categories are addressed on the site and rendering resolves those
			// addresses to the files of the listing pages. The trail through the CMS database would link a page that a website does not render.
			if (isCmsPage && parentIsCmsDatabase) {
				// Each part of the slug above the page becomes a crumb, the deepest first. A part that the website renders a page at links that
				// page, and any other part is a category that is addressed on the site.
				var cmsPage = (LocalNotionPage)item;
				var origSlug = cmsPage.CMSProperties.CustomSlug; // CMSHelper.CalculateSlug(cmsPage.CMSProperties.Categories);
				var slugParts = Tools.Url.StripAnchorTag(origSlug.TrimStart("/")).Split('/').Reverse().Skip(1).Reverse().ToArray();
				for(var j = slugParts.Length - 1; j >= 0; j--) {
					var slug = slugParts.Take(j+1).ToDelimittedString("/");
					traits = BreadCrumbItemTraits.HasUrl;
					var type = LocalNotionResourceType.Page; // what about DB?
					if (TryGetBreadcrumbContentResource(slug, out var slugResource)) {
						// TODO: what about if DB?
						traits.SetFlags(BreadCrumbItemTraits.IsPage);
						traits.SetFlags(BreadCrumbItemTraits.IsCMSPage);
						url = LinkGenerator.Generate(from, slugResource.ID, RenderType.HTML, out resource);
						title = resource.Title;
						if (resource is LocalNotionPage lnp) {
							data = lnp.Thumbnail.Data;
							switch (lnp.Thumbnail.Type) {
								case ThumbnailType.None:
									break;
								case ThumbnailType.Emoji:
									traits.SetFlags(BreadCrumbItemTraits.HasIcon, true);
									traits.SetFlags(BreadCrumbItemTraits.HasEmojiIcon, true);
									break;
								case ThumbnailType.Image:
									traits.SetFlags(BreadCrumbItemTraits.HasIcon, true);
									traits.SetFlags(BreadCrumbItemTraits.HasImageIcon, true);
									break;
								default:
									throw new ArgumentOutOfRangeException();
							}
						}
					} else {
						traits.SetFlags(j == 0 ? BreadCrumbItemTraits.IsRoot : BreadCrumbItemTraits.IsCategory);
						title = SelectCMSCategory(cmsPage.CMSProperties, j);
						data = string.Empty;
						url = $"/{slug.TrimStart("/")}";
					}
					trail.Add(
						new BreadCrumbItem {
							Type = LocalNotionResourceType.Page,
							Text = title,
							Data = data,
							Traits = traits,
							Url = url
						}
					);
				}

				// Break outer foreach loop
				break;
			} 

			#endregion
		}
		trail.Reverse();
		return new BreadCrumb {
			Trail = trail.ToArray()
		};

		// The category that a page of the website has at a level of its slug, of which the root is the first.
		string SelectCMSCategory(CMSProperties cmsProperties, int index)
			=> index switch {
				0 => cmsProperties.Root,
				1 => cmsProperties.Category1,
				2 => cmsProperties.Category2,
				3 => cmsProperties.Category3,
				4 => cmsProperties.Category4,
				5 => cmsProperties.Category5,
			};

		// The text of a crumb that stands for two names, of which either may be missing.
		string BuildCompositeSlugPartTitle(string slugPartName, string pageTitle) {
			if (string.IsNullOrEmpty(slugPartName))
				return pageTitle ?? "Untitled";
			if (string.IsNullOrEmpty(pageTitle))
				return slugPartName ?? "Untitled";
			return $"{slugPartName } ({pageTitle})";
		}
	}

	/// <summary>Finds the resource that the website shows at a slug of the trail, which is never a framing page.</summary>
	private bool TryGetBreadcrumbContentResource(string slug, out LocalNotionResource resource) {
		// A raw framing export can register its CMS slug without supplying a public ancestor title.
		resource = null;
		// A row that is not published has no page on the website either, so its slug is the category that it names.
		if (Repository.Resources.TryFindRenderBySlug(slug, out var render) && Repository.Resources.TryGet(render.ResourceID, out resource) &&
			(resource is not LocalNotionPage { CMSProperties: { } properties } || !CMSHelper.IsFramingContent(properties.PageType)) &&
			new HostedResourceVisibility(Repository).IsServed(resource))
			return true;

		// A framing alias must not hide a genuine rendered Page or Gallery at the same address.
		resource = Repository.Resources.OfType<LocalNotionPage>().FirstOrDefault(page =>
			page.CMSProperties is { } cmsProperties && CMSHelper.IsPublicContent(page) && !CMSHelper.IsFramingContent(cmsProperties.PageType) &&
			string.Equals(cmsProperties.CustomSlug, slug, StringComparison.InvariantCultureIgnoreCase) && page.Renders.ContainsKey(RenderType.HTML));
		return resource != null;
	}
}
