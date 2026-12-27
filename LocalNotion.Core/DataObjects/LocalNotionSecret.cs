// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.Serialization;

namespace LocalNotion.Core;

/// <summary>
/// A credential that Local Notion keeps in the user's secrets, under the name its <see cref="EnumMemberAttribute"/> gives, which is also the
/// name of the registry member it was kept in before.
/// </summary>
public enum LocalNotionSecret {

	/// <summary>The API key of the Notion integration that pulls read the official API with.</summary>
	[EnumMember(Value = Constants.NotionApiKeySecretName)]
	NotionApiKey,

	/// <summary>The <c>token_v2</c> cookie of a signed-in Notion user, with which pulls read Notion's private API as well.</summary>
	[EnumMember(Value = Constants.NotionTokenV2SecretName)]
	NotionTokenV2
}
