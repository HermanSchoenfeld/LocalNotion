// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;

namespace LocalNotion.Core;

/// <summary>Something that a pull could not download or render, and went on without.</summary>
/// <param name="Description">What failed, as a sentence.</param>
/// <param name="Error">Why it failed.</param>
public sealed record PullFailure(string Description, Exception Error);
