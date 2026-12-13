// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>Tells what an ID names in Notion and lists what the integration can see. Reach it through <see cref="INotionGateway.Workspace"/>.</summary>
public interface INotionWorkspaceFetcher {

	/// <summary>Asks Notion whether an ID names a page or a database, when that object was last edited and whether it is in the trash.</summary>
	/// <param name="objectID">The ID to ask about.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A qualification without a resource type when the ID is not a Notion one or names neither a page nor a database.</returns>
	Task<NotionObjectQualification> QualifyObjectAsync(string objectID, CancellationToken cancellationToken = default);

	/// <summary>Lists the pages and data sources that Notion's search can see, with the database of each data source before it.</summary>
	/// <param name="query">Only the objects whose title holds this text, or null for all.</param>
	/// <param name="editedOnOrAfter">
	/// Only the objects edited at or after this time. The search then returns the most recently edited objects first and the listing stops at
	/// the first older one, so a poll reads what changed since the last one and not the whole workspace.
	/// </param>
	/// <param name="cancellationToken">Cancels the listing.</param>
	IAsyncEnumerable<IObject> FetchObjectsAsync(string query = null, DateTime? editedOnOrAfter = null, CancellationToken cancellationToken = default);
}
