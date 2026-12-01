// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;

namespace LocalNotion.Core;

/// <summary>Reports that the choices of a CMS database could not all be added, and what became of the temporary row that adds them.</summary>
public sealed class CMSDatabaseRepairException : Exception {

	/// <summary>Creates the report.</summary>
	/// <param name="setupPageID">The temporary row, or an empty ID when none was created.</param>
	/// <param name="setupPageArchived">Whether the row is in the trash.</param>
	/// <param name="error">What ended the adding or kept the row out of the trash.</param>
	public CMSDatabaseRepairException(Guid setupPageID, bool setupPageArchived, Exception error)
		: base("The choices of the CMS database could not all be added.", error) {
		SetupPageID = setupPageID;
		SetupPageArchived = setupPageArchived;
	}

	/// <summary>The temporary row, or an empty ID when none was created.</summary>
	public Guid SetupPageID { get; }

	/// <summary>Whether the row is in the trash.</summary>
	public bool SetupPageArchived { get; }
}
