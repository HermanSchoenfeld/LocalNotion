// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.


namespace LocalNotion.Core;

/// <summary>Reads and writes of Notion objects that are written in terms of <see cref="IObjectRepository"/>.</summary>
public static class ObjectRepositoryExtensions {

	/// <summary>The stored object with the given identifier.</summary>
	/// <exception cref="InvalidOperationException">No such object is stored.</exception>
	public static IObject Get(this IObjectRepository objects, string objectID)
		=> objects.TryGet(objectID, out var @object) ? @object : throw new InvalidOperationException($"Object '{objectID}' not found");

	/// <summary>Stores an object, in place of the stored one with the same identifier if there is one.</summary>
	public static void Save(this IObjectRepository objects, IObject @object) {
		// A stored object is replaced, and a new one is added.
		if (objects.Contains(@object.Id))
			objects.Update(@object);
		else
			objects.Create(@object);
	}

	/// <summary>
	/// Reads every object that a graph names, by identifier. A graph names an object twice when a page holds a synced block and a copy
	/// of it, since both show the same blocks, and the object is read once.
	/// </summary>
	/// <exception cref="InvalidOperationException">An object of the graph is not stored.</exception>
	public static IDictionary<string, IObject> Load(this IObjectRepository objects, NotionObjectGraph graph)
		=> graph
			.VisitAll()
			.Select(x => x.ObjectID)
			.Distinct()
			.Select(objects.Get)
			.ToDictionary(x => x.Id, x => x);
}
