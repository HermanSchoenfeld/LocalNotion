// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LocalNotion.CLI;
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// How the program reads a command line: the commands and options that every release has accepted, their defaults, what is refused, and how
/// help and the version are answered. Reading a line runs no command.
/// </summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.Children)]
public class CliCommandLineTests {

	/// <summary>An ID of a Notion object that a line names.</summary>
	private const string First = "b237ceef-1796-40ec-ac03-ad71cbe954c6";

	/// <summary>Another ID, for the lines that name two objects.</summary>
	private const string Second = "0f5e3c1a-2d4b-4c6d-8e9f-a1b2c3d4e5f6";

	/// <summary>Every command reads into its own arguments.</summary>
	[TestCase(typeof(Program.StatusRepositoryCommandArguments), "status")]
	[TestCase(typeof(Program.InitRepositoryCommandArguments), "init")]
	[TestCase(typeof(Program.GitRepositoryCommandArguments), "git")]
	[TestCase(typeof(Program.ThemesCommandArguments), "themes")]
	[TestCase(typeof(Program.RedirectsCommandArguments), "redirects")]
	[TestCase(typeof(Program.CMSCommandArguments), "cms")]
	[TestCase(typeof(Program.CreateCMSCommandArguments), "create-cms", "--parent", First)]
	[TestCase(typeof(Program.CleanRepositoryCommandArguments), "clean")]
	[TestCase(typeof(Program.RemoveRepositoryCommandArguments), "remove")]
	[TestCase(typeof(Program.ListContentsCommandArguments), "list")]
	[TestCase(typeof(Program.PullRepositoryCommandArguments), "pull", "--all")]
	[TestCase(typeof(Program.SyncRepositoryCommandArguments), "sync", "--all")]
	[TestCase(typeof(Program.RenderCommandArguments), "render")]
	[TestCase(typeof(Program.PruneCommandArguments), "prune")]
	public void EveryCommandReadsIntoItsArguments(Type expected, params string[] line) {
		// The line is read without an error and leaves no text to print.
		var request = Parse(line);
		Assert.That(request.IsParsed, Is.True, string.Join(" ", request.Errors));
		Assert.That(request.Arguments, Is.TypeOf(expected));
		Assert.That(request.Errors, Is.Empty);
		Assert.That(request.Text, Is.Null);
	}

	/// <summary>An option that the line leaves out has the value that earlier releases gave it.</summary>
	[Test]
	public void OmittedOptionsHaveTheirDefaults() {
		// A new repository is a backup in the current folder with the default theme from the CDN.
		var init = (Program.InitRepositoryCommandArguments)Parse("init").Arguments;
		Assert.That(init.Path, Is.EqualTo(Environment.CurrentDirectory));
		Assert.That(init.LogLevel, Is.EqualTo(LogLevel.Info));
		Assert.That(init.Profile, Is.EqualTo(Program.LocalNotionProfileDescriptor.Backup));
		Assert.That(init.Themes, Is.EqualTo(new[] { "default" }));
		Assert.That(init.ThemeHosting, Is.EqualTo(Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Cdn));
		Assert.That(init.ModeOverride, Is.Null);
		Assert.That(init.APIKey, Is.Null);
		Assert.That(new[] { init.Verbose, init.EnableGit, init.PushRemote, init.EnableNginx, init.EnableApache }, Is.All.False);

		// A pull renders HTML read-only and continues after a failure. A sync polls every thirty seconds.
		var sync = (Program.SyncRepositoryCommandArguments)Parse("sync", "--all").Arguments;
		Assert.That(sync.PollFrequency, Is.EqualTo(30));
		Assert.That(sync.Render, Is.True);
		Assert.That(sync.FaultTolerant, Is.True);
		Assert.That(sync.RenderOutput, Is.EqualTo(RenderType.HTML));
		Assert.That(sync.RenderMode, Is.EqualTo(RenderMode.ReadOnly));
		Assert.That(sync.Objects, Is.Empty);
		Assert.That(new[] { sync.Force, sync.NginxReload, sync.NginxReloadForce, sync.Verbose }, Is.All.False);

		// The commands that set something leave it alone when the line names no value.
		Assert.That(((Program.GitRepositoryCommandArguments)Parse("git").Arguments).Enabled, Is.Empty);
		Assert.That(((Program.GitRepositoryCommandArguments)Parse("git").Arguments).Push, Is.Empty);
		Assert.That(((Program.ThemesCommandArguments)Parse("themes").Arguments).Hosting, Is.Empty);
		Assert.That(((Program.RedirectsCommandArguments)Parse("redirects").Arguments).Add, Is.Empty);
		Assert.That(((Program.CMSCommandArguments)Parse("cms").Arguments).Register, Is.Empty);
		Assert.That(((Program.CMSCommandArguments)Parse("cms").Arguments).Database, Is.Empty);
		Assert.That(((Program.CreateCMSCommandArguments)Parse("create-cms", "--parent", First).Arguments).Title, Is.EqualTo("My Website"));
		Assert.That(((Program.CMSCommandArguments)Parse("cms").Arguments).Path, Is.Null);
	}

	/// <summary>
	/// A list of objects that the line does not name is an empty list and never null, as with the parser of earlier releases. The commands read it as
	/// a list without asking whether it is there.
	/// </summary>
	[Test]
	public void AnUnnamedListOfObjectsIsEmpty() {
		// Every command that takes objects, without any.
		Assert.That(((Program.PullRepositoryCommandArguments)Parse("pull", "--all").Arguments).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.SyncRepositoryCommandArguments)Parse("sync", "--all").Arguments).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.ListContentsCommandArguments)Parse("list").Arguments).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.RenderCommandArguments)Parse("render", "--all").Arguments).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.RemoveRepositoryCommandArguments)Parse("remove").Arguments).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.PruneCommandArguments)Parse("prune").Arguments).Objects, Is.Not.Null.And.Empty);

		// What failed in an earlier poll is a list from the start as well.
		Assert.That(((Program.SyncRepositoryCommandArguments)Parse("sync", "--all").Arguments).FailedObjects, Is.Not.Null.And.Empty);
	}

	/// <summary>The value of an enumeration option is written as the enumeration serializes it, in that case, or as the number of a member.</summary>
	[Test]
	public void EnumerationValuesAreReadByTheirNames() {
		// The profile "website" is the web hosting profile.
		var init = (Program.InitRepositoryCommandArguments)Parse("init", "--profile", "website", "--log-level", "debug", "--theme-hosting", "local",
			"--override-mode", "offline").Arguments;
		Assert.That(init.Profile, Is.EqualTo(Program.LocalNotionProfileDescriptor.WebHosting));
		Assert.That(init.LogLevel, Is.EqualTo(LogLevel.Debug));
		Assert.That(init.ThemeHosting, Is.EqualTo(Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Local));
		Assert.That(init.ModeOverride, Is.EqualTo(LocalNotionMode.Offline));
		Assert.That(((Program.RenderCommandArguments)Parse("render", "--render-mode", "Editable").Arguments).RenderMode, Is.EqualTo(RenderMode.Editable));
		Assert.That(((Program.ThemesCommandArguments)Parse("themes", "--hosting", "local").Arguments).Hosting,
			Is.EqualTo(new[] { Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Local }));

		// Earlier releases also took the number of a member, so that stays.
		Assert.That(((Program.InitRepositoryCommandArguments)Parse("init", "--profile", "1").Arguments).Profile,
			Is.EqualTo(Program.LocalNotionProfileDescriptor.Offline));

		// Another word, another case and a number that no member has are refused, with the option named.
		foreach (var value in new[] { "nonsense", "WEBSITE", "99", "-1" }) {
			var refused = Parse("init", "--profile", value);
			Assert.That(refused.Type, Is.EqualTo(CommandLineRequestType.Invalid), value);
			Assert.That(refused.Errors, Has.Some.Contains("--profile"), value);
		}
		Assert.That(Parse("themes", "--hosting").Type, Is.EqualTo(CommandLineRequestType.Invalid));
	}

	/// <summary>A list option takes its values after one name or after several, and a list of object IDs takes nothing else.</summary>
	[Test]
	public void ListOptionsTakeSeveralValues() {
		// Object IDs after one name, after two, and with the short name.
		var expected = new[] { Guid.Parse(First), Guid.Parse(Second) };
		Assert.That(((Program.PullRepositoryCommandArguments)Parse("pull", "--objects", First, Second).Arguments).Objects, Is.EqualTo(expected));
		Assert.That(((Program.PullRepositoryCommandArguments)Parse("pull", "--objects", First, "--objects", Second).Arguments).Objects, Is.EqualTo(expected));
		Assert.That(((Program.RenderCommandArguments)Parse("render", "-o", First, Second, "-v").Arguments).Objects, Is.EqualTo(expected));
		Assert.That(Parse("pull", "--objects", "not-an-id").Errors, Has.Some.Contains("not-an-id"));
		Assert.That(Parse("pull", "--objects").Type, Is.EqualTo(CommandLineRequestType.Invalid));

		// Themes, and the two addresses of a redirect, which are two and never one or three.
		Assert.That(((Program.InitRepositoryCommandArguments)Parse("init", "--themes", "cms", "navbar_refined").Arguments).Themes,
			Is.EqualTo(new[] { "cms", "navbar_refined" }));
		Assert.That(((Program.RedirectsCommandArguments)Parse("redirects", "--add", "/old", "/new", "--soft").Arguments).Add, Is.EqualTo(new[] { "/old", "/new" }));
		Assert.That(Parse("redirects", "--add", "/old").Type, Is.EqualTo(CommandLineRequestType.Invalid));
		Assert.That(Parse("redirects", "--add", "/old", "/new", "/third").Type, Is.EqualTo(CommandLineRequestType.Invalid));

		// An option that sets one value hands it over as a list of one.
		Assert.That(((Program.GitRepositoryCommandArguments)Parse("git", "--enabled", "true", "--push", "false").Arguments).Enabled, Is.EqualTo(new[] { "true" }));
		Assert.That(((Program.CMSCommandArguments)Parse("cms", "--register", First).Arguments).Register, Is.EqualTo(new[] { First }));
	}

	/// <summary>The short names, the hidden cancellation option and a value that starts with an at sign are read as before.</summary>
	[Test]
	public void ShortNamesAndSpecialValuesAreKept() {
		// Short names, of which prune has its own for the path.
		var list = (Program.ListContentsCommandArguments)Parse("list", "-a", "-f", "@Private", "-k", "key", "-p", "repo", "-v").Arguments;
		Assert.That(list.All, Is.True);
		Assert.That(list.Filter, Is.EqualTo("@Private"), "A value that starts with @ is the value, not a file of arguments.");
		Assert.That(list.APIKey, Is.EqualTo("key"));
		Assert.That(list.Path, Is.EqualTo("repo"));
		Assert.That(list.Verbose, Is.True);
		Assert.That(((Program.PruneCommandArguments)Parse("prune", "-r", "repo").Arguments).Path, Is.EqualTo("repo"));
		Assert.That(Parse("prune", "-p", "repo").Type, Is.EqualTo(CommandLineRequestType.Invalid));
		Assert.That(((Program.StatusRepositoryCommandArguments)Parse("status", "--path=repo").Arguments).Path, Is.EqualTo("repo"));

		// Every command takes the cancellation file, and no help shows it.
		Assert.That(Parse("clean", "--cancel-trigger", "stop.txt").Arguments.CancelTriggerPath, Is.EqualTo("stop.txt"));
		Assert.That(Parse("clean").Arguments.CancelTriggerPath, Is.Null);
		Assert.That(Parse("clean", "--help").Text, Does.Not.Contain("cancel-trigger"));
		Assert.That(Parse("--help").Text, Does.Not.Contain("cancel-trigger"));
	}

	/// <summary>A line that names no command, an unknown word, a switch with a value, or a pull of nothing is refused with its reason.</summary>
	[Test]
	public void MistakenLinesAreRefusedWithTheirReason() {
		// Each of these is refused, and none carries arguments to run.
		string[][] lines = [
			[], ["nonsense"], ["status", "--nonsense"], ["status", "--verbose", "true"], ["status", "stray"], ["create-cms"], ["pull"], ["sync", "--force"],
			["init", "--log-level"], ["render", "--render"], ["help", "nonsense"]
		];
		foreach (var line in lines) {
			var request = Parse(line);
			Assert.That(request.Type, Is.EqualTo(CommandLineRequestType.Invalid), string.Join(" ", line));
			Assert.That(request.Arguments, Is.Null, string.Join(" ", line));
			Assert.That(request.Errors, Is.Not.Empty, string.Join(" ", line));
			Assert.That(request.Text, Is.Not.Empty, string.Join(" ", line));
		}

		// The reasons name what is missing or unknown.
		Assert.That(Parse("create-cms").Errors, Has.Some.Contains("--parent"));
		Assert.That(Parse("pull").Errors, Has.Some.Contains("--objects").And.Contains("--all"));
		Assert.That(Parse("status", "--nonsense").Errors, Has.Some.Contains("--nonsense"));
		Assert.That(Parse("help", "nonsense").Errors, Has.Some.Contains("nonsense"));
	}

	/// <summary>Help and the version are answered for the option and for the word, as earlier releases answered both.</summary>
	[Test]
	public void HelpAndVersionAreAnsweredForTheOptionAndTheWord() {
		// The program's help lists every command, with the two words.
		string[] commands = [
			"status", "init", "git", "themes", "redirects", "cms", "create-cms", "clean", "remove", "list", "pull", "sync", "render", "prune", "help", "version"
		];
		foreach (var line in new[] { new[] { "--help" }, ["help"], ["-h"] }) {
			var request = Parse(line);
			Assert.That(request.Type, Is.EqualTo(CommandLineRequestType.Help));
			foreach (var command in commands)
				Assert.That(request.Text, Does.Match(@"(?m)^\s+" + command + @"\b"), command);
		}

		// A command's help lists its options with their short names and what they do, also when the line could not run as it stands.
		foreach (var line in new[] { new[] { "pull", "--help" }, ["help", "pull"], ["pull", "--force", "--help"] }) {
			var request = Parse(line);
			Assert.That(request.Type, Is.EqualTo(CommandLineRequestType.Help), string.Join(" ", line));
			Assert.That(request.Text, Does.Contain("--objects").And.Contain("-o").And.Contain("--fault-tolerant").And.Contain("a bare option means true"));
			Assert.That(request.Text, Does.Not.Contain("--poll-frequency"));
		}
		Assert.That(Parse("create-cms", "--help").Type, Is.EqualTo(CommandLineRequestType.Help), "Help comes before the missing --parent.");

		// The version is the product's name with the informational version that a release is checked for.
		var informational = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
		foreach (var line in new[] { new[] { "--version" }, ["version"] }) {
			var request = Parse(line);
			Assert.That(request.Type, Is.EqualTo(CommandLineRequestType.Version));
			Assert.That(request.Text, Is.EqualTo("Local Notion " + informational));
		}
	}

	/// <summary>Help, the version and a mistake are written to the error stream, and only the version ends with success.</summary>
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR, "--help")]
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR, "help", "pull")]
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR, "status", "--nonsense")]
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR)]
	[TestCase(Constants.ERRORCODE_OK, "--version")]
	[TestCase(Constants.ERRORCODE_OK, "version")]
	[NonParallelizable]
	public async Task AnswersGoToTheErrorStreamWithTheExitCodeOfEarlierReleases(int expected, params string[] line) {
		// Catch both streams apart for the one call.
		using var output = new StringWriter();
		using var error = new StringWriter();
		var originalOutput = Console.Out;
		var originalError = Console.Error;
		using var restore = new ActionScope(() => {
			Console.SetOut(originalOutput);
			Console.SetError(originalError);
		});
		Console.SetOut(output);
		Console.SetError(error);

		// Run the line as the program does. No command of these lines creates a Notion client.
		var exitCode = await Program.ProcessCommandLineAsync(line, _ => throw new AssertionException("These lines run no command."));
		Assert.That(exitCode, Is.EqualTo(expected));
		Assert.That(output.ToString(), Is.Empty);
		Assert.That(error.ToString().Trim(), Is.EqualTo(string.Join(Environment.NewLine + Environment.NewLine,
			new[] { string.Join(Environment.NewLine, Parse(line).Errors), Parse(line).Text }.Where(part => part.Length > 0))));
	}

	/// <summary>Reads a command line as the program reads it.</summary>
	private static CommandLineRequest Parse(params string[] line) => Program.ParseCommandLineArguments(line);
}
