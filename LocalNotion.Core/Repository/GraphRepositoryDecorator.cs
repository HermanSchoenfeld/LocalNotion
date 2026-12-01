// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>Forwards every member to another graph repository. Derive from it to change or observe some of them.</summary>
public class GraphRepositoryDecorator : RepositoryDecorator<NotionObjectGraph, string, IGraphRepository>, IGraphRepository {

	/// <summary>Wraps a graph repository.</summary>
	public GraphRepositoryDecorator(IGraphRepository graphs)
		: base(graphs) {
	}

	/// <inheritdoc />
	public virtual IEnumerable<string> IDs => InternalCollection.IDs;
}
