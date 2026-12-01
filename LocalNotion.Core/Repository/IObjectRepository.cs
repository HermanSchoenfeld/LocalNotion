// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Notion.Client;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>
/// The Notion objects that a Local Notion repository has pulled: pages, databases, data sources and blocks, each as Notion returned it and found by its
/// identifier. Reach it through <see cref="ILocalNotionRepository.Objects"/>.
/// </summary>
public interface IObjectRepository : IRepository<IObject, string> {

	/// <summary>The identifiers of the stored objects, read from the repository as they are asked for.</summary>
	IEnumerable<string> IDs { get; }
}
