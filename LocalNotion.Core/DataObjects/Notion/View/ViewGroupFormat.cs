// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json;

namespace LocalNotion.Core;

/// <summary>One group of a view, or one column of a board, as the author of the view arranged it.</summary>
public class ViewGroupFormat {

	/// <summary>The type of the property the view is grouped by, as the private API names it, such as <c>select</c>, <c>status</c> or <c>checkbox</c>.</summary>
	[JsonProperty("type", NullValueHandling = NullValueHandling.Ignore)]
	public string Type { get; set; }

	/// <summary>
	/// The value the pages of the group share, as text: the name of an option, or a flag. Null is the group of the pages that have
	/// no value.
	/// </summary>
	[JsonProperty("value", NullValueHandling = NullValueHandling.Ignore)]
	public string Value { get; set; }

	/// <summary>Whether the author hid the group.</summary>
	[JsonProperty("hidden", DefaultValueHandling = DefaultValueHandling.Ignore)]
	public bool Hidden { get; set; }
}
