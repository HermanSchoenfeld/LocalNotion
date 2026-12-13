// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Linq;

namespace LocalNotion.Core;

/// <summary>Plans bounded article listings by explicit sequence, newest creation time and a stable slug tie-break.</summary>
internal sealed class CmsArticleListing {

	public const int PageSize = 20;

	public CmsArticleListing(CMSLocalNotionRepository repository, CMSItem item) {
		ArgumentNullException.ThrowIfNull(repository);
		ArgumentNullException.ThrowIfNull(item);
		if (!item.IsListing)
			throw new ArgumentException("Only category pages and library pages have article listings.", nameof(item));
		// A library also refers to the pages inside its pages, which are part of their article and no articles of their own.
		Articles = Order(item.Parts.Select(repository.Resources.GetPage)
			.Where(page => !CMSHelper.IsFramingContent(page.CMSProperties.PageType))
			.GroupBy(page => Tools.Url.StripAnchorTag(page.CMSProperties.CustomSlug))
			.Select(group => repository.CMSDatabase.GetContent(group.Key))
			.Where(node => !node.IsInsidePage)).ToArray();
	}

	public CMSContentNode[] Articles { get; }

	public int PageCount => Math.Max(1, (Articles.Length + PageSize - 1) / PageSize);

	public CMSContentNode[] GetPage(int pageNumber) {
		if (pageNumber < 1 || pageNumber > PageCount)
			throw new ArgumentOutOfRangeException(nameof(pageNumber), pageNumber, $"Article page must be between 1 and {PageCount}.");
		return Articles.Skip((pageNumber - 1) * PageSize).Take(PageSize).ToArray();
	}

	/// <summary>Puts articles in the order of every listing: their place in the first view of the CMS database, then newest creation time, then slug.</summary>
	public static IEnumerable<CMSContentNode> Order(IEnumerable<CMSContentNode> articles)
		=> articles
			.OrderBy(node => node.Content.Select(page => page.Sequence ?? int.MaxValue).DefaultIfEmpty(int.MaxValue).Min())
			// Editing artwork or metadata must not reshuffle articles whose sequence and creation time match.
			.ThenByDescending(node => node.CreatedOn).ThenBy(node => node.Slug, StringComparer.Ordinal);
}
