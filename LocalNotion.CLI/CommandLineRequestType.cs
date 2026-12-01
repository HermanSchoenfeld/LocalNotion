// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.CLI;

/// <summary>The kinds of request that a command line can make of the program.</summary>
public enum CommandLineRequestType {

	/// <summary>The line names a command and its options are valid.</summary>
	Command,

	/// <summary>The line asks for the help of the program or of one command.</summary>
	Help,

	/// <summary>The line asks for the version.</summary>
	Version,

	/// <summary>The line names no command, or has an option or a value that the command does not accept.</summary>
	Invalid
}
