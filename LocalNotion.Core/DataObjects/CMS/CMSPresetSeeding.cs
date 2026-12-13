// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;

namespace LocalNotion.Core;

/// <summary>What became of adding choices through a temporary row.</summary>
/// <param name="SetupPageID">The row, or an empty ID when none was created.</param>
/// <param name="SetupPageArchived">Whether the row is in the trash.</param>
/// <param name="Error">What ended the adding early, if anything did.</param>
/// <param name="CleanupError">What kept the row out of the trash, if anything did.</param>
internal sealed record CMSPresetSeeding(Guid SetupPageID, bool SetupPageArchived, Exception Error, Exception CleanupError);
