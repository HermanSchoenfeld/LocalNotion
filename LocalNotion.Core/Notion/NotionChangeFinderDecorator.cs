// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>Forwards the search for changes to another change finder. Derive from it to add to what it finds.</summary>
public class NotionChangeFinderDecorator : INotionChangeFinder {

	/// <summary>Wraps a change finder.</summary>
	/// <param name="internalFinder">The finder that the search forwards to.</param>
	public NotionChangeFinderDecorator(INotionChangeFinder internalFinder) {
		Guard.ArgumentNotNull(internalFinder, nameof(internalFinder));
		InternalFinder = internalFinder;
	}

	/// <summary>The finder that the search forwards to.</summary>
	protected INotionChangeFinder InternalFinder { get; }

	/// <inheritdoc />
	public virtual Task<NotionChangeSet> FindChangesAsync(IEnumerable<NotionKnownObject> known, DateTime since, CancellationToken cancellationToken = default)
		=> InternalFinder.FindChangesAsync(known, since, cancellationToken);
}
