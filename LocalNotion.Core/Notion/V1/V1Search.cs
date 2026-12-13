// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.CompilerServices;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>Runs a search of the official API to its end, part by part, and reads what it finds as Local Notion's model.</summary>
internal static class V1Search {

	/// <summary>The request that returns the most recently edited objects first.</summary>
	public static V1.SearchRequest NewestFirst(string query = null)
		=> new() { Query = query, Sort = new V1.SearchSort { Direction = V1.SearchDirection.Descending, Timestamp = "last_edited_time" } };

	/// <summary>Enumerates what a search finds. The caller ends the search by ending the enumeration.</summary>
	/// <param name="client">The client of the official API.</param>
	/// <param name="request">What to search for, or null for everything.</param>
	/// <param name="cancellationToken">Cancels the search.</param>
	public static async IAsyncEnumerable<IObject> EnumerateAsync(
		V1.INotionClient client, V1.SearchRequest request, [EnumeratorCancellation] CancellationToken cancellationToken
	) {
		// Notion returns the results in parts, each with the cursor of the next.
		request ??= new V1.SearchRequest();
		V1.SearchResponse reply;
		do {
			cancellationToken.ThrowIfCancellationRequested();
			reply = await client.Search.SearchAsync(request, cancellationToken);
			foreach (var found in reply.Results)
				yield return V1ObjectReader.ReadObject(found);
			request.StartCursor = reply.NextCursor;
		} while (reply.HasMore);
	}
}
