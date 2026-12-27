// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.IO;
using System.Threading.Tasks;
using LocalNotion.CLI;
using NUnit.Framework;
using Sphere10.Framework;
using Sphere10.Framework.Application;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Starts the Framework as the program composes it before the tests run and ends it after them, because repositories and renderers read their
/// themes from it. A test that runs the program itself lets the program start its own.
/// </summary>
[SetUpFixture]
public sealed class LocalNotionFramework {

	private static IDisposable _started;
	private static string _secretsFolder;

	/// <summary>
	/// Starts the Framework for the tests, with user secrets in a temporary folder, so that no test reads or changes the secrets of the person
	/// who runs them.
	/// </summary>
	[OneTimeSetUp]
	public void Start() {
		_secretsFolder = Tools.FileSystem.GetTempEmptyDirectory(true);
		Program.UserSecrets = new UserSettingsSecrets(new PlainSettingsProvider(_secretsFolder));
		_started = Program.BuildFramework().Start();
	}

	/// <summary>Ends the Framework after the tests and deletes their user secrets.</summary>
	[OneTimeTearDown]
	public void End() {
		_started.Dispose();
		Program.UserSecrets = null;
		Directory.Delete(_secretsFolder, true);
	}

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

	// Keeps settings records as they are, because the test host carries no application secret to encrypt the key of the user secrets with.
	private sealed class PlainSettingsProvider(string directory) : DirectoryFileSettingsProvider(directory) {
		public override bool EncryptSettings => false;
	}
}
