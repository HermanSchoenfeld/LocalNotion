// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>Reads and writes of object graphs that are written in terms of <see cref="IGraphRepository"/>.</summary>
public static class GraphRepositoryExtensions {

	/// <summary>The stored graph of the page or database with the given identifier.</summary>
	/// <exception cref="InvalidOperationException">No such graph is stored.</exception>
	public static NotionObjectGraph Get(this IGraphRepository graphs, string pageID)
		=> graphs.TryGet(pageID, out var pageGraph) ? pageGraph : throw new InvalidOperationException($"Page '{pageID}' not found");

	/// <summary>Stores a graph, in place of the stored one of the same page or database if there is one.</summary>
	public static void Save(this IGraphRepository graphs, NotionObjectGraph graph) {
		// A stored graph is replaced, and a new one is added.
		if (graphs.Contains(graph.ObjectID))
			graphs.Update(graph);
		else
			graphs.Create(graph);
	}
}
