// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using LocalNotion.CLI;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Starts each test with no user secrets, so that a credential that one command kept does not reach the next test. The tests share the
/// temporary secrets that <see cref="LocalNotionFramework"/> sets, so a fixture with this attribute must not run beside another.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class EmptyUserSecretsAttribute : Attribute, ITestAction {

	/// <inheritdoc />
	public ActionTargets Targets => ActionTargets.Test;

	/// <inheritdoc />
	public void BeforeTest(ITest test) {
		foreach (var name in Program.UserSecrets.Names)
			Program.UserSecrets.Remove(name);
	}

	/// <inheritdoc />
	public void AfterTest(ITest test) {
	}
}
