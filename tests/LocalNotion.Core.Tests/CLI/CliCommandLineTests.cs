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
using Sphere10.Framework.Application;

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
		Assert.That(request.Succeeded, Is.True, request.Message);
		Assert.That(request.Command, Is.TypeOf(expected));
		Assert.That(request.ErrorType, Is.EqualTo(CommandLineErrorType.None));
		Assert.That(request.Message, Is.Empty);
	}

	/// <summary>An option that the line leaves out has the value that earlier releases gave it.</summary>
	[Test]
	public void OmittedOptionsHaveTheirDefaults() {
		// A new repository is a backup in the current folder with the default theme from the CDN.
		var init = (Program.InitRepositoryCommandArguments)Parse("init").Command;
		Assert.That(init.Path, Is.EqualTo(Environment.CurrentDirectory));
		Assert.That(init.LogLevel, Is.EqualTo(LogLevel.Info));
		Assert.That(init.Profile, Is.EqualTo(Program.LocalNotionProfileDescriptor.Backup));
		Assert.That(init.Themes, Is.EqualTo(new[] { "default" }));
		Assert.That(init.ThemeHosting, Is.EqualTo(Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Cdn));
		Assert.That(init.ModeOverride, Is.Null);
		Assert.That(init.APIKey, Is.Null);
		Assert.That(new[] { init.Verbose, init.EnableGit, init.PushRemote, init.EnableNginx, init.EnableApache }, Is.All.False);

		// A pull renders HTML read-only and continues after a failure. A sync polls every thirty seconds.
		var sync = (Program.SyncRepositoryCommandArguments)Parse("sync", "--all").Command;
		Assert.That(sync.PollFrequency, Is.EqualTo(30));
		Assert.That(sync.Render, Is.True);
		Assert.That(sync.FaultTolerant, Is.True);
		Assert.That(sync.RenderOutput, Is.EqualTo(RenderType.HTML));
		Assert.That(sync.RenderMode, Is.EqualTo(RenderMode.ReadOnly));
		Assert.That(sync.Objects, Is.Empty);
		Assert.That(new[] { sync.Force, sync.NginxReload, sync.NginxReloadForce, sync.Verbose }, Is.All.False);

		// The commands that set something leave it alone when the line names no value.
		Assert.That(((Program.GitRepositoryCommandArguments)Parse("git").Command).Enabled, Is.Empty);
		Assert.That(((Program.GitRepositoryCommandArguments)Parse("git").Command).Push, Is.Empty);
		Assert.That(((Program.ThemesCommandArguments)Parse("themes").Command).Hosting, Is.Empty);
		Assert.That(((Program.RedirectsCommandArguments)Parse("redirects").Command).Add, Is.Empty);
		Assert.That(((Program.CMSCommandArguments)Parse("cms").Command).Register, Is.Empty);
		Assert.That(((Program.CMSCommandArguments)Parse("cms").Command).Database, Is.Empty);
		Assert.That(((Program.CMSCommandArguments)Parse("cms").Command).Path, Is.Null);
	}

	/// <summary>
	/// A list of objects that the line does not name is an empty list and never null, as with the parser of earlier releases. The commands read it as
	/// a list without asking whether it is there.
	/// </summary>
	[Test]
	public void AnUnnamedListOfObjectsIsEmpty() {
		// Every command that takes objects, without any.
		Assert.That(((Program.PullRepositoryCommandArguments)Parse("pull", "--all").Command).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.SyncRepositoryCommandArguments)Parse("sync", "--all").Command).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.ListContentsCommandArguments)Parse("list").Command).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.RenderCommandArguments)Parse("render", "--all").Command).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.RemoveRepositoryCommandArguments)Parse("remove").Command).Objects, Is.Not.Null.And.Empty);
		Assert.That(((Program.PruneCommandArguments)Parse("prune").Command).Objects, Is.Not.Null.And.Empty);

		// What failed in an earlier poll is a list from the start as well.
		Assert.That(((Program.SyncRepositoryCommandArguments)Parse("sync", "--all").Command).FailedObjects, Is.Not.Null.And.Empty);
	}

	/// <summary>The value of an enumeration option is written as the enumeration serializes it, in any case, or as the number of a member.</summary>
	[Test]
	public void EnumerationValuesAreReadByTheirNames() {
		// The profile "website" is the web hosting profile.
		var init = (Program.InitRepositoryCommandArguments)Parse("init", "--profile", "website", "--log-level", "debug", "--theme-hosting", "local",
			"--override-mode", "offline").Command;
		Assert.That(init.Profile, Is.EqualTo(Program.LocalNotionProfileDescriptor.WebHosting));
		Assert.That(init.LogLevel, Is.EqualTo(LogLevel.Debug));
		Assert.That(init.ThemeHosting, Is.EqualTo(Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Local));
		Assert.That(init.ModeOverride, Is.EqualTo(LocalNotionMode.Offline));
		Assert.That(((Program.RenderCommandArguments)Parse("render", "--render-mode", "Editable").Command).RenderMode, Is.EqualTo(RenderMode.Editable));
		Assert.That(((Program.ThemesCommandArguments)Parse("themes", "--hosting", "local").Command).Hosting,
			Is.EqualTo(new[] { Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Local }));

		// Another case is the same name, and the number of a member is read as earlier releases read it.
		Assert.That(((Program.InitRepositoryCommandArguments)Parse("init", "--profile", "WEBSITE").Command).Profile,
			Is.EqualTo(Program.LocalNotionProfileDescriptor.WebHosting));
		Assert.That(((Program.InitRepositoryCommandArguments)Parse("init", "--profile", "1").Command).Profile,
			Is.EqualTo(Program.LocalNotionProfileDescriptor.Offline));

		// Another word and a number that no member has are refused, with the option named.
		foreach (var value in new[] { "nonsense", "99", "-1" }) {
			Assert.That(Parse("init", "--profile", value).ErrorType, Is.EqualTo(CommandLineErrorType.Invalid), value);
			Assert.That(Mistakes("init", "--profile", value), Has.Some.Contains("--profile"), value);
		}
		Assert.That(Parse("themes", "--hosting").ErrorType, Is.EqualTo(CommandLineErrorType.Invalid));
	}

	/// <summary>A list option takes its values after one name or after several, and a list of object IDs takes nothing else.</summary>
	[Test]
	public void ListOptionsTakeSeveralValues() {
		// Object IDs after one name, after two, and with the short name.
		var expected = new[] { Guid.Parse(First), Guid.Parse(Second) };
		Assert.That(((Program.PullRepositoryCommandArguments)Parse("pull", "--objects", First, Second).Command).Objects, Is.EqualTo(expected));
		Assert.That(((Program.PullRepositoryCommandArguments)Parse("pull", "--objects", First, "--objects", Second).Command).Objects, Is.EqualTo(expected));
		Assert.That(((Program.RenderCommandArguments)Parse("render", "-o", First, Second, "-v").Command).Objects, Is.EqualTo(expected));
		Assert.That(Mistakes("pull", "--objects", "not-an-id"), Has.Some.Contains("not-an-id"));
		Assert.That(Parse("pull", "--objects").ErrorType, Is.EqualTo(CommandLineErrorType.Invalid));

		// Themes, and the two addresses of a redirect, which are two and never one or three.
		Assert.That(((Program.InitRepositoryCommandArguments)Parse("init", "--themes", "cms", "navbar_refined").Command).Themes,
			Is.EqualTo(new[] { "cms", "navbar_refined" }));
		Assert.That(((Program.RedirectsCommandArguments)Parse("redirects", "--add", "/old", "/new", "--soft").Command).Add, Is.EqualTo(new[] { "/old", "/new" }));
		Assert.That(Parse("redirects", "--add", "/old").ErrorType, Is.EqualTo(CommandLineErrorType.Invalid));
		Assert.That(Parse("redirects", "--add", "/old", "/new", "/third").ErrorType, Is.EqualTo(CommandLineErrorType.Invalid));

		// An option that sets one value hands it over as a list of one.
		Assert.That(((Program.GitRepositoryCommandArguments)Parse("git", "--enabled", "true", "--push", "false").Command).Enabled, Is.EqualTo(new[] { "true" }));
		Assert.That(((Program.CMSCommandArguments)Parse("cms", "--register", First).Command).Register, Is.EqualTo(new[] { First }));
	}

	/// <summary>The short names, the hidden cancellation option and a value that starts with an at sign are read as before.</summary>
	[Test]
	public void ShortNamesAndSpecialValuesAreKept() {
		// Short names, of which prune has its own for the path.
		var list = (Program.ListContentsCommandArguments)Parse("list", "-a", "-f", "@Private", "-k", "key", "-p", "repo", "-v").Command;
		Assert.That(list.All, Is.True);
		Assert.That(list.Filter, Is.EqualTo("@Private"), "A value that starts with @ is the value, not a file of arguments.");
		Assert.That(list.APIKey, Is.EqualTo("key"));
		Assert.That(list.Path, Is.EqualTo("repo"));
		Assert.That(list.Verbose, Is.True);
		Assert.That(((Program.PruneCommandArguments)Parse("prune", "-r", "repo").Command).Path, Is.EqualTo("repo"));
		Assert.That(Parse("prune", "-p", "repo").ErrorType, Is.EqualTo(CommandLineErrorType.Invalid));
		Assert.That(((Program.StatusRepositoryCommandArguments)Parse("status", "--path=repo").Command).Path, Is.EqualTo("repo"));

		// Every command takes the cancellation file, and no help shows it.
		Assert.That(Parse("clean", "--cancel-trigger", "stop.txt").Command.CancelTriggerPath, Is.EqualTo("stop.txt"));
		Assert.That(Parse("clean").Command.CancelTriggerPath, Is.Null);
		Assert.That(Parse("clean", "--help").Message, Does.Not.Contain("cancel-trigger"));
		Assert.That(Parse("--help").Message, Does.Not.Contain("cancel-trigger"));
	}

	/// <summary>A line that names no command, an unknown word, a switch with a value, or a pull of nothing is refused with its reason.</summary>
	[Test]
	public void MistakenLinesAreRefusedWithTheirReason() {
		// Each of these is refused, and none carries arguments to run.
		string[][] lines = [
			["nonsense"], ["status", "--nonsense"], ["status", "--verbose", "true"], ["status", "stray"], ["create-cms"], ["pull"], ["sync", "--force"],
			["init", "--log-level"], ["render", "--render"]
		];
		foreach (var line in lines) {
			var request = Parse(line);
			Assert.That(request.ErrorType, Is.EqualTo(CommandLineErrorType.Invalid), string.Join(" ", line));
			Assert.That(request.Command, Is.Null, string.Join(" ", line));
			Assert.That(request.Message, Is.Not.Empty, string.Join(" ", line));
		}

		// An empty line is refused as empty rather than mistaken.
		Assert.That(Parse().ErrorType, Is.EqualTo(CommandLineErrorType.Empty));
		Assert.That(Parse().Command, Is.Null);

		// The reasons name what is missing or unknown.
		Assert.That(Mistakes("create-cms"), Has.Some.Contains("create-cms"), "cms --add replaced it.");
		Assert.That(Mistakes("pull"), Has.Some.Contains("--objects").And.Contains("--all"));
		Assert.That(Mistakes("status", "--nonsense"), Has.Some.Contains("--nonsense"));
	}

	/// <summary>Help is answered for the program and for each command, through the help option.</summary>
	[Test]
	public void HelpIsAnsweredForTheProgramAndEachCommand() {
		// The program's help lists every command.
		string[] commands = ["status", "init", "git", "themes", "redirects", "cms", "clean", "remove", "list", "pull", "sync", "render", "prune"];
		foreach (var line in new[] { new[] { "--help" }, ["-h"], ["/?"] }) {
			var request = Parse(line);
			Assert.That(request.ErrorType, Is.EqualTo(CommandLineErrorType.Help));
			foreach (var command in commands)
				Assert.That(request.Message, Does.Match(@"(?m)^\s+" + command + @"\b"), command);
		}

		// A command's help lists its options with their short names and what they do, also when the line could not run as it stands.
		foreach (var line in new[] { new[] { "pull", "--help" }, ["pull", "--force", "--help"] }) {
			var request = Parse(line);
			Assert.That(request.ErrorType, Is.EqualTo(CommandLineErrorType.Help), string.Join(" ", line));
			Assert.That(request.Message, Does.Contain("--objects").And.Contain("-o").And.Contain("--fault-tolerant").And.Contain("a bare option means true"));
			Assert.That(request.Message, Does.Not.Contain("--poll-frequency"));
		}
		Assert.That(Parse("cms", "--add", "--help").ErrorType, Is.EqualTo(CommandLineErrorType.Help), "Help comes before the missing --parent.");
	}

	/// <summary>The version is the product's name with the informational version that a release is checked for.</summary>
	[Test]
	[NonParallelizable]
	public void TheVersionIsTheProductWithTheInformationalVersion() {
		// The program's texts are formatted by the started Framework, as the program starts it.
		var informational = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
		using (StartLocalNotion()) {
			var request = Parse("--version");
			Assert.That(request.ErrorType, Is.EqualTo(CommandLineErrorType.Version));
			Assert.That(request.Message, Is.EqualTo("Local Notion " + informational));
		}
	}

	/// <summary>Help, the version and a mistake are written to the error stream, and only the version ends with success.</summary>
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR, "--help")]
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR, "pull", "--help")]
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR, "status", "--nonsense")]
	[TestCase(Constants.ERRORCODE_COMMANDLINE_ERROR)]
	[TestCase(Constants.ERRORCODE_OK, "--version")]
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

		// Run the program with the line. None of these lines runs a command.
		var exitCode = await Program.Main(line);
		Assert.That(exitCode, Is.EqualTo(expected));
		Assert.That(output.ToString(), Is.Empty);

		// The program wrote the answer of the line, with its product's texts.
		using (StartLocalNotion()) {
			Assert.That(error.ToString().Trim(), Is.EqualTo(Parse(line).Message));
		}
	}

	/// <summary>
	/// Help and a mistaken line open with the program's name, version and copyright. A mistaken line then gives its mistakes before the help of
	/// the command it reached, and a line without a command shows the commands without calling that a mistake.
	/// </summary>
	[Test]
	[NonParallelizable]
	public void AnswersOpenWithTheHeaderAndPutTheMistakesBeforeTheHelp() {
		// The header is the version line, then the copyright of this year, as the started Framework formats them.
		using (StartLocalNotion()) {
			var header = Parse("--version").Message;
			foreach (var line in new[] { new[] { "--help" }, ["pull"], [] }) {
				var text = Parse(line).Message;
				Assert.That(text, Does.StartWith(header + Environment.NewLine + "Copyright"), string.Join(" ", line));
				Assert.That(text, Does.Contain($"2015 - {DateTime.Now.Year}{Environment.NewLine}"), string.Join(" ", line));
			}
		}

		// The mistake of a pull comes before its usage.
		var pull = Parse("pull").Message;
		Assert.That(pull.IndexOf("--objects' and '--all'", StringComparison.Ordinal), Is.GreaterThan(0).And.LessThan(pull.IndexOf("Usage:", StringComparison.Ordinal)));

		// An empty line lists the commands and says nothing is wrong.
		Assert.That(Parse().Message, Does.Contain("pull").And.Not.Contain("is required"));
	}

	/// <summary>Starts the Framework as the program starts it, for the tests of its texts. Leaving the scope ends it.</summary>
	private static IDisposable StartLocalNotion() {
		var framework = Sphere10Framework.Instance
			.Build()
			.WithOptions(Sphere10FrameworkOptions.Default)
			.UseAssemblyInfo(typeof(Program).Assembly)
			.AddModule<CLI.ModuleConfiguration>();
		return framework.Start();
	}

	/// <summary>Reads a command line as the program reads it.</summary>
	private static LineRead Parse(params string[] line) {
		var succeeded = Program.LocalNotionCommandLine.TryParse(line, out Program.CommandArgumentsBase command, out var message, out var errorType);
		return new LineRead(succeeded, command, message, errorType);
	}

	/// <summary>The mistakes of a command line, read strictly.</summary>
	private static string[] Mistakes(params string[] line) {
		Program.LocalNotionCommandLine.TryParseExact(line, out Program.CommandArgumentsBase _, out var mistakes);
		return mistakes;
	}

	#region Inner Types

	/// <summary>What the program reads from a line: the command to run, or the message and why there is none.</summary>
	private sealed record LineRead(bool Succeeded, Program.CommandArgumentsBase Command, string Message, CommandLineErrorType ErrorType);

	#endregion
}
