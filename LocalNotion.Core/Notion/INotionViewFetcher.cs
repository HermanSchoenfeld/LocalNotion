// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>
/// Reads the views of databases from Notion: the tabs of a database, each one way of showing a data source as a table, board,
/// calendar or another layout. Reach it through <see cref="INotionGateway.Views"/>.
/// </summary>
public interface INotionViewFetcher {

	/// <summary>Reads a view with its layout, filter, sorts and configuration, and without the pages it shows.</summary>
	/// <param name="viewID">The ID of the view.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<View> FetchViewAsync(string viewID, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the views of a database in the order of its tabs, each with its layout, filter, sorts and configuration, and without
	/// the pages it shows. The views that a dashboard places have no tab and follow the others.
	/// </summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<View[]> FetchViewsAsync(string databaseID, CancellationToken cancellationToken = default);

	/// <summary>Reads the IDs of the pages a view shows, in the view's order, after its filter and sorts.</summary>
	/// <param name="viewID">The ID of the view.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<string[]> FetchViewRowsAsync(string viewID, CancellationToken cancellationToken = default);
}
