// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// A view of a database as the official API returns it, with the pages the view shows and, when the private API was read, the version of
/// the view and how its author arranged it.
/// </summary>
public class View : V1.View, IObject, IVersionedObject {

	/// <summary>
	/// The IDs of the pages the view shows, in the view's order, after its filter and sorts. Notion's API does not return them with
	/// the view, so a pull asks for them and records them here. Null when they were not read, which leaves every page of the data
	/// source in the data source's own order.
	/// </summary>
	[JsonProperty("rows", Order = 1)]
	public string[] Rows { get; set; }

	/// <inheritdoc />
	[JsonProperty("version", Order = 2, NullValueHandling = NullValueHandling.Ignore)]
	public long? Version { get; set; }

	/// <inheritdoc />
	[JsonProperty("space_id", Order = 3, NullValueHandling = NullValueHandling.Ignore)]
	public string SpaceId { get; set; }

	/// <summary>How the author arranged the view beyond its configuration, or null when the view was read without the private API.</summary>
	[JsonProperty("format", Order = 4, NullValueHandling = NullValueHandling.Ignore)]
	public ViewFormat Format { get; set; }
}
