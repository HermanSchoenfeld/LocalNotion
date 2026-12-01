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
/// Guards an object repository with the lock of the synchronized Local Notion repository that it belongs to: reads share the lock and writes hold it alone.
/// </summary>
public class SynchronizedObjectRepository : SynchronizedRepository<IObject, string>, IObjectRepository {

	private readonly IObjectRepository _objects;

	/// <summary>Wraps an object repository with a lock that its owner shares with its other parts.</summary>
	public SynchronizedObjectRepository(IObjectRepository objects, SynchronizedObject syncObject)
		: base(objects, syncObject) {
		_objects = objects;
	}

	/// <inheritdoc />
	public IEnumerable<string> IDs {
		get {
			using (EnterReadScope())
				return _objects.IDs;
		}
	}
}
