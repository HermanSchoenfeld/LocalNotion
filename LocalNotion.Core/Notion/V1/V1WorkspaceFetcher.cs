// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.CompilerServices;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>Tells what an ID names and lists what the integration can see, through Notion's official API.</summary>
public class V1WorkspaceFetcher : INotionWorkspaceFetcher {
	private readonly V1.INotionClient _client;

	/// <summary>Creates the fetcher.</summary>
	/// <param name="client">The client of the official API.</param>
	public V1WorkspaceFetcher(V1.INotionClient client) {
		Guard.ArgumentNotNull(client, nameof(client));
		_client = client;
	}

	/// <inheritdoc />
	public async Task<NotionObjectQualification> QualifyObjectAsync(string objectID, CancellationToken cancellationToken = default) {
		// An identifier that is not a Notion one names nothing.
		if (!LocalNotionHelper.TryCovertObjectIdToGuid(objectID, out _))
			return new NotionObjectQualification(default, default, false);

		// Notion returns any object by its ID as a block: a page as a child page block and a database as a child database block.
		try {
			var block = await _client.Blocks.RetrieveAsync(objectID, cancellationToken);
			switch (block?.Type.ToString()) {
				case V1.BlockType.ChildPageValue:
					return new NotionObjectQualification(LocalNotionResourceType.Page, block.LastEditedTime, block.InTrash);
				case V1.BlockType.ChildDatabaseValue:
					return new NotionObjectQualification(LocalNotionResourceType.Database, block.LastEditedTime, block.InTrash);
			}
		} catch (V1.NotionApiException error) when (!IsUnavailable(error)) {
			// Not a block, so fall through to the other object types.
		}

		// A data source is not a block, and is pulled as the database that shows it.
		try {
			var dataSource = await _client.DataSources.RetrieveAsync(new V1.RetrieveDataSourceRequest { DataSourceId = objectID }, cancellationToken);
			if (dataSource != null)
				return new NotionObjectQualification(LocalNotionResourceType.Database, dataSource.LastEditedTime, false);
		} catch (V1.NotionApiException error) when (!IsUnavailable(error)) {
			// Not a data source, so fall through.
		}

		// Neither a page nor a database.
		return new NotionObjectQualification(default, default, false);
	}

	/// <inheritdoc />
	public async IAsyncEnumerable<IObject> FetchObjectsAsync(
		string query = null, DateTime? editedOnOrAfter = null, [EnumeratorCancellation] CancellationToken cancellationToken = default
	) {
		// A cutoff needs the most recently edited objects first, so that the listing can stop at the first older one.
		var seenDatabases = new HashSet<string>();
		var request = editedOnOrAfter.HasValue ? V1Search.NewestFirst(query) : new V1.SearchRequest { Query = query };
		await foreach (var found in V1Search.EnumerateAsync(_client, request, cancellationToken)) {
			// Everything from the first object edited before the cutoff onward is older still.
			if (editedOnOrAfter.HasValue && found.GetLastEditedDate() < editedOnOrAfter)
				yield break;

			// Search returns a data source and never its database, so the database is read once and comes first.
			if (found is DataSource dataSource) {
				var databaseID = dataSource.Parent switch {
					DatabaseParent parent => parent.DatabaseId,
					DatasourceParent parent => parent.DatabaseId,
					_ => null
				};
				if (databaseID != null && seenDatabases.Add(databaseID))
					yield return V1ObjectReader.Read<Database>(await _client.Databases.RetrieveAsync(databaseID, cancellationToken));
			}
			yield return found;
		}
	}

	/// <summary>Whether Notion could not answer, which says nothing about the object that was asked for.</summary>
	/// <param name="error">The error.</param>
	private static bool IsUnavailable(V1.NotionApiException error)
		=> (int)error.StatusCode is 429 or >= 500;
}
