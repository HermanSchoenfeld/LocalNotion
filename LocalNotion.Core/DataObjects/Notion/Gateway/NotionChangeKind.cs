// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>What happened to an object that <see cref="INotionChangeFinder"/> reports.</summary>
public enum NotionChangeKind {

	/// <summary>The object was edited, moved or put in the trash. <see cref="NotionChange.Object"/> holds it as it is now.</summary>
	Edited,

	/// <summary>The object is gone: Notion's records say it is in the trash and the official API no longer returns it.</summary>
	Removed
}
