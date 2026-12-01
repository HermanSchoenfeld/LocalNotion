// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.Serialization;

namespace LocalNotion.Core;

public enum CMSPageType {

	[EnumMember(Value = "header")]
	Header,

	[EnumMember(Value = "navbar")]
	NavBar,

	[EnumMember(Value = "page")]
	Page,

	[EnumMember(Value = "section")]
	Section,

	[EnumMember(Value = "gallery")]
	Gallery,

	[EnumMember(Value = "footer")]
	Footer,

	[EnumMember(Value = "internal")]
	Internal,

	/// <summary>A page of a library, which shows its topics and pages beside every one of them.</summary>
	[EnumMember(Value = "library")]
	Library,
}