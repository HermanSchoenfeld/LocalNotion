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

/// <summary>A bookmark block of the official API, with its record version, its workspace and how Notion's own application presents it.</summary>
public class BookmarkBlock : V1.BookmarkBlock, IBlock {

	/// <summary>The address and caption of the bookmark, with the preview of the linked page when the private API was read.</summary>
	[JsonProperty("bookmark")]
	public new Info Bookmark { get => (Info)base.Bookmark; set => base.Bookmark = value; }

	/// <inheritdoc />
	[JsonProperty("version", Order = 1, NullValueHandling = NullValueHandling.Ignore)]
	public long? Version { get; set; }

	/// <inheritdoc />
	[JsonProperty("space_id", Order = 2, NullValueHandling = NullValueHandling.Ignore)]
	public string SpaceId { get; set; }

	/// <inheritdoc />
	[JsonProperty("format", Order = 3, NullValueHandling = NullValueHandling.Ignore)]
	public BlockFormat Format { get; set; }

	#region Inner Types

	/// <summary>The content of a bookmark block, with the preview that Notion shows of the linked page.</summary>
	public new class Info : V1.BookmarkBlock.Info {

		/// <summary>The title of the linked page as Notion shows it in the bookmark, which only the private API tells.</summary>
		[JsonProperty("title", Order = 1, NullValueHandling = NullValueHandling.Ignore)]
		public string Title { get; set; }

		/// <summary>The description of the linked page as Notion shows it in the bookmark, which only the private API tells.</summary>
		[JsonProperty("description", Order = 2, NullValueHandling = NullValueHandling.Ignore)]
		public string Description { get; set; }

		/// <summary>The address of the linked site's icon as Notion shows it in the bookmark, which only the private API tells.</summary>
		[JsonProperty("icon_url", Order = 3, NullValueHandling = NullValueHandling.Ignore)]
		public string IconUrl { get; set; }

		/// <summary>The address of the linked page's preview image as Notion shows it in the bookmark, which only the private API tells.</summary>
		[JsonProperty("cover_url", Order = 4, NullValueHandling = NullValueHandling.Ignore)]
		public string CoverUrl { get; set; }
	}

	#endregion
}
