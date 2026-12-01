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

/// <summary>
/// The hierarchy of a library: its topics, the pages of each topic in the order that listings give them, and the pages inside those pages. A
/// library is the topmost branch of the website that holds <see cref="CMSPageType.Library"/> pages alone, so every topic beneath it belongs to
/// it. A page that stands inside a page of the library, as the native child page of a row does, belongs to the library with that page.
/// </summary>
internal sealed class CmsLibrary {

	/// <summary>Takes the node of the library itself, which <see cref="TryFind"/> finds from any topic or page of it.</summary>
	public CmsLibrary(CMSContentNode root) {
		ArgumentNullException.ThrowIfNull(root);
		if (root.Type != CMSContentType.Library)
			throw new ArgumentException("The node is not a library.", nameof(root));
		Root = root;
	}

	/// <summary>The node of the library itself.</summary>
	public CMSContentNode Root { get; }

	/// <summary>The name under which the library's index file hands the hierarchy to the library's pages.</summary>
	public string Key => LocalNotionHelper.SanitizeSlug(Root.Slug);

	/// <summary>
	/// Finds the library that holds a topic or a page. A page inside a page belongs to the library of the outermost of them, and a Library page
	/// beside ordinary pages belongs to none.
	/// </summary>
	public static bool TryFind(CMSContentNode node, out CmsLibrary library) {
		ArgumentNullException.ThrowIfNull(node);

		// A page inside a page is where the outermost of those pages is.
		var owner = node;
		while (owner.IsInsidePage)
			owner = owner.Parent;

		// The library is the topmost of the library branches above the node. The website's own root is none of them, because it has no listing.
		var top = owner.Type == CMSContentType.Library ? owner : owner.IsLibraryPage ? owner.Parent : null;
		while (top?.Parent is { Parent: not null, Type: CMSContentType.Library } above)
			top = above;
		library = top is { Parent: not null, Type: CMSContentType.Library } ? new CmsLibrary(top) : null;
		return library != null;
	}

	/// <summary>The topics directly inside the library or one of its topics, in the order of the website's hierarchy.</summary>
	public CMSContentNode[] GetTopics(CMSContentNode topic)
		=> topic.Children.Where(child => child.Type == CMSContentType.Library).ToArray();

	/// <summary>The pages directly inside the library or one of its topics, in the order of its listing.</summary>
	public CMSContentNode[] GetPages(CMSContentNode topic)
		=> CmsArticleListing.Order(topic.Children.Where(child => child.IsLibraryPage)).ToArray();

	/// <summary>The pages directly inside a page of the library, in the order of the website's hierarchy.</summary>
	public CMSContentNode[] GetInsidePages(CMSContentNode page)
		=> page.Children.Where(child => child.IsInsidePage).ToArray();

	/// <summary>The number of articles inside the library or one of its topics, at every depth. A page inside an article is part of that article.</summary>
	public int CountPages(CMSContentNode topic)
		=> topic.Children.Count(child => child.IsLibraryPage) + GetTopics(topic).Sum(CountPages);

	/// <summary>The way from the library down to one of its topics or pages, both included.</summary>
	public CMSContentNode[] GetTrail(CMSContentNode node) {
		ArgumentNullException.ThrowIfNull(node);
		var trail = new List<CMSContentNode>();
		for (var step = node; step != null; step = step.Parent) {
			trail.Add(step);
			if (ReferenceEquals(step, Root))
				return trail.AsEnumerable().Reverse().ToArray();
		}
		throw new ArgumentException("The node is not inside this library.", nameof(node));
	}
}
