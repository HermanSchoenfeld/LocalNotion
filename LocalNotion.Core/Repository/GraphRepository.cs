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
/// Keeps the object graphs of a Local Notion repository as JSON files in its graphs folder, each named by the page or database that it describes. The
/// repository creates it when it is loaded.
/// </summary>
public class GraphRepository : JsonFileRepositoryBase<NotionObjectGraph>, IGraphRepository {

	/// <summary>Opens the graphs folder of a loaded repository.</summary>
	internal GraphRepository(LocalNotionRepository owner)
		: base(owner, owner.Paths.GetInternalResourceFolderPath(InternalResourceType.Graphs, FileSystemPathType.Absolute)) {
	}

	/// <inheritdoc />
	protected override string EntityName => "Graph";

	/// <inheritdoc />
	public override void Create(NotionObjectGraph entity) {
		// A graph without an object has no identifier to be stored under.
		Guard.ArgumentNotNull(entity, nameof(entity));
		base.Create(entity);
	}

	/// <inheritdoc />
	protected override string GetID(NotionObjectGraph entity) => entity.ObjectID;
}
