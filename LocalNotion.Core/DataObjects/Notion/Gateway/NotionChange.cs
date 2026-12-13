// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>A page, database or data source that changed in Notion since a pull.</summary>
/// <param name="ID">The ID of the object.</param>
/// <param name="Kind">What happened to it.</param>
/// <param name="Object">The object as Notion returns it now, without its content. Null for a removed object.</param>
/// <param name="Version">The version Notion reported for the object before <paramref name="Object"/> was read, or null when found without the private API.</param>
public record NotionChange(string ID, NotionChangeKind Kind, IObject Object, long? Version);
