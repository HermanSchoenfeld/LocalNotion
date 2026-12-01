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
/// Guards a graph repository with the lock of the synchronized Local Notion repository that it belongs to: reads share the lock and writes hold it alone.
/// </summary>
public class SynchronizedGraphRepository : SynchronizedRepository<NotionObjectGraph, string>, IGraphRepository {

	private readonly IGraphRepository _graphs;

	/// <summary>Wraps a graph repository with a lock that its owner shares with its other parts.</summary>
	public SynchronizedGraphRepository(IGraphRepository graphs, SynchronizedObject syncObject)
		: base(graphs, syncObject) {
		_graphs = graphs;
	}

	/// <inheritdoc />
	public IEnumerable<string> IDs {
		get {
			using (EnterReadScope())
				return _graphs.IDs;
		}
	}
}
