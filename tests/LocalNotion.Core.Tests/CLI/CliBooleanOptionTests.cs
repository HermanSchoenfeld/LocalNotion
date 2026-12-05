// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using LocalNotion.CLI;
using NUnit.Framework;

namespace LocalNotion.Core.Tests;

[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class CliBooleanOptionTests {

	[TestCase("pull")]
	[TestCase("sync")]
	[TestCase("render")]
	public void OmittedOptionsPreserveEnabledDefaults(string verb) {
		var result = Parse(verb, "--all");
		Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors));
		Assert.That(GetBoolean(result.Command, "fault-tolerant"), Is.True);
		if (verb != "render")
			Assert.That(GetBoolean(result.Command, "render"), Is.True);
	}

	[TestCase("pull", "render")]
	[TestCase("pull", "fault-tolerant")]
	[TestCase("sync", "render")]
	[TestCase("sync", "fault-tolerant")]
	[TestCase("render", "fault-tolerant")]
	public void BareOptionsRemainEnabled(string verb, string option) {
		var result = Parse(verb, "--all", "--" + option);
		Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors));
		Assert.That(GetBoolean(result.Command, option), Is.True);
	}

	[TestCaseSource(nameof(ExplicitBooleanCases))]
	public void ExplicitBooleanValuesAreHonored(string verb, string option, bool enabled, bool inline) {
		var value = enabled.ToString().ToLowerInvariant();
		var result = Parse(inline ? [verb, "--all", "--" + option + "=" + value] : [verb, "--all", "--" + option, value]);
		Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors));
		Assert.That(GetBoolean(result.Command, option), Is.EqualTo(enabled));
	}

	[TestCaseSource(nameof(InvalidBooleanCases))]
	public void InvalidBooleanValuesAreRejected(string verb, string option, bool inline) {
		var result = Parse(inline ? [verb, "--all", "--" + option + "=maybe"] : [verb, "--all", "--" + option, "maybe"]);
		Assert.That(result.Succeeded, Is.False);
	}

	[TestCase("pull")]
	[TestCase("sync")]
	public void BothFalseFlagsAreHonoredTogetherWithAnObjectList(string verb) {
		var result = Parse(verb, "--objects", "b237ceef-1796-40ec-ac03-ad71cbe954c6", "--render", "false", "--fault-tolerant", "false");
		Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors));
		Assert.That(GetBoolean(result.Command, "render"), Is.False);
		Assert.That(GetBoolean(result.Command, "fault-tolerant"), Is.False);
	}

	[TestCase("pull")]
	[TestCase("sync")]
	public void AdjacentBareOptionsRemainEnabled(string verb) {
		var result = Parse(verb, "--all", "--render", "--fault-tolerant", "--force");
		Assert.That(result.Succeeded, Is.True, string.Join(" ", result.Errors));
		Assert.That(GetBoolean(result.Command, "render"), Is.True);
		Assert.That(GetBoolean(result.Command, "fault-tolerant"), Is.True);
		Assert.That(((Program.PullRepositoryCommandArguments)result.Command).Force, Is.True);
	}

	/// <summary>Words after the option terminator are not read as options. A pull takes no other words, so the line is refused.</summary>
	[Test]
	public void WordsAfterTheOptionTerminatorAreNotReadAsOptions() {
		var result = Parse("pull", "--all", "--", "--render", "false", "--fault-tolerant", "false");
		Assert.That(result.Succeeded, Is.False);
		Assert.That(result.Errors, Has.Some.Contains("--render"));
	}

	private static IEnumerable<TestCaseData> ExplicitBooleanCases() {
		foreach (var (verb, option) in BooleanOptions())
			foreach (var enabled in new[] { false, true })
				foreach (var inline in new[] { false, true })
					yield return new TestCaseData(verb, option, enabled, inline);
	}

	private static IEnumerable<TestCaseData> InvalidBooleanCases() {
		foreach (var (verb, option) in BooleanOptions())
			foreach (var inline in new[] { false, true })
				yield return new TestCaseData(verb, option, inline);
	}

	private static (string Verb, string Option)[] BooleanOptions()
		=> [("pull", "render"), ("pull", "fault-tolerant"), ("sync", "render"), ("sync", "fault-tolerant"), ("render", "fault-tolerant")];

	// Reads a line strictly, with its mistakes.
	private static LineRead Parse(params string[] arguments) {
		var succeeded = Program.LocalNotionCommandLine.TryParseExact(arguments, out Program.CommandArgumentsBase command, out var errors);
		return new LineRead(succeeded, command, errors);
	}

	private static bool GetBoolean(object arguments, string option)
		=> arguments switch {
			Program.PullRepositoryCommandArguments pull => option == "render" ? pull.Render : pull.FaultTolerant,
			Program.RenderCommandArguments render => render.FaultTolerant,
			_ => throw new ArgumentException("Expected pull, sync or render arguments.", nameof(arguments))
		};

	#region Inner Types

	/// <summary>The command a line was read into, or its mistakes.</summary>
	private sealed record LineRead(bool Succeeded, Program.CommandArgumentsBase Command, string[] Errors);

	#endregion
}
