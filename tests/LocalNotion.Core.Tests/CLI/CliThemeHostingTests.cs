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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>Covers the commands that choose where online pages load their theme files from, and the link mode of a new repository.</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class CliThemeHostingTests {

	private string _root;

	private string _registryPath;

	/// <summary>Creates a repository with settings the commands must not touch.</summary>
	[SetUp]
	public void SetUp() {
		// The themes path keeps the extracted themes inside the fixture.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-theme-hosting-" + Guid.NewGuid().ToString("N"));
		_registryPath = Path.Combine(_root, "site", ".localnotion", "registry.json");
		Directory.CreateDirectory(Path.GetDirectoryName(_registryPath));
		Tools.Json.WriteToFile(_registryPath, new LocalNotionRegistry {
			NotionApiKey = "synthetic-private-key",
			Paths = new LocalNotionPathProfile { ThemesPathR = Path.Combine(_root, "themes"), BaseUrl = "https://example.invalid/", Mode = LocalNotionMode.Online },
			NGinxSettings = new NGinxSettings { Enabled = true, ReloadCommand = "synthetic-command-must-not-run" }
		});
	}

	/// <summary>Removes the fixture's folder.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-theme-hosting-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>Without an option the command shows the setting and writes nothing.</summary>
	[Test]
	public async Task DisplayDoesNotRewriteTheRegistryOrPrintPrivateSettings() {
		// Compare the registry before and after.
		var before = await File.ReadAllBytesAsync(_registryPath);
		var result = await Run("themes", "--path", Path.Combine(_root, "site"));
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(result.Output.Trim(), Is.EqualTo("{\"themes\":{\"hosting\":\"cdn\"}}"));
		Assert.That(await File.ReadAllBytesAsync(_registryPath), Is.EqualTo(before));
	}

	/// <summary>A changed setting is saved beside the other settings, and the command says what applies it to existing pages.</summary>
	[Test]
	public async Task ChangedSettingIsSavedAndNamesTheRenderThatAppliesIt() {
		// Host the theme files.
		var before = ReadRegistry();
		var result = await Run("themes", "--path", Path.Combine(_root, "site"), "--hosting", "local");
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(result.Output, Does.Contain("{\"themes\":{\"hosting\":\"local\"}}").And.Contain("localnotion render --all"));
		Assert.That(result.Output, Does.Not.Contain("differ from the built-in themes"));

		// Nothing else of the registry changed.
		var after = ReadRegistry();
		Assert.That((string)after["theme_hosting"], Is.EqualTo("local"));
		after.Remove("theme_hosting");
		Assert.That(JToken.DeepEquals(after, before), Is.True);

		// Setting it again has nothing to apply.
		var repeated = await Run("themes", "--path", Path.Combine(_root, "site"), "--hosting", "local");
		Assert.That(repeated.Output.Trim(), Is.EqualTo("{\"themes\":{\"hosting\":\"local\"}}"));

		// The earlier setting can be restored.
		var restored = await Run("themes", "--path", Path.Combine(_root, "site"), "--hosting", "cdn");
		Assert.That(restored.Output, Does.Contain("{\"themes\":{\"hosting\":\"cdn\"}}"));
		Assert.That(JToken.DeepEquals(ReadRegistry(), before), Is.True);
	}

	/// <summary>Hosting the theme files names the copies that differ from the built-in themes, because the site serves those.</summary>
	[Test]
	public async Task HostingNamesTheFilesThatDifferFromTheBuiltInThemes() {
		// Change a stylesheet and the script of a product theme, give another stylesheet other line endings, and change a template.
		await Run("themes", "--path", Path.Combine(_root, "site"));
		var themes = Path.Combine(_root, "themes");
		await File.AppendAllTextAsync(Path.Combine(themes, "default", "resources", "local-notion", "css", "ln.css"), "/* changed */");
		await File.AppendAllTextAsync(Path.Combine(themes, "navbar_refined", "resources", "js", "navbar-refined.js"), "/* changed */");
		var other = Path.Combine(themes, "cms", "resources", "css", "cms.css");
		await File.WriteAllTextAsync(other, (await File.ReadAllTextAsync(other)).ReplaceLineEndings("\n"));
		await File.AppendAllTextAsync(Path.Combine(themes, "default", "paragraph.html"), "<!-- changed -->");

		// Only the changed resources are named, and only when the site starts to host them.
		var hosted = await Run("themes", "--path", Path.Combine(_root, "site"), "--hosting", "local");
		Assert.That(hosted.Output, Does.Contain("  default/resources/local-notion/css/ln.css").And.Contain("  navbar_refined/resources/js/navbar-refined.js"));
		Assert.That(hosted.Output, Does.Not.Contain("cms.css").And.Not.Contain("paragraph.html"));
		var repeated = await Run("themes", "--path", Path.Combine(_root, "site"), "--hosting", "local");
		var restored = await Run("themes", "--path", Path.Combine(_root, "site"), "--hosting", "cdn");
		Assert.That(repeated.Output + restored.Output, Does.Not.Contain("ln.css"));
	}

	/// <summary>Another value than the two is rejected without a change.</summary>
	[TestCase("--hosting", "elsewhere")]
	[TestCase("--hosting")]
	[TestCase("--hosting", "7")]
	public async Task InvalidHostingIsRejectedWithoutAChange(params string[] option) {
		// The parser reports the option.
		var before = await File.ReadAllBytesAsync(_registryPath);
		var result = await Run(["themes", "--path", Path.Combine(_root, "site"), .. option]);
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR), result.Output);
		Assert.That(await File.ReadAllBytesAsync(_registryPath), Is.EqualTo(before));
	}

	/// <summary>A folder without a repository is reported as such.</summary>
	[Test]
	public async Task MissingRepositoryIsReported() {
		// Neither the folder nor a registry exists.
		var result = await Run("themes", "--path", Path.Combine(_root, "missing"), "--hosting", "local");
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_REPO_NOT_FOUND), result.Output);
		Assert.That(result.Output, Does.Contain("--path"));
	}

	/// <summary>A registry that cannot be read is reported without its content.</summary>
	[Test]
	public async Task UnreadableRegistryIsReportedWithoutItsContent() {
		// The setting has a value of another version.
		var registry = ReadRegistry();
		registry["theme_hosting"] = "synthetic-unknown-hosting";
		await File.WriteAllTextAsync(_registryPath, registry.ToString());
		var result = await Run("themes", "--path", Path.Combine(_root, "site"));
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_REPO_ERROR), result.Output);
		Assert.That(result.Output, Does.Contain("registry").And.Not.Contain("synthetic-private-key"));
	}

	/// <summary>The help names the command, its option and the two values.</summary>
	[TestCase("--help")]
	[TestCase("themes", "--help")]
	[TestCase("init", "--help")]
	public async Task HelpNamesTheOptions(params string[] arguments) {
		// The general help lists the command, the others their options.
		var result = await Run(arguments);
		Assert.That(result.Output, Does.Contain(arguments[0] switch { "themes" => "--hosting", "init" => "--theme-hosting", _ => "themes" }));
		if (arguments.Length > 1)
			Assert.That(result.Output, Does.Contain("cdn").And.Contain("local"));
	}

	/// <summary>A new repository uses the CDN unless it is asked to host its theme files.</summary>
	[TestCase(null, null)]
	[TestCase("cdn", null)]
	[TestCase("local", "local")]
	public async Task InitChoosesTheHosting(string option, string expected) {
		// Create a website repository.
		var registry = await Init("--profile", "website", option is null ? [] : ["--theme-hosting", option]);
		Assert.That((string)registry["theme_hosting"], Is.EqualTo(expected));
	}

	/// <summary>The link mode of the profile can be overridden, and keeps the profile's own without the option.</summary>
	[TestCase("website", null, "online")]
	[TestCase("website", "offline", "offline")]
	[TestCase("backup", null, "offline")]
	[TestCase("backup", "online", "online")]
	public async Task InitOverridesTheLinkMode(string profile, string option, string expected) {
		// The profiles differ in their mode.
		var registry = await Init("--profile", profile, option is null ? [] : ["--override-mode", option]);
		Assert.That((string)registry["paths"]["mode"], Is.EqualTo(expected));
	}

	/// <summary>A value outside the two creates no repository.</summary>
	[TestCase("--theme-hosting", "elsewhere")]
	[TestCase("--theme-hosting", "7")]
	[TestCase("--override-mode", "elsewhere")]
	[TestCase("--override-mode", "7")]
	public async Task InitRejectsAnUnknownValue(params string[] option) {
		// The folder stays empty.
		var root = Path.Combine(_root, "new");
		Directory.CreateDirectory(root);
		var result = await Run(["init", "--path", root, .. option]);
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR), result.Output);
		Assert.That(Directory.EnumerateFileSystemEntries(root), Is.Empty);
	}

	/// <summary>Runs a command and returns its exit code and what it printed.</summary>
	private static async Task<(int ExitCode, string Output)> Run(params string[] arguments) {
		// Collect both streams.
		using var output = new StringWriter();
		var originalOutput = Console.Out;
		var originalError = Console.Error;
		using var restore = new ActionScope(() => {
			Console.SetOut(originalOutput);
			Console.SetError(originalError);
		});
		Console.SetOut(output);
		Console.SetError(output);

		// Run the line as the program does.
		var exitCode = await Program.ProcessCommandLineAsync(arguments, _ => throw new AssertionException("Theme settings must not create a Notion client."));
		return (exitCode, output.ToString());
	}

	/// <summary>Creates a repository and returns its registry.</summary>
	private async Task<JObject> Init(string option, string value, string[] more) {
		// The extracted themes stay inside the fixture.
		var root = Path.Combine(_root, "new");
		Directory.CreateDirectory(root);
		var result = await Run(["init", "--path", root, option, value, .. more]);
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		return JObject.Parse(await File.ReadAllTextAsync(Path.Combine(root, ".localnotion", "registry.json")));
	}

	/// <summary>The registry on disk.</summary>
	private JObject ReadRegistry() => JObject.Parse(File.ReadAllText(_registryPath));
}
