// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>The preset choices that a property of a CMS database lacks.</summary>
/// <param name="Property">The name of the property.</param>
/// <param name="Options">The names of the choices.</param>
public sealed record CMSMissingOptions(string Property, string[] Options);
