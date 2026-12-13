// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>Forwards every member to another page fetcher. Derive from it to add to what some of them return.</summary>
public class NotionPageFetcherDecorator : INotionPageFetcher {

	/// <summary>Wraps a page fetcher.</summary>
	/// <param name="internalFetcher">The fetcher that every member forwards to.</param>
	public NotionPageFetcherDecorator(INotionPageFetcher internalFetcher) {
		Guard.ArgumentNotNull(internalFetcher, nameof(internalFetcher));
		InternalFetcher = internalFetcher;
	}

	/// <summary>The fetcher that every member forwards to.</summary>
	protected INotionPageFetcher InternalFetcher { get; }

	/// <inheritdoc />
	public virtual Task<Page> FetchPageAsync(string pageID, CancellationToken cancellationToken = default)
		=> InternalFetcher.FetchPageAsync(pageID, cancellationToken);

	/// <inheritdoc />
	public virtual Task<IBlock> FetchBlockAsync(string blockID, CancellationToken cancellationToken = default)
		=> InternalFetcher.FetchBlockAsync(blockID, cancellationToken);

	/// <inheritdoc />
	public virtual Task<NotionPageContent> FetchContentAsync(Page page, CancellationToken cancellationToken = default)
		=> InternalFetcher.FetchContentAsync(page, cancellationToken);

	/// <inheritdoc />
	public virtual Task<IPropertyItemObject> FetchPropertyAsync(string pageID, string propertyID, CancellationToken cancellationToken = default)
		=> InternalFetcher.FetchPropertyAsync(pageID, propertyID, cancellationToken);
}
