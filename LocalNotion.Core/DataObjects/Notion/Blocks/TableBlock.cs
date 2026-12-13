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

/// <summary>A table block of the official API, with its record version, its workspace and how Notion's own application presents it.</summary>
public class TableBlock : V1.TableBlock, IBlock {

	/// <summary>The shape of the table, with the format of its columns when the private API was read.</summary>
	[JsonProperty("table")]
	public new Info Table { get => (Info)base.Table; set => base.Table = value; }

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

	/// <summary>The content of a table block, with the format of each column.</summary>
	public new class Info : V1.TableBlock.Info {

		/// <summary>The width and colour of each column from left to right, which only the private API tells.</summary>
		[JsonProperty("columns", Order = 1, NullValueHandling = NullValueHandling.Ignore)]
		public TableColumnFormat[] Columns { get; set; }
	}

	#endregion
}
