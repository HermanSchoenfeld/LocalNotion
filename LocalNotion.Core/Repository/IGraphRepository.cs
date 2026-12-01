// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>
/// The object graphs of a Local Notion repository. A graph tells which Notion objects a page or database consists of and how they nest, and is found by the
/// identifier of that page or database. Reach it through <see cref="ILocalNotionRepository.Graphs"/>.
/// </summary>
public interface IGraphRepository : IRepository<NotionObjectGraph, string> {

	/// <summary>The identifiers of the pages and databases that have a graph, read from the repository as they are asked for.</summary>
	IEnumerable<string> IDs { get; }
}
