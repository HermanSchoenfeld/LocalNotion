// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>
/// Reads databases from Notion. Reach it through <see cref="INotionGateway.Databases"/>. The views of a database are read through
/// <see cref="INotionGateway.Views"/>.
/// </summary>
public interface INotionDatabaseFetcher {

	/// <summary>Reads a database, which names its data sources, without their rows.</summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<Database> FetchDatabaseAsync(string databaseID, CancellationToken cancellationToken = default);
}
