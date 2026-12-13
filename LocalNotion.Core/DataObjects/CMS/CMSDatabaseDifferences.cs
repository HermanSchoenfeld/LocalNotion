// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Linq;

namespace LocalNotion.Core;

/// <summary>What a Notion database lacks to be a CMS database, and what it has in another form. Further properties and choices are its own.</summary>
public sealed record CMSDatabaseDifferences {

	/// <summary>The names of the properties it lacks.</summary>
	public string[] MissingProperties { get; init; } = Array.Empty<string>();

	/// <summary>The choices that its select and multi-select properties lack.</summary>
	public CMSMissingOptions[] MissingOptions { get; init; } = Array.Empty<CMSMissingOptions>();

	/// <summary>What only its owner can change, such as a property of another type, as a sentence each.</summary>
	public string[] Incompatibilities { get; init; } = Array.Empty<string>();

	/// <summary>Whether it is a complete CMS database.</summary>
	public bool IsCompliant => MissingProperties.Length == 0 && MissingOptions.Length == 0 && Incompatibilities.Length == 0;

	/// <summary>What is missing here and is no longer missing in a later comparison.</summary>
	public CMSDatabaseDifferences ResolvedIn(CMSDatabaseDifferences later)
		=> new() {
			MissingProperties = MissingProperties.Except(later.MissingProperties).ToArray(),
			MissingOptions = MissingOptions
				.Select(missing => missing with { Options = missing.Options.Except(later.OptionsMissingOf(missing.Property)).ToArray() })
				.Where(missing => missing.Options.Length > 0)
				.ToArray()
		};

	private string[] OptionsMissingOf(string property)
		=> MissingOptions.FirstOrDefault(missing => missing.Property == property)?.Options ?? Array.Empty<string>();
}
