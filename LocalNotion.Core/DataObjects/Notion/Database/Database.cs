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

/// <summary>A database of the official API, with its views, its record version and its workspace.</summary>
public class Database : V1.Database, IObject, IVersionedObject {

	/// <summary>
	/// The views of the database, in the order of its tabs, each with the pages it shows. Notion returns views apart from the database,
	/// so a pull reads them and records them here. Null when they were never read, which is not a database without views.
	/// </summary>
	[JsonProperty("views", Order = 1, NullValueHandling = NullValueHandling.Ignore)]
	public View[] Views { get; set; }

	/// <inheritdoc />
	[JsonProperty("version", Order = 2, NullValueHandling = NullValueHandling.Ignore)]
	public long? Version { get; set; }

	/// <inheritdoc />
	[JsonProperty("space_id", Order = 3, NullValueHandling = NullValueHandling.Ignore)]
	public string SpaceId { get; set; }
}
