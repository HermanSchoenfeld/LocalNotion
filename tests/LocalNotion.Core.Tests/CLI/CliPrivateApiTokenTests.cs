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
using LocalNotion.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// The token of Notion's private API, the <c>token_v2</c> cookie of a Notion user. A repository keeps it when init is given one, and a pull
/// takes it from its line, else from the file that <c>NOTION_TOKEN_V2_FILE</c> names, else from the repository. It is never written out.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class CliPrivateApiTokenTests {
	private const string TokenFileVariable = "NOTION_TOKEN_V2_FILE";
	private string _root;
	private string _repositoryFolder;
	private string _originalTokenFile;

	/// <summary>Creates the folder of the test, and clears the variable so that the machine's own token file plays no part.</summary>
	[SetUp]
	public void SetUp() {
		_root = Path.Combine(Path.GetTempPath(), "localnotion-private-api-" + Guid.NewGuid().ToString("N"));
		_repositoryFolder = Path.Combine(_root, "repository");
		Directory.CreateDirectory(_repositoryFolder);
		_originalTokenFile = Environment.GetEnvironmentVariable(TokenFileVariable);
		Environment.SetEnvironmentVariable(TokenFileVariable, null);

		// No test waits for an answer at the console of the test run.
		Program.TokenV2Console = new ScriptedConsole(false, null);
	}

	/// <summary>Restores the variable and deletes the folder.</summary>
	[TearDown]
	public void TearDown() {
		// Nothing outside the temporary folder is deleted.
		Environment.SetEnvironmentVariable(TokenFileVariable, _originalTokenFile);
		Program.TokenV2Console = null;
		Assert.That(Path.GetFileName(Path.GetFullPath(_root)), Does.StartWith("localnotion-private-api-"));
		Directory.Delete(_root, true);
	}

	/// <summary>Init keeps the token in the registry beside the API key, and a reopened repository gives it back.</summary>
	[Test]
	public async Task InitKeepsTheTokenInTheRegistry() {
		// A repository created with both secrets.
		var (exitCode, output) = await Init("--key", "synthetic-key", "--token-v2", "synthetic-token-v2");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);

		// The registry holds the token under its own name, and the command did not write it out.
		Assert.That((string)ReadRegistry()["notion_token_v2"], Is.EqualTo("synthetic-token-v2"));
		Assert.That(output, Does.Not.Contain("synthetic-token-v2"));
		using var repository = await LocalNotionRepository.Open(_repositoryFolder);
		Assert.That(repository.DefaultNotionTokenV2, Is.EqualTo("synthetic-token-v2"));
	}

	/// <summary>A repository created without a token, or with a blank one, has none, and its registry does not mention one.</summary>
	/// <param name="blankToken">The blank token on the line, or null for a line without the option.</param>
	[TestCase(null, TestName = "WithoutATokenTheRegistryMentionsNone")]
	[TestCase(" ", TestName = "WithABlankTokenTheRegistryMentionsNone")]
	public async Task WithoutATokenTheRegistryMentionsNone(string blankToken) {
		var (exitCode, output) = await Init(blankToken is null ? ["--key", "synthetic-key"] : ["--key", "synthetic-key", "--token-v2", blankToken]);
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(ReadRegistry().ContainsKey("notion_token_v2"), Is.False);
		using var repository = await LocalNotionRepository.Open(_repositoryFolder);
		Assert.That(repository.DefaultNotionTokenV2, Is.Null);
	}

	/// <summary>Init without a token says what cannot be read without one and how to get one, and creates the repository all the same.</summary>
	[Test]
	public async Task InitWithoutATokenSaysWhatIsLostAndHowToGetOne() {
		// A console that belongs to a script, so nobody is asked.
		var console = new ScriptedConsole(false, "never typed");
		Program.TokenV2Console = console;
		var (exitCode, output) = await Init("--key", "synthetic-key");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);

		// The warning names every way of giving the token, what is lost and where a person finds the cookie.
		Assert.That(output, Does.Contain("No token_v2 was supplied").And.Contain("--token-v2").And.Contain("NOTION_TOKEN_V2_FILE"));
		Assert.That(output, Does.Contain("full width").And.Contain("small text").And.Contain("font").And.Contain("cover"));
		Assert.That(output, Does.Contain("F12").And.Contain("https://www.notion.so").And.Contain("Cookies"));
		Assert.That(console.Questions, Is.Zero);
		Assert.That(ReadRegistry().ContainsKey("notion_token_v2"), Is.False);
	}

	/// <summary>Init with a token, on its line or in the file that the variable names, has nothing to warn of and asks nobody.</summary>
	/// <param name="onTheLine">Whether the token is on the line, or in the file.</param>
	[TestCase(true)]
	[TestCase(false)]
	public async Task InitWithATokenWarnsOfNothing(bool onTheLine) {
		// A person is at the console, and would be asked if a token were missing.
		var console = new ScriptedConsole(true, "never typed");
		Program.TokenV2Console = console;
		if (!onTheLine) {
			var tokenFile = Path.Combine(_root, "private-api.txt");
			await File.WriteAllTextAsync(tokenFile, "file-token");
			Environment.SetEnvironmentVariable(TokenFileVariable, tokenFile);
		}
		var (exitCode, output) = await Init(onTheLine ? ["--key", "synthetic-key", "--token-v2", "line-token"] : ["--key", "synthetic-key"]);
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(output, Does.Not.Contain("No token_v2 was supplied"));
		Assert.That(console.Questions, Is.Zero);

		// A token of the file stays in the file, and one of the line is kept.
		Assert.That((string)ReadRegistry()["notion_token_v2"], Is.EqualTo(onTheLine ? "line-token" : null));
		Assert.That(output, Does.Not.Contain("line-token").And.Not.Contain("file-token"));
	}

	/// <summary>A person who sets a repository up without a token is asked for it once, and the repository keeps what they paste.</summary>
	[Test]
	public async Task APersonWhoSetsARepositoryUpIsAskedForTheToken() {
		var console = new ScriptedConsole(true, " typed-token ");
		Program.TokenV2Console = console;
		var (exitCode, output) = await Init("--key", "synthetic-key");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(console.Questions, Is.EqualTo(1));
		Assert.That(output, Does.Not.Contain("typed-token"));

		// The registry on disk holds it, so the first pull has it.
		Assert.That((string)ReadRegistry()["notion_token_v2"], Is.EqualTo("typed-token"));
		using var repository = await LocalNotionRepository.Open(_repositoryFolder);
		Assert.That(repository.DefaultNotionTokenV2, Is.EqualTo("typed-token"));
	}

	/// <summary>The library sets the token of a repository as the command line does: when it creates one, and on one that exists.</summary>
	[Test]
	public async Task TheLibrarySetsAndForgetsTheTokenOfARepository() {
		// A repository created with a token, as init creates it.
		await CreateRepository("first-token");
		using (var repository = await LocalNotionRepository.Open(_repositoryFolder)) {
			Assert.That(repository.DefaultNotionTokenV2, Is.EqualTo("first-token"));

			// Another token replaces it.
			repository.UpdateNotionTokenV2("second-token");
			await repository.SaveAsync();
		}
		Assert.That((string)ReadRegistry()["notion_token_v2"], Is.EqualTo("second-token"));

		// A blank token forgets it, and the registry mentions none.
		using (var repository = await LocalNotionRepository.Open(_repositoryFolder)) {
			repository.UpdateNotionTokenV2(" ");
			await repository.SaveAsync();
		}
		Assert.That(ReadRegistry().ContainsKey("notion_token_v2"), Is.False);
	}

	/// <summary>
	/// A pull takes the token from its line first, then from the file that the variable names, then from the repository, and reads the
	/// official API alone when none of them gives one.
	/// </summary>
	/// <param name="ofTheLine">The token on the line, or null.</param>
	/// <param name="ofTheFile">The content of the token file, or null for no file.</param>
	/// <param name="ofTheRepository">The token in the registry, or null.</param>
	/// <param name="expected">The token that the gateway is created with.</param>
	[TestCase("line-token", "file-token", "repository-token", "line-token")]
	[TestCase(null, "file-token", "repository-token", "file-token")]
	[TestCase(null, "  file-token\r\n", "repository-token", "file-token", TestName = "ATokenFileIsReadWithoutTheSpaceAroundIt")]
	[TestCase(null, "\r\n", "repository-token", "repository-token", TestName = "AnEmptyTokenFileLeavesTheTokenOfTheRepository")]
	[TestCase(null, null, "repository-token", "repository-token")]
	[TestCase(" ", null, "repository-token", "repository-token", TestName = "ABlankTokenOnTheLineIsNone")]
	[TestCase(null, null, null, null)]
	public async Task APullTakesTheTokenFromTheLineThenTheFileThenTheRepository(string ofTheLine, string ofTheFile, string ofTheRepository, string expected) {
		// A repository, a token file and a line, each with its own token or none.
		using (var repository = await LocalNotionRepository.CreateNew(_repositoryFolder, "synthetic-key", gitSettings: new GitSettings { Enabled = false }, notionTokenV2: ofTheRepository))
			await repository.SaveAsync();
		if (ofTheFile != null) {
			var tokenFile = Path.Combine(_root, "private-api.txt");
			await File.WriteAllTextAsync(tokenFile, ofTheFile);
			Environment.SetEnvironmentVariable(TokenFileVariable, tokenFile);
		}
		var arguments = new Program.PullRepositoryCommandArguments { Path = _repositoryFolder, PullAll = true, Objects = [], Render = false, TokenV2 = ofTheLine, Verbose = true };

		// The pull creates its gateway with the API key of the repository and the token it settled on.
		string givenKey = null;
		var givenToken = "never asked";
		var (exitCode, output) = await Capture(() => Program.ExecutePullCommandAsync(arguments, default, (apiKey, tokenV2, _) => {
			givenKey = apiKey;
			givenToken = tokenV2;
			return new NotionWorkspaceFixture().CreateGateway();
		}));
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(givenKey, Is.EqualTo("synthetic-key"));
		Assert.That(givenToken, Is.EqualTo(expected));

		// No token is written out, even by a verbose pull.
		Assert.That(output, Does.Not.Contain("line-token").And.Not.Contain("file-token").And.Not.Contain("repository-token"));
	}

	/// <summary>A pull without a token says so, names every way of giving one, and goes on with the official API when nobody can be asked.</summary>
	[Test]
	public async Task APullWithoutATokenComplainsAndGoesOn() {
		// A repository without a token, at a console that belongs to a script.
		await CreateRepository(null);
		var console = new ScriptedConsole(false, "never typed");
		Program.TokenV2Console = console;

		// The pull complains, asks nobody and reads the official API alone.
		var (exitCode, output, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(output, Does.Contain("No token_v2 was supplied").And.Contain("--token-v2").And.Contain("NOTION_TOKEN_V2_FILE").And.Contain("notion_token_v2"));
		Assert.That(console.Questions, Is.Zero);
		Assert.That(givenToken, Is.Null);
		Assert.That(ReadRegistry().ContainsKey("notion_token_v2"), Is.False);
	}

	/// <summary>A pull with a token has nothing to complain about and asks nobody.</summary>
	[Test]
	public async Task APullWithATokenAsksNobody() {
		await CreateRepository("repository-token");
		var console = new ScriptedConsole(true, "never typed");
		Program.TokenV2Console = console;
		var (exitCode, output, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(output, Does.Not.Contain("No token_v2 was supplied"));
		Assert.That(console.Questions, Is.Zero);
		Assert.That(givenToken, Is.EqualTo("repository-token"));
	}

	/// <summary>A person at the console is asked for the missing token. The pull reads with it, and the repository keeps it for the pulls that follow.</summary>
	[Test]
	public async Task APersonIsAskedForAMissingTokenWhichTheRepositoryKeeps() {
		// A repository without a token, and a person who pastes one with the space and quotes that a copy can carry.
		await CreateRepository(null);
		var console = new ScriptedConsole(true, " \"typed-token\" ");
		Program.TokenV2Console = console;

		// The pull reads with the token, without writing it out.
		var (exitCode, output, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(console.Questions, Is.EqualTo(1));
		Assert.That(givenToken, Is.EqualTo("typed-token"));
		Assert.That(output, Does.Not.Contain("typed-token"));

		// The registry holds it, so the next pull has it and asks nobody.
		Assert.That((string)ReadRegistry()["notion_token_v2"], Is.EqualTo("typed-token"));
		(exitCode, output, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(console.Questions, Is.EqualTo(1));
		Assert.That(givenToken, Is.EqualTo("typed-token"));
	}

	/// <summary>A person who presses Enter alone goes on without a token and is not asked again by the pulls of the same run, as a sync makes them.</summary>
	[Test]
	public async Task APersonWhoGivesNoTokenIsAskedOnce() {
		await CreateRepository(null);
		var console = new ScriptedConsole(true, "  ");
		Program.TokenV2Console = console;
		var (exitCode, output, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(givenToken, Is.Null);
		Assert.That(output, Does.Contain("Going on without token_v2"));
		(exitCode, output, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(givenToken, Is.Null);
		Assert.That(console.Questions, Is.EqualTo(1));
		Assert.That(ReadRegistry().ContainsKey("notion_token_v2"), Is.False);
	}

	/// <summary>The pull and sync commands read the token from their line.</summary>
	[TestCase("pull")]
	[TestCase("sync")]
	public void ThePullAndSyncLinesTakeAToken(string command) {
		string[] line = [command, "--all", "--token-v2", "line-token"];
		Assert.That(Program.LocalNotionCommandLine.TryParse(line, out Program.PullRepositoryCommandArguments arguments, out var message), Is.True, message);
		Assert.That(arguments.TokenV2, Is.EqualTo("line-token"));
	}

	/// <summary>The gateway of a pull reads the private API when it is given a token, and the official API alone otherwise.</summary>
	/// <param name="tokenV2">The token.</param>
	/// <param name="usesPrivateApi">Whether the gateway reads the private API.</param>
	[TestCase("synthetic-token-v2", true)]
	[TestCase(null, false)]
	[TestCase("", false)]
	[TestCase("  ", false)]
	public void TheGatewayReadsThePrivateApiOnlyWithAToken(string tokenV2, bool usesPrivateApi) {
		// Creating the gateway sends nothing.
		using var gateway = Program.CreateNotionGateway("synthetic-key", tokenV2, new NoOpLogger());
		Assert.That(gateway.UsesPrivateApi, Is.EqualTo(usesPrivateApi));
	}

	// Creates the repository of the test with a token of the private API, or without one.
	private async Task CreateRepository(string tokenV2) {
		using var repository = await LocalNotionRepository.CreateNew(_repositoryFolder, "synthetic-key", gitSettings: new GitSettings { Enabled = false }, notionTokenV2: tokenV2);
		await repository.SaveAsync();
	}

	// Pulls an empty workspace into the repository of the test, and returns what the command wrote and the token its gateway was created with.
	private async Task<(int ExitCode, string Output, string GivenToken)> Pull() {
		var arguments = new Program.PullRepositoryCommandArguments { Path = _repositoryFolder, PullAll = true, Objects = [], Render = false, Verbose = true };
		string givenToken = null;
		var (exitCode, output) = await Capture(() => Program.ExecutePullCommandAsync(arguments, default, (_, tokenV2, _) => {
			givenToken = tokenV2;
			return new NotionWorkspaceFixture().CreateGateway();
		}));
		return (exitCode, output, givenToken);
	}

	// Runs init for the repository folder with further options.
	private Task<(int ExitCode, string Output)> Init(params string[] options) {
		string[] line = ["init", "--path", _repositoryFolder, .. options];
		Assert.That(Program.LocalNotionCommandLine.TryParse(line, out Program.InitRepositoryCommandArguments arguments, out var message), Is.True, message);
		return Capture(() => Program.ExecuteInitCommandAsync(arguments, default));
	}

	private JObject ReadRegistry()
		=> JObject.Parse(File.ReadAllText(Path.Combine(_repositoryFolder, Constants.DefaultRegistryFolderName, Constants.DefaultRegistryFileName)));

	// Runs a command, and returns its exit code and what it wrote. The console is shared, which is why the fixture does not run beside others.
	private static async Task<(int ExitCode, string Output)> Capture(Func<Task<int>> command) {
		using var output = new StringWriter();
		var original = Console.Out;
		Console.SetOut(output);
		try {
			return (await command(), output.ToString());
		} finally {
			Console.SetOut(original);
		}
	}

	// A console that answers what the test scripted, and counts how often it was asked.
	private sealed class ScriptedConsole(bool canAsk, string answer) : ITokenV2Console {

		public int Questions { get; private set; }

		public bool CanAsk => canAsk;

		public string Ask(string question) {
			Questions++;
			return answer;
		}
	}
}
