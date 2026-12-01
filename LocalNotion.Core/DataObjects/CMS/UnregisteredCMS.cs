// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using Newtonsoft.Json;

namespace LocalNotion.Core;

/// <summary>The CMS database that a repository published before it was unregistered, with the pages of its website.</summary>
public class UnregisteredCMS {

	/// <summary>The CMS database.</summary>
	[JsonProperty("database")]
	public string Database { get; set; }

	/// <summary>The website pages, as they were.</summary>
	[JsonProperty("items")]
	public CMSItem[] Items { get; set; } = Array.Empty<CMSItem>();
}
