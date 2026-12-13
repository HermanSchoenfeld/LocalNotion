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
/// What Notion's private API knows about a page, database, data source, view or block and the official API leaves out: how often the record
/// changed and which workspace holds it. Both members are null on an object that was read without the private API.
/// </summary>
public interface IVersionedObject {

	/// <summary>
	/// The number of changes Notion has applied to the record, which grows with each one. Two readings with the same version hold the same
	/// record, which the edit time of the official API, rounded to the minute, cannot tell.
	/// </summary>
	[JsonProperty("version", NullValueHandling = NullValueHandling.Ignore)]
	long? Version { get; set; }

	/// <summary>The ID of the workspace that holds the object.</summary>
	[JsonProperty("space_id", NullValueHandling = NullValueHandling.Ignore)]
	string SpaceId { get; set; }
}
