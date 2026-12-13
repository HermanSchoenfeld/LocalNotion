// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>A page, database, data source or view that a repository holds, as <see cref="INotionChangeFinder"/> needs to know it.</summary>
/// <param name="ID">The ID of the object.</param>
/// <param name="Kind">What the object is.</param>
/// <param name="Version">The version of the object that the repository recorded when it last pulled it, or null when it recorded none.</param>
/// <param name="LastSyncedOn">When the repository last pulled the object.</param>
public record NotionKnownObject(string ID, NotionObjectKind Kind, long? Version, DateTime LastSyncedOn);
