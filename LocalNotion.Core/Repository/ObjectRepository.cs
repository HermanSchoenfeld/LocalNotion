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

/// <summary>Keeps the Notion objects of a Local Notion repository as JSON files in its objects folder. The repository creates it when it is loaded.</summary>
public class ObjectRepository : JsonFileRepositoryBase<IObject>, IObjectRepository {

	/// <summary>Opens the objects folder of a loaded repository.</summary>
	internal ObjectRepository(LocalNotionRepository owner)
		: base(owner, owner.Paths.GetInternalResourceFolderPath(InternalResourceType.Objects, FileSystemPathType.Absolute)) {
	}

	/// <inheritdoc />
	protected override string EntityName => "Object";

	/// <inheritdoc />
	protected override string GetID(IObject entity) => entity.Id;
}
