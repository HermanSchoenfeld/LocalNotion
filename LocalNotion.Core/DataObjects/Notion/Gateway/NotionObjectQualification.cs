// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>What Notion says an ID names. <see cref="INotionWorkspaceFetcher.QualifyObjectAsync"/> returns it.</summary>
/// <param name="ResourceType">Whether the ID names a page or a database, or null when it names neither.</param>
/// <param name="LastEditedTime">When the object was last edited.</param>
/// <param name="InTrash">Whether the object is in the trash.</param>
public record NotionObjectQualification(LocalNotionResourceType? ResourceType, DateTime? LastEditedTime, bool InTrash);
