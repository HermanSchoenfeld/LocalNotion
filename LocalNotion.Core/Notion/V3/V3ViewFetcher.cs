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
/// Adds to a view what only Notion's private API tells: its version and workspace, the order its author gave its groups with the
/// groups the author hid, and the order rows were dragged into. It also puts the views of a database in the order of its tabs, which
/// the block of the database names. The views themselves come from the wrapped fetcher.
/// </summary>
/// <remarks>The records are read before the views, so the version of a view never claims more than the view that was read after it.</remarks>
public class V3ViewFetcher : NotionViewFetcherDecorator {
	private readonly V3Session _session;

	/// <summary>Wraps a view fetcher.</summary>
	/// <param name="internalFetcher">The fetcher that reads views and the pages they show.</param>
	/// <param name="session">The private API.</param>
	internal V3ViewFetcher(INotionViewFetcher internalFetcher, V3Session session)
		: base(internalFetcher) {
		Guard.ArgumentNotNull(session, nameof(session));
		_session = session;
	}

	/// <inheritdoc />
	public override async Task<View> FetchViewAsync(string viewID, CancellationToken cancellationToken = default) {
		// The record of the view is read first, then the view, which the record adds to.
		var records = await ReadRecordsAsync([viewID], cancellationToken);
		var view = await base.FetchViewAsync(viewID, cancellationToken);
		if (view != null && records?.GetCollectionView(view.Id) is { } record)
			V3ObjectDecorator.Decorate(view, record);
		return view;
	}

	/// <inheritdoc />
	public override async Task<View[]> FetchViewsAsync(string databaseID, CancellationToken cancellationToken = default) {
		// The block of the database names its views in the order of their tabs, and their records are read by those names.
		var database = await _session.TryAsync(
			$"reading which views database '{databaseID}' has",
			client => client.GetBlocksAsync([databaseID], cancellationToken),
			cancellationToken
		);
		var tabs = database?.RecordMap?.GetBlock(databaseID)?.ViewIds;
		var records = tabs is { Length: > 0 } ? await ReadRecordsAsync(tabs, cancellationToken) : null;

		// The official API reads the views. Without records they stay as it returned them.
		var views = await base.FetchViewsAsync(databaseID, cancellationToken);
		if (records is null)
			return views;
		foreach (var view in views) {
			if (records.GetCollectionView(view.Id) is { } record)
				V3ObjectDecorator.Decorate(view, record);
		}

		// The views follow their tabs. One that the block does not name keeps its place after those it names.
		var places = tabs.Select((id, index) => (id, index)).ToLookup(tab => tab.id, tab => tab.index, StringComparer.OrdinalIgnoreCase);
		return views.OrderBy(view => places[view.Id].DefaultIfEmpty(int.MaxValue).First()).ToArray();
	}

	// Reads the records of views by ID, or null when the private API cannot be asked.
	private async Task<V3.RecordMap> ReadRecordsAsync(string[] viewIDs, CancellationToken cancellationToken)
		=> (await _session.TryAsync(
			"reading how the authors of views arranged them",
			client => client.GetCollectionViewsAsync(viewIDs, cancellationToken),
			cancellationToken
		))?.RecordMap;
}
