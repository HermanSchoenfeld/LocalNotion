// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Threading.Tasks;
using LocalNotion.CLI;
using NUnit.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Starts the Framework as the program composes it before the tests run and ends it after them, because repositories and renderers read their
/// themes from it. A test that runs the program itself lets the program start its own.
/// </summary>
[SetUpFixture]
public sealed class LocalNotionFramework {

	private static IDisposable _started;

	/// <summary>Starts the Framework for the tests.</summary>
	[OneTimeSetUp]
	public void Start() => _started = Program.BuildFramework().Start();

	/// <summary>Ends the Framework after the tests.</summary>
	[OneTimeTearDown]
	public void End() => _started.Dispose();

	/// <summary>Runs the program with a command line, which starts and ends the Framework itself, and then starts it again for the tests.</summary>
	public static async Task<int> RunProgramAsync(params string[] line) {
		// The tests' Framework stands aside while the program runs.
		_started.Dispose();
		try {
			return await Program.Main(line);
		} finally {
			_started = Program.BuildFramework().Start();
		}
	}
}
