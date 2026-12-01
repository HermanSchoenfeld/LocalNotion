// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Notion.Client;

namespace LocalNotion.CLI;

/// <summary>
/// What a command line asks of the program, as <see cref="Program.ParseCommandLineArguments"/> reads it: a command with its arguments, the help
/// of a command, the version, or nothing that can be run. Reading a line runs nothing.
/// </summary>
public sealed class CommandLineRequest {

	/// <summary>Whether the line names a command, asks for help or the version, or cannot be read.</summary>
	public CommandLineRequestType Type { get; init; }

	/// <summary>The arguments of the command that the line names, and null for every other request.</summary>
	public Program.CommandArgumentsBase Arguments { get; init; }

	/// <summary>Why the line cannot be read. Empty unless the request is <see cref="CommandLineRequestType.Invalid"/>.</summary>
	public string[] Errors { get; init; } = [];

	/// <summary>The help of the command that the line reached, or the version line. Null for a command.</summary>
	public string Text { get; init; }

	/// <summary>Whether the line names a command that can be run.</summary>
	public bool IsParsed => Type == CommandLineRequestType.Command;

	/// <summary>Runs the command with the factory of Notion clients that the CMS commands use, and returns its exit code.</summary>
	internal Func<Func<string, INotionClient>, Task<int>> Execute { get; init; }
}
