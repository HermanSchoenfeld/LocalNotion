// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using V3 = Sphere10.Framework.Web.Notion.V3;

namespace LocalNotion.Core;

/// <summary>
/// Adds to the content of a page what only Notion's private API tells: the version and workspace of each block, how Notion presents
/// the page and its blocks, and the preview that Notion shows for each bookmark. The content itself comes from the wrapped fetcher.
/// </summary>
/// <remarks>The records are read before the content, so the version of a block never claims more than the block that was read after it.</remarks>
public class V3PageFetcher : NotionPageFetcherDecorator {

	// The records of the page's blocks alone: no database rows, no signed file addresses.
	private static readonly V3.GetPageOptions _recordsOnly = new() { FetchCollections = false, SignFileUrls = false, FetchRelationPages = false };

	private readonly V3Session _session;

	/// <summary>Wraps a page fetcher.</summary>
	/// <param name="internalFetcher">The fetcher that reads pages and their content.</param>
	/// <param name="session">The private API.</param>
	internal V3PageFetcher(INotionPageFetcher internalFetcher, V3Session session)
		: base(internalFetcher) {
		Guard.ArgumentNotNull(session, nameof(session));
		_session = session;
	}

	/// <inheritdoc />
	public override async Task<NotionPageContent> FetchContentAsync(Page page, CancellationToken cancellationToken = default) {
		// The private API returns the records of a whole page in a call or two.
		Guard.ArgumentNotNull(page, nameof(page));
		var records = await _session.TryAsync(
			$"reading how Notion presents page '{page.Id}'",
			client => client.GetPageAsync(page.Id, _recordsOnly, cancellationToken),
			cancellationToken
		);

		// The official API reads the content, which the records then add to.
		var content = await base.FetchContentAsync(page, cancellationToken);
		if (records != null)
			V3ObjectDecorator.Decorate(content.Objects.Values, records);
		return content;
	}
}
