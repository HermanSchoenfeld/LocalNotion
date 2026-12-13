// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>The content of a page as a pull stores it: the page, every block below it by ID, and the tree that they form.</summary>
public class NotionPageContent {

	/// <summary>Creates the content of a page.</summary>
	/// <param name="page">The page.</param>
	/// <param name="objects">The page and every block below it, by ID.</param>
	/// <param name="graph">The tree of the page and its blocks.</param>
	public NotionPageContent(Page page, IDictionary<string, IObject> objects, NotionObjectGraph graph) {
		Guard.ArgumentNotNull(page, nameof(page));
		Guard.ArgumentNotNull(objects, nameof(objects));
		Guard.ArgumentNotNull(graph, nameof(graph));
		Page = page;
		Objects = objects;
		Graph = graph;
	}

	/// <summary>The page.</summary>
	public Page Page { get; }

	/// <summary>The page and every block below it, by ID.</summary>
	public IDictionary<string, IObject> Objects { get; }

	/// <summary>The tree of the page and its blocks, whose root is the page.</summary>
	public NotionObjectGraph Graph { get; }
}
