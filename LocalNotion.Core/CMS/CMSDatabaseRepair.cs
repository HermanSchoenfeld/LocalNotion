// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>What a repair of a CMS database did.</summary>
/// <param name="Added">The properties and choices it added.</param>
/// <param name="Remaining">What its owner has to change.</param>
public sealed record CMSDatabaseRepair(CMSDatabaseDifferences Added, CMSDatabaseDifferences Remaining);
