// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Notion.Client;
using Sphere10.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;

namespace LocalNotion.Core;

public static class INotionClientExtensions {

	public record NotionObjectQualification(LocalNotionResourceType? ResourceType, DateTime? LastEditedTime, bool InTrash);

	/// <summary>Asks Notion whether an identifier names a page or a database, when that object was last edited and whether it is in the trash.</summary>
	/// <returns>A qualification without a resource type when the identifier is not a Notion one or names neither a page nor a database.</returns>
	public static async Task<NotionObjectQualification> QualifyObjectAsync(this INotionClient client, string objectID, CancellationToken cancellationToken = default) {
		// An identifier that is not a Notion one names nothing.
		if (!LocalNotionHelper.TryCovertObjectIdToGuid(objectID, out _))
			return new NotionObjectQualification(default, default, false);

		// Primary: Use GET /v1/blocks/{id}, which is Notion's universal retrieve-by-ID endpoint.
		// Pages return as ChildPageBlock, databases as ChildDatabaseBlock.
		try {
			var block = await client.Blocks.RetrieveAsync(objectID, cancellationToken);
			switch (block?.Type.ToString()) {
				case BlockType.ChildPageValue:
					return new NotionObjectQualification(LocalNotionResourceType.Page, block.LastEditedTime, block.InTrash);
				case BlockType.ChildDatabaseValue:
					return new NotionObjectQualification(LocalNotionResourceType.Database, block.LastEditedTime, block.InTrash);
			}
		} catch (NotionApiException error) when (!IsUnavailable(error)) {
			// Not a block, so fall through to the other object types.
		}

		// Fallback: Try as a DataSource
		try {
			var dataSource = await client.DataSources.RetrieveAsync(objectID, cancellationToken);
			if (dataSource != null)
				return new NotionObjectQualification(LocalNotionResourceType.Database, dataSource.LastEditedTime, false);
		} catch (NotionApiException error) when (!IsUnavailable(error)) {
			// Not a data source, so fall through.
		}

		// Neither a page nor a database.
		return new NotionObjectQualification(default, default, false);
	}

	/// <summary>Whether Notion could not answer, which says nothing about the object that was asked for.</summary>
	/// <param name="error">The error.</param>
	private static bool IsUnavailable(NotionApiException error)
		=> (int)error.StatusCode is 429 or >= 500;

	/// <summary>Enumerates the pages and data sources Search can see, with each data source's database before it.</summary>
	/// <remarks>
	/// With <paramref name="editedOnOrAfter"/>, Search returns the most recently edited objects first and the enumeration stops at the
	/// first one edited before it, so a sync poll reads what changed since the previous poll instead of the whole workspace.
	/// </remarks>
	public static async IAsyncEnumerable<IObject> EnumerateAllWorkspaceObjectsAsync(
		this INotionClient client, SearchRequest request = null, DateTime? editedOnOrAfter = null,
		[EnumeratorCancellation] CancellationToken cancellationToken = default
	) {
		// A cutoff needs the most recently edited objects first, so that the enumeration can stop at the first older one.
		var seenDatabases = new HashSet<string>();
		if (editedOnOrAfter.HasValue) {
			request ??= new SearchRequest();
			request.Sort = new SearchSort { Direction = SearchDirection.Descending, Timestamp = "last_edited_time" };
		}

		// Step 1: Enumerate all Pages and DataSources from Search
		await foreach (var obj in client.Search.EnumerateAsync(request, cancellationToken)) {  // Use 'request' parameter
			// Everything from the first object edited before the cutoff onward is older still.
			if (editedOnOrAfter.HasValue && obj.GetLastEditedDate() < editedOnOrAfter)
				yield break;

			// Step 2: If it's a DataSource, fetch its parent Database (if not already seen)
			if (obj is DataSource dataSource) {
				var databaseId = dataSource.Parent switch {
					DatabaseParent dbParent => dbParent.DatabaseId,
					DatasourceParent dsParent => dsParent.DatabaseId,  // Nested DataSources also have DatabaseId
					_ => null
				};
				if (databaseId != null && seenDatabases.Add(databaseId)) {
					// Fetch the Database header
					var database = await client.Databases.RetrieveAsync(databaseId, cancellationToken);
					yield return database;
				}
				yield return dataSource;
			} else {
				yield return obj; // Page or other object
			}
		}
	}
}
