// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>Reads data sources and their rows from Notion. Reach it through <see cref="INotionGateway.DataSources"/>.</summary>
public interface INotionDataSourceFetcher {

	/// <summary>Reads a data source, which holds the properties of its rows, without the rows.</summary>
	/// <param name="dataSourceID">The ID of the data source.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<DataSource> FetchDataSourceAsync(string dataSourceID, CancellationToken cancellationToken = default);

	/// <summary>Reads the rows of a data source, each a page without its content, as Notion returns them part by part.</summary>
	/// <param name="dataSourceID">The ID of the data source.</param>
	/// <param name="editedOnOrAfter">Only the rows edited at or after this time, or null for every row.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	IAsyncEnumerable<Page> FetchRowsAsync(string dataSourceID, DateTime? editedOnOrAfter = null, CancellationToken cancellationToken = default);
}
