// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Net;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// Reads the views of databases through Notion's official API, which tells the layout, filter, sorts and configuration of a view and
/// answers a query of the view with its pages in the view's order.
/// </summary>
public class V1ViewFetcher : INotionViewFetcher {
	// The most pages Notion returns in one part of a view query.
	private const int ViewQueryPageSize = 100;

	private readonly V1.INotionClient _client;

	/// <summary>Creates the fetcher.</summary>
	/// <param name="client">The client of the official API.</param>
	public V1ViewFetcher(V1.INotionClient client) {
		Guard.ArgumentNotNull(client, nameof(client));
		_client = client;
	}

	/// <inheritdoc />
	public async Task<View> FetchViewAsync(string viewID, CancellationToken cancellationToken = default)
		=> V1ObjectReader.Read<View>(await _client.Views.RetrieveAsync(viewID, cancellationToken));

	/// <inheritdoc />
	public async Task<View[]> FetchViewsAsync(string databaseID, CancellationToken cancellationToken = default) {
		// Notion lists the views of a database as references, in parts, each with the cursor of the next.
		var references = new List<V1.View>();
		var request = new V1.ListViewsRequest { DatabaseId = databaseID };
		V1.PaginatedList<V1.View> reply;
		do {
			cancellationToken.ThrowIfCancellationRequested();
			reply = await _client.Views.ListAsync(request, cancellationToken);
			references.AddRange(reply.Results.ToEmptyIfNull());
			request.StartCursor = reply.NextCursor;
		} while (reply.HasMore);

		// A reference holds the ID alone, so each view is read by itself.
		var views = new List<View>();
		foreach (var reference in references) {
			cancellationToken.ThrowIfCancellationRequested();
			views.Add(await FetchViewAsync(reference.Id, cancellationToken));
		}

		// Notion leaves the views that a dashboard places out of the list, and the rows of the dashboard name them. They follow the listed views.
		var known = views.Select(view => view.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var placed = views.Select(view => view.Configuration).OfType<DashboardViewConfiguration>()
			.SelectMany(dashboard => dashboard.Rows.ToEmptyIfNull())
			.SelectMany(row => row?.Widgets ?? [])
			.Select(widget => widget?.ViewId)
			.Where(viewID => !string.IsNullOrWhiteSpace(viewID))
			.ToArray();
		foreach (var viewID in placed) {
			cancellationToken.ThrowIfCancellationRequested();
			if (!known.Add(viewID))
				continue;
			try {
				views.Add(await FetchViewAsync(viewID, cancellationToken));
			} catch (V1.NotionApiException error) when (error.StatusCode == HttpStatusCode.NotFound) {
				// A dashboard can name a view that Notion no longer has. Its place stays empty and the other views are read.
			}
		}
		return views.ToArray();
	}

	/// <inheritdoc />
	public async Task<string[]> FetchViewRowsAsync(string viewID, CancellationToken cancellationToken = default) {
		// A query of the view lists its pages in the view's order. Notion keeps the query, and its reply holds the first part.
		var query = await _client.Views.CreateQueryAsync(new V1.CreateViewQueryRequest { ViewId = viewID, PageSize = ViewQueryPageSize }, cancellationToken);
		var rows = query.Results.ToEmptyIfNull().Select(page => page.Id).ToList();
		try {
			// The further parts are read from the kept query.
			var cursor = query.NextCursor;
			var more = query.HasMore;
			while (more) {
				cancellationToken.ThrowIfCancellationRequested();
				var part = await _client.Views.GetQueryResultsAsync(
					new V1.GetViewQueryResultsRequest { ViewId = viewID, QueryId = query.Id, StartCursor = cursor, PageSize = ViewQueryPageSize },
					cancellationToken
				);
				rows.AddRange(part.Results.ToEmptyIfNull().Select(page => page.Id));
				cursor = part.NextCursor;
				more = part.HasMore;
			}
		} finally {
			// The query is not needed again. One that cannot be deleted expires by itself, so a failure here is no failure of the read.
			await _client.Views.DeleteQueryAsync(new V1.DeleteViewQueryRequest { ViewId = viewID, QueryId = query.Id }, CancellationToken.None).IgnoringExceptions();
		}
		return rows.ToArray();
	}
}
