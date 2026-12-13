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
/// How Notion's own application presents a page: its width, text size, font and the position of its cover. Only the private API tells
/// these, so <see cref="Page.Format"/> is null on a page that was read without it.
/// </summary>
public class PageFormat {

	/// <summary>Whether the page uses the full width of the window.</summary>
	[JsonProperty("full_width", NullValueHandling = NullValueHandling.Ignore)]
	public bool? FullWidth { get; set; }

	/// <summary>Whether the page uses the small text size.</summary>
	[JsonProperty("small_text", NullValueHandling = NullValueHandling.Ignore)]
	public bool? SmallText { get; set; }

	/// <summary>The font of the page, <c>serif</c> or <c>mono</c>, or null for the default font.</summary>
	[JsonProperty("font", NullValueHandling = NullValueHandling.Ignore)]
	public string Font { get; set; }

	/// <summary>
	/// Which part of the cover image shows when the banner is less tall than the image, as Notion records it: 1 keeps the top of the
	/// image in view, 0 its bottom and 0.5 its middle.
	/// </summary>
	[JsonProperty("cover_position", NullValueHandling = NullValueHandling.Ignore)]
	public double? CoverPosition { get; set; }

	/// <summary>
	/// Which part of the cover image shows on the card of the page in a gallery or a board, counted as <see cref="CoverPosition"/> is.
	/// The author sets it on a card, apart from the position of the banner.
	/// </summary>
	[JsonProperty("card_cover_position", NullValueHandling = NullValueHandling.Ignore)]
	public double? CardCoverPosition { get; set; }

	/// <summary>Whether no member has a value, in which case the page needs no format.</summary>
	[JsonIgnore]
	public bool IsEmpty => FullWidth is null && SmallText is null && Font is null && CoverPosition is null && CardCoverPosition is null;
}
