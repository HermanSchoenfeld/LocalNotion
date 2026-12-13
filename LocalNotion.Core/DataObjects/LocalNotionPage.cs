// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Newtonsoft.Json;

namespace LocalNotion.Core;

public class LocalNotionPage : LocalNotionEditableResource {

	public override LocalNotionResourceType Type => LocalNotionResourceType.Page;

	/// <summary>
	/// The place of the page among the rows of its database, counted from one, as the first view of the database orders them: by the
	/// sorts of that view, or as its rows were dragged into place. A pull sets it. It is null for a page that is not a row, for a
	/// row that the first view leaves out, and while Notion has not told the order.
	/// </summary>
	[JsonProperty("sequence", NullValueHandling = NullValueHandling.Ignore)]
	public int? Sequence { get; set; }
	
}