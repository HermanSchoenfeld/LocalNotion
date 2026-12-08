// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Notion.Client;

namespace LocalNotion.Core;

/// <summary>
/// Pulls everything: every row of a database and every child page and child database of a page, each compared with Notion one by one. It finds every
/// change, including moves and deletions that leave no edit time behind, at the cost of a request or more per page.
/// </summary>
public class StandardSyncOrchestrator : SyncOrchestratorBase {

	public StandardSyncOrchestrator(INotionClient notionClient, ILocalNotionRepository repository, IBookmarkBuilder bookmarkBuilder = null)
		: base(notionClient, repository, bookmarkBuilder) {
	}

	/// <inheritdoc />
	protected override Task<LocalNotionResource[]> PullDatabaseAsync(
		string databaseID, DateTime? knownNotionLastEditTime, DownloadOptions options, CancellationToken cancellationToken
	) => DownloadDatabaseContentAsync(databaseID, knownNotionLastEditTime, options, cancellationToken);

	/// <inheritdoc />
	protected override bool ShouldDownloadChild(string childID) => true;

}
