// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>The kinds of Notion object whose changes a pull follows.</summary>
public enum NotionObjectKind {

	/// <summary>A page.</summary>
	Page,

	/// <summary>A database, which shows data sources.</summary>
	Database,

	/// <summary>A data source, which holds the properties and rows of a database.</summary>
	DataSource,

	/// <summary>A view of a database, which shows a data source in one layout.</summary>
	View
}
