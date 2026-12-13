// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.CompilerServices;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>Reads data sources and their rows through Notion's official API.</summary>
public class V1DataSourceFetcher : INotionDataSourceFetcher {
	private readonly V1.INotionClient _client;

	/// <summary>Creates the fetcher.</summary>
	/// <param name="client">The client of the official API.</param>
	public V1DataSourceFetcher(V1.INotionClient client) {
		Guard.ArgumentNotNull(client, nameof(client));
		_client = client;
	}

	/// <inheritdoc />
	public async Task<DataSource> FetchDataSourceAsync(string dataSourceID, CancellationToken cancellationToken = default)
		=> V1ObjectReader.Read<DataSource>(
			await _client.DataSources.RetrieveAsync(new V1.RetrieveDataSourceRequest { DataSourceId = dataSourceID }, cancellationToken)
		);

	/// <inheritdoc />
	public async IAsyncEnumerable<Page> FetchRowsAsync(
		string dataSourceID, DateTime? editedOnOrAfter = null, [EnumeratorCancellation] CancellationToken cancellationToken = default
	) {
		// Notion returns the rows in parts, each with the cursor of the next. A row of a data source is a page.
		var request = new V1.QueryDataSourceRequest {
			DataSourceId = dataSourceID,
			Filter = editedOnOrAfter.HasValue ? new V1.TimestampLastEditedTimeFilter(onOrAfter: editedOnOrAfter) : null
		};
		V1.QueryDataSourceResponse reply;
		do {
			cancellationToken.ThrowIfCancellationRequested();
			reply = await _client.DataSources.QueryAsync(request, cancellationToken);
			foreach (var row in reply.Results)
				yield return (Page)V1ObjectReader.ReadObject(row);
			request.StartCursor = reply.NextCursor;
		} while (reply.HasMore);
	}
}
