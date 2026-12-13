// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>
/// Finds what changed in Notion since a pull, so that the next pull visits only that. Reach it through <see cref="INotionGateway.Changes"/>.
/// </summary>
/// <remarks>
/// The official API can only search for recently edited objects, and its search index learns of an edit after a delay. The private API
/// tells the current version of every object a repository holds in one call per hundred, which finds an edit the moment it is made.
/// A gateway with both uses both.
/// </remarks>
public interface INotionChangeFinder {

	/// <summary>Finds the pages, databases and data sources that were edited or removed since a pull.</summary>
	/// <param name="known">What the repository holds, with the version it recorded of each.</param>
	/// <param name="since">When the last pull started.</param>
	/// <param name="cancellationToken">Cancels the search.</param>
	Task<NotionChangeSet> FindChangesAsync(IEnumerable<NotionKnownObject> known, DateTime since, CancellationToken cancellationToken = default);
}
