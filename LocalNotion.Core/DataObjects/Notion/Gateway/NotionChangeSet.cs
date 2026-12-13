// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>What <see cref="INotionChangeFinder"/> found: the objects that changed, and the version of every held object that Notion told.</summary>
public class NotionChangeSet {

	/// <summary>The objects that changed, each once.</summary>
	public NotionChange[] Changes { get; init; } = [];

	/// <summary>
	/// The version Notion reported for each held object it could read, by ID, changed or not. A pull records them once it has brought the
	/// object up to date, and the next search compares against them. Empty when the changes were found without the private API.
	/// </summary>
	public IDictionary<string, long> Versions { get; init; } = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
}
