// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>Forwards every member to another view fetcher. Derive from it to add to what some of them return.</summary>
public class NotionViewFetcherDecorator : INotionViewFetcher {

	/// <summary>Wraps a view fetcher.</summary>
	/// <param name="internalFetcher">The fetcher that every member forwards to.</param>
	public NotionViewFetcherDecorator(INotionViewFetcher internalFetcher) {
		Guard.ArgumentNotNull(internalFetcher, nameof(internalFetcher));
		InternalFetcher = internalFetcher;
	}

	/// <summary>The fetcher that every member forwards to.</summary>
	protected INotionViewFetcher InternalFetcher { get; }

	/// <inheritdoc />
	public virtual Task<View> FetchViewAsync(string viewID, CancellationToken cancellationToken = default)
		=> InternalFetcher.FetchViewAsync(viewID, cancellationToken);

	/// <inheritdoc />
	public virtual Task<View[]> FetchViewsAsync(string databaseID, CancellationToken cancellationToken = default)
		=> InternalFetcher.FetchViewsAsync(databaseID, cancellationToken);

	/// <inheritdoc />
	public virtual Task<string[]> FetchViewRowsAsync(string viewID, CancellationToken cancellationToken = default)
		=> InternalFetcher.FetchViewRowsAsync(viewID, cancellationToken);
}
