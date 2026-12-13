// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json;

namespace LocalNotion.Core;

/// <summary>
/// How its author arranged a view beyond what the official API tells: the order of its groups with the groups the author hid, and the
/// order rows were dragged into. Only the private API tells these, so <see cref="View.Format"/> is null on a view that was read
/// without it.
/// </summary>
public class ViewFormat {

	/// <summary>
	/// The groups of a grouped view, or the columns of a board, in the order the view shows them. Null when the view is not grouped or
	/// its author never arranged its groups, which leaves them in the order of the grouping itself.
	/// </summary>
	[JsonProperty("groups", NullValueHandling = NullValueHandling.Ignore)]
	public ViewGroupFormat[] Groups { get; set; }

	/// <summary>
	/// The IDs of the pages in the order the author dragged them into, which a view without a sort shows them in. <see cref="View.Rows"/>
	/// already follows it, since Notion applies it to a query of the view.
	/// </summary>
	[JsonProperty("manual_order", NullValueHandling = NullValueHandling.Ignore)]
	public string[] ManualOrder { get; set; }

	/// <summary>Whether no member has a value, in which case the view needs no format.</summary>
	[JsonIgnore]
	public bool IsEmpty => Groups is not { Length: > 0 } && ManualOrder is not { Length: > 0 };
}
