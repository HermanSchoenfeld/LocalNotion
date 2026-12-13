// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>Reads databases through Notion's official API.</summary>
public class V1DatabaseFetcher : INotionDatabaseFetcher {
	private readonly V1.INotionClient _client;

	/// <summary>Creates the fetcher.</summary>
	/// <param name="client">The client of the official API.</param>
	public V1DatabaseFetcher(V1.INotionClient client) {
		Guard.ArgumentNotNull(client, nameof(client));
		_client = client;
	}

	/// <inheritdoc />
	public async Task<Database> FetchDatabaseAsync(string databaseID, CancellationToken cancellationToken = default)
		=> V1ObjectReader.Read<Database>(await _client.Databases.RetrieveAsync(databaseID, cancellationToken));
}
