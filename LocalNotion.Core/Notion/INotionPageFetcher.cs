// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>Reads pages and what they hold from Notion. Reach it through <see cref="INotionGateway.Pages"/>.</summary>
public interface INotionPageFetcher {

	/// <summary>Reads a page without its content.</summary>
	/// <param name="pageID">The ID of the page.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<Page> FetchPageAsync(string pageID, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads one block without its children. Notion answers for the ID of a page or database too, with its child page or child database block.
	/// </summary>
	/// <param name="blockID">The ID of the block.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<IBlock> FetchBlockAsync(string blockID, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the content of a page: every block below it to any depth. A child page and a child database are blocks of the content, and
	/// what they hold is not.
	/// </summary>
	/// <param name="page">The page, as <see cref="FetchPageAsync"/> returned it.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<NotionPageContent> FetchContentAsync(Page page, CancellationToken cancellationToken = default);

	/// <summary>Reads one property of a page in full. Notion returns a property with many values in parts, which are joined.</summary>
	/// <param name="pageID">The ID of the page.</param>
	/// <param name="propertyID">The ID of the property.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	Task<IPropertyItemObject> FetchPropertyAsync(string pageID, string propertyID, CancellationToken cancellationToken = default);
}
