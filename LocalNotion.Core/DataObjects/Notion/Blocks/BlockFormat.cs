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
/// How Notion's own application presents a block: the size and alignment the author gave an image, video, embed or file, and the address
/// an embed shows. Only the private API tells these, so <see cref="IBlock.Format"/> is null on a block that was read without it.
/// </summary>
public class BlockFormat {

	/// <summary>The width of the block in pixels.</summary>
	[JsonProperty("width", NullValueHandling = NullValueHandling.Ignore)]
	public double? Width { get; set; }

	/// <summary>The height of the block in pixels.</summary>
	[JsonProperty("height", NullValueHandling = NullValueHandling.Ignore)]
	public double? Height { get; set; }

	/// <summary>The height of the block divided by its width.</summary>
	[JsonProperty("aspect_ratio", NullValueHandling = NullValueHandling.Ignore)]
	public double? AspectRatio { get; set; }

	/// <summary>Whether the block spans the window.</summary>
	[JsonProperty("full_width", NullValueHandling = NullValueHandling.Ignore)]
	public bool? FullWidth { get; set; }

	/// <summary>Whether the block spans the text column of the page.</summary>
	[JsonProperty("page_width", NullValueHandling = NullValueHandling.Ignore)]
	public bool? PageWidth { get; set; }

	/// <summary>Whether the block keeps its proportions when its width changes.</summary>
	[JsonProperty("preserve_scale", NullValueHandling = NullValueHandling.Ignore)]
	public bool? PreserveScale { get; set; }

	/// <summary>Where the block sits in its column: <c>left</c>, <c>center</c> or <c>right</c>.</summary>
	[JsonProperty("alignment", NullValueHandling = NullValueHandling.Ignore)]
	public string Alignment { get; set; }

	/// <summary>The address Notion shows for an embed or video, which can differ from the one the author pasted.</summary>
	[JsonProperty("display_source", NullValueHandling = NullValueHandling.Ignore)]
	public string DisplaySource { get; set; }

	/// <summary>Whether no member has a value, in which case the block needs no format.</summary>
	[JsonIgnore]
	public bool IsEmpty
		=> Width is null && Height is null && AspectRatio is null && FullWidth is null && PageWidth is null && PreserveScale is null && Alignment is null
			&& DisplaySource is null;
}
