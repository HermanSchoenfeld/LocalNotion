// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>What was removed from a repository with a CMS database.</summary>
/// <param name="Resources">The database, the pages and databases beneath it, and the files that no other page names.</param>
/// <param name="Items">The website pages that were composed of them.</param>
public sealed record CMSDatabaseRemoval(LocalNotionResource[] Resources, CMSItem[] Items);
