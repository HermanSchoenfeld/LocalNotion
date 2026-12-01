// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>
/// What a projection of Notion content is for. A projection for HTML resolves links and media to addresses of the page, and one for text
/// keeps the plain words, as summaries, titles and search text need them.
/// </summary>
public enum ProjectionPurpose {

	/// <summary>The content is rendered as a page.</summary>
	Html,

	/// <summary>Only the words of the content are wanted.</summary>
	Text
}
