// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using Newtonsoft.Json;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>A transcription block of the official API, with its record version, its workspace and how Notion's own application presents it.</summary>
[Obsolete("Use MeetingNotesBlock instead. The 'transcription' block type was renamed to 'meeting_notes' in Notion API version 2026-03-11.")]
public class TranscriptionBlock : V1.TranscriptionBlock, IBlock {

	/// <inheritdoc />
	[JsonProperty("version", Order = 1, NullValueHandling = NullValueHandling.Ignore)]
	public long? Version { get; set; }

	/// <inheritdoc />
	[JsonProperty("space_id", Order = 2, NullValueHandling = NullValueHandling.Ignore)]
	public string SpaceId { get; set; }

	/// <inheritdoc />
	[JsonProperty("format", Order = 3, NullValueHandling = NullValueHandling.Ignore)]
	public BlockFormat Format { get; set; }
}
