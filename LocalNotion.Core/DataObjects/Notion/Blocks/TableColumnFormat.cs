// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json;

namespace LocalNotion.Core;

/// <summary>How Notion's own application presents one column of a simple table, which only the private API tells.</summary>
public class TableColumnFormat {

	/// <summary>The width of the column in pixels, or null for the default width.</summary>
	[JsonProperty("width", NullValueHandling = NullValueHandling.Ignore)]
	public double? Width { get; set; }

	/// <summary>The colour of the column, or null for none.</summary>
	[JsonProperty("color", NullValueHandling = NullValueHandling.Ignore)]
	public string Color { get; set; }
}
