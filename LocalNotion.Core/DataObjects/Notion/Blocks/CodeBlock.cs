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

/// <summary>A code block of the official API, with its record version, its workspace and how Notion's own application presents it.</summary>
public class CodeBlock : V1.CodeBlock, IBlock {

	/// <summary>The text, language and caption of the code, with whether its lines wrap when the private API was read.</summary>
	[JsonProperty("code")]
	public new Info Code { get => (Info)base.Code; set => base.Code = value; }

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

	/// <summary>The content of a code block, with whether Notion wraps its lines.</summary>
	public new class Info : V1.CodeBlock.Info {

		/// <summary>Whether long lines wrap in Notion's own application, which only the private API tells.</summary>
		[JsonProperty("wrap", Order = 1, NullValueHandling = NullValueHandling.Ignore)]
		public bool? Wrap { get; set; }
	}

	#endregion
}
