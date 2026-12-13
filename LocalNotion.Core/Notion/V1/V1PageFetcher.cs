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

/// <summary>Reads pages and what they hold through Notion's official API.</summary>
/// <remarks>The official API returns the children of one block per call, so the content of a page costs a call for each block that has children.</remarks>
public class V1PageFetcher : INotionPageFetcher {
	private readonly V1.INotionClient _client;

	/// <summary>Creates the fetcher.</summary>
	/// <param name="client">The client of the official API.</param>
	public V1PageFetcher(V1.INotionClient client) {
		Guard.ArgumentNotNull(client, nameof(client));
		_client = client;
	}

	/// <inheritdoc />
	public async Task<Page> FetchPageAsync(string pageID, CancellationToken cancellationToken = default)
		=> V1ObjectReader.Read<Page>(await _client.Pages.RetrieveAsync(pageID, cancellationToken));

	/// <inheritdoc />
	public async Task<IBlock> FetchBlockAsync(string blockID, CancellationToken cancellationToken = default)
		=> V1ObjectReader.Read<IBlock>(await _client.Blocks.RetrieveAsync(blockID, cancellationToken));

	/// <inheritdoc />
	public async Task<NotionPageContent> FetchContentAsync(Page page, CancellationToken cancellationToken = default) {
		// The page is the root of the tree and the first of its objects.
		Guard.ArgumentNotNull(page, nameof(page));
		var objects = new Dictionary<string, IObject> { [page.Id] = page };
		var graph = new NotionObjectGraph { ObjectID = page.Id };
		await PopulateChildrenAsync(graph, objects, cancellationToken);
		return new NotionPageContent(page, objects, graph);
	}

	/// <inheritdoc />
	public async Task<IPropertyItemObject> FetchPropertyAsync(string pageID, string propertyID, CancellationToken cancellationToken = default) {
		// A property with one value comes whole.
		var request = new V1.RetrievePropertyItemParameters { PageId = pageID, PropertyId = propertyID };
		var item = V1ObjectReader.Read<IPropertyItemObject>(await _client.Pages.RetrievePagePropertyItemAsync(request, cancellationToken));
		if (item is not ListPropertyItem list)
			return item;

		// A property with many values comes as a list in parts, which the first part gathers.
		var values = new List<SimplePropertyItem>(list.Results);
		var part = list;
		while (part.HasMore) {
			request.StartCursor = part.NextCursor;
			part = (ListPropertyItem)V1ObjectReader.Read<IPropertyItemObject>(await _client.Pages.RetrievePagePropertyItemAsync(request, cancellationToken));
			values.AddRange(part.Results);
		}
		list.Results = values;
		return list;
	}

	// Reads the blocks below one node of the tree, and below each of them that has children of its own.
	private async Task PopulateChildrenAsync(NotionObjectGraph parent, IDictionary<string, IObject> objects, CancellationToken cancellationToken) {
		// A child page is a page of its own, so what it holds is not part of this page.
		cancellationToken.ThrowIfCancellationRequested();
		var children = new List<NotionObjectGraph>();
		await foreach (var child in FetchChildrenAsync(parent.ObjectID, cancellationToken)) {
			var node = new NotionObjectGraph { ObjectID = child.Id };
			objects[child.Id] = child;
			if (child.HasChildren && child is not ChildPageBlock)
				await PopulateChildrenAsync(node, objects, cancellationToken);
			children.Add(node);
		}
		parent.Children = children.ToArray();
	}

	// Reads the children of one block, which Notion returns in parts.
	private async IAsyncEnumerable<IBlock> FetchChildrenAsync(string blockID, [EnumeratorCancellation] CancellationToken cancellationToken) {
		var request = new V1.BlockRetrieveChildrenRequest { BlockId = blockID };
		V1.RetrieveChildrenResponse reply;
		do {
			reply = await _client.Blocks.RetrieveChildrenAsync(request, cancellationToken);
			if (reply == null)
				break;
			foreach (var child in reply.Results)
				yield return V1ObjectReader.Read<IBlock>(child);
			request.StartCursor = reply.NextCursor;
		} while (reply.HasMore);
	}
}
