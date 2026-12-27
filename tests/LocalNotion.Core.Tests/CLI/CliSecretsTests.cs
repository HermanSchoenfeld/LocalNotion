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
/// The user's secrets, which keep the Notion API key and the <c>token_v2</c> for every repository of the user: the secrets command that sets,
/// removes and lists them, the order in which a pull looks for the key, and the move of the credentials that a registry of an earlier
/// release holds. No value is ever written out.
/// </summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
[EmptyUserSecrets]
public class CliSecretsTests {
	private const string KeyFileVariable = "NOTION_API_KEY_FILE";
	private const string TokenFileVariable = "NOTION_TOKEN_V2_FILE";
	private string _root;
	private string _repositoryFolder;
	private string _originalKeyFile;
	private string _originalTokenFile;

	/// <summary>Creates the folder of the test, and clears the variables so that the machine's own credential files play no part.</summary>
	[SetUp]
	public void SetUp() {
		_root = Path.Combine(Path.GetTempPath(), "localnotion-secrets-" + Guid.NewGuid().ToString("N"));
		_repositoryFolder = Path.Combine(_root, "repository");
		Directory.CreateDirectory(_repositoryFolder);
		_originalKeyFile = Environment.GetEnvironmentVariable(KeyFileVariable);
		_originalTokenFile = Environment.GetEnvironmentVariable(TokenFileVariable);
		Environment.SetEnvironmentVariable(KeyFileVariable, null);
		Environment.SetEnvironmentVariable(TokenFileVariable, null);

		// No test waits for an answer at the console of the test run.
		Program.TokenV2Console = new ScriptedConsole(false, null);
	}

	/// <summary>Restores the variables and deletes the folder.</summary>
	[TearDown]
	public void TearDown() {
		// Nothing outside the temporary folder is deleted.
		Environment.SetEnvironmentVariable(KeyFileVariable, _originalKeyFile);
		Environment.SetEnvironmentVariable(TokenFileVariable, _originalTokenFile);
		Program.TokenV2Console = null;
		Assert.That(Path.GetFileName(Path.GetFullPath(_root)), Does.StartWith("localnotion-secrets-"));
		Directory.Delete(_root, true);
	}

	/// <summary>A pull moves the API key and the token of a registry of an earlier release into the user's secrets, and the registry forgets them.</summary>
	[Test]
	public async Task APullMovesTheCredentialsOfTheRegistryIntoTheSecrets() {
		// A repository whose registry holds both credentials, as earlier releases kept them.
		await CreateRepository("registry-key", "registry-token");

		// The pull reads with them, and says it moved them without writing them out.
		var (exitCode, output, givenKey, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That((givenKey, givenToken), Is.EqualTo(("registry-key", "registry-token")));
		Assert.That(output, Does.Contain("notion_api_key was moved").And.Contain("notion_token_v2 was moved"));
		Assert.That(output, Does.Not.Contain("registry-key").And.Not.Contain("registry-token"));

		// The secrets hold them and the saved registry mentions neither.
		Assert.That(Program.UserSecrets.Get("notion_api_key"), Is.EqualTo("registry-key"));
		Assert.That(Program.UserSecrets.Get("notion_token_v2"), Is.EqualTo("registry-token"));
		Assert.That(ReadRegistry().ContainsKey("notion_api_key"), Is.False);
		Assert.That(ReadRegistry().ContainsKey("notion_token_v2"), Is.False);
	}

	/// <summary>A registry credential that the secrets already hold with the same value is forgotten by the registry, and the secrets are unchanged.</summary>
	[Test]
	public async Task ACredentialTheSecretsAlreadyHoldIsForgottenByTheRegistry() {
		Program.UserSecrets.Set("notion_api_key", "shared-key");
		await CreateRepository("shared-key", null);
		var (exitCode, output, givenKey, _) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(givenKey, Is.EqualTo("shared-key"));
		Assert.That(ReadRegistry().ContainsKey("notion_api_key"), Is.False);
		Assert.That(Program.UserSecrets.Get("notion_api_key"), Is.EqualTo("shared-key"));
	}

	/// <summary>
	/// A registry key that differs from the one the secrets hold is removed from the registry, because the registry keeps no key. The secrets
	/// keep theirs, which moving the registry's would replace for every other repository. The pull uses the secrets' key and warns how to keep
	/// the registry's instead, and the token, which the secrets lacked, is moved all the same.
	/// </summary>
	[Test]
	public async Task AKeyTheSecretsHoldWithAnotherValueIsRemovedFromTheRegistry() {
		// The secrets hold another key than the registry.
		Program.UserSecrets.Set("notion_api_key", "secret-key");
		await CreateRepository("registry-key", "registry-token");

		// The pull reads with the secrets' key and warns without writing either key out.
		var (exitCode, output, givenKey, givenToken) = await Pull();
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That((givenKey, givenToken), Is.EqualTo(("secret-key", "registry-token")));
		Assert.That(output, Does.Contain("differs from the one in your user secrets").And.Contain("localnotion secrets set notion_api_key"));
		Assert.That(output, Does.Not.Contain("secret-key").And.Not.Contain("registry-key"));

		// The registry mentions neither credential, and the secrets keep their key and gained the token.
		Assert.That(ReadRegistry().ContainsKey("notion_api_key"), Is.False);
		Assert.That(ReadRegistry().ContainsKey("notion_token_v2"), Is.False);
		Assert.That(Program.UserSecrets.Get("notion_api_key"), Is.EqualTo("secret-key"));
		Assert.That(Program.UserSecrets.Get("notion_token_v2"), Is.EqualTo("registry-token"));
	}

	/// <summary>A pull takes the API key from its line first, then from the file that the variable names, then from the user's secrets.</summary>
	/// <param name="ofTheLine">The key on the line, or null.</param>
	/// <param name="ofTheFile">The content of the key file, or null for no file.</param>
	/// <param name="ofTheSecrets">The key in the user's secrets, or null.</param>
	/// <param name="expected">The key that the gateway is created with.</param>
	[TestCase("line-key", "file-key", "secret-key", "line-key")]
	[TestCase(null, "file-key", "secret-key", "file-key")]
	[TestCase(null, null, "secret-key", "secret-key")]
	[TestCase(null, "\r\n", "secret-key", "secret-key", TestName = "AnEmptyKeyFileLeavesTheKeyOfTheSecrets")]
	public async Task APullTakesTheKeyFromTheLineThenTheFileThenTheSecrets(string ofTheLine, string ofTheFile, string ofTheSecrets, string expected) {
		// A repository without a key, and the secrets, a key file and a line, each with its own key or none.
		await CreateRepository(null, "registry-token");
		if (ofTheSecrets != null)
			Program.UserSecrets.Set("notion_api_key", ofTheSecrets);
		if (ofTheFile != null) {
			var keyFile = Path.Combine(_root, "api-key.txt");
			await File.WriteAllTextAsync(keyFile, ofTheFile);
			Environment.SetEnvironmentVariable(KeyFileVariable, keyFile);
		}

		// The pull creates its gateway with the key it settled on, and writes none out.
		var (exitCode, output, givenKey, _) = await Pull(ofTheLine);
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(givenKey, Is.EqualTo(expected));
		Assert.That(output, Does.Not.Contain("line-key").And.Not.Contain("file-key").And.Not.Contain("secret-key"));
	}

	/// <summary>A pull without a key anywhere names every place a key is looked for, the user's secrets included, and pulls nothing.</summary>
	[Test]
	public async Task APullWithoutAKeyNamesTheSecrets() {
		await CreateRepository(null, null);
		var (exitCode, output, givenKey, _) = await Pull();
		Assert.That(exitCode, Is.Not.EqualTo(Constants.ERRORCODE_OK));
		Assert.That(givenKey, Is.Null);
		Assert.That(output, Does.Contain("--key").And.Contain("NOTION_API_KEY_FILE").And.Contain("localnotion secrets set notion_api_key"));
	}

	/// <summary>The secrets command reads each action and the name of a credential, and refuses another name or no action.</summary>
	[Test]
	public void TheLineNamesAnActionAndACredential() {
		// Each action, with the name that the user's secrets keep the credential under.
		Assert.That(Program.LocalNotionCommandLine.TryParse(["secrets", "set", "notion_api_key"], out Program.SecretsActionArgumentsBase set, out var message), Is.True,
			message);
		Assert.That(set, Is.TypeOf<Program.SetSecretCommandArguments>().With.Property("Name").EqualTo(LocalNotionSecret.NotionApiKey));
		Assert.That(Program.LocalNotionCommandLine.TryParse(["secrets", "remove", "notion_token_v2"], out Program.SecretsActionArgumentsBase remove, out message),
			Is.True, message);
		Assert.That(remove, Is.TypeOf<Program.RemoveSecretCommandArguments>().With.Property("Name").EqualTo(LocalNotionSecret.NotionTokenV2));
		Assert.That(Program.LocalNotionCommandLine.TryParse(["secrets", "list"], out Program.SecretsActionArgumentsBase list, out message), Is.True, message);
		Assert.That(list, Is.TypeOf<Program.ListSecretsCommandArguments>());

		// The program runs what the line returns, another name, a missing name and a missing action are refused.
		Assert.That(Program.LocalNotionCommandLine.TryParse(["secrets", "list"], out Program.CommandArgumentsBase command, out message), Is.True, message);
		Assert.That(command, Is.InstanceOf<Program.SecretsActionArgumentsBase>());
		Assert.That(Program.LocalNotionCommandLine.TryParse(["secrets", "set", "password"], out Program.SecretsActionArgumentsBase _, out _), Is.False);
		Assert.That(Program.LocalNotionCommandLine.TryParse(["secrets", "set"], out Program.SecretsActionArgumentsBase _, out _), Is.False);
		Assert.That(Program.LocalNotionCommandLine.TryParse(["secrets"], out Program.SecretsActionArgumentsBase _, out _), Is.False);
	}

	/// <summary>A script gives the value on standard input, with the space and the quotes a copy can carry, and the command does not write it out.</summary>
	[Test]
	public async Task ASecretIsReadFromStandardInput() {
		var (exitCode, output) = await Secrets(new ScriptedConsole(false, "never typed"), " \"piped-key\"\r\n", "set", "notion_api_key");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(Program.UserSecrets.Get("notion_api_key"), Is.EqualTo("piped-key"));
		Assert.That(output, Does.Not.Contain("piped-key"));
	}

	/// <summary>A person at the console is asked for the value once, which is typed unseen and replaces the one kept before.</summary>
	[Test]
	public async Task APersonTypesTheSecretUnseen() {
		Program.UserSecrets.Set("notion_token_v2", "earlier-token");
		var console = new ScriptedConsole(true, " typed-token ");
		var (exitCode, output) = await Secrets(console, "never read", "set", "notion_token_v2");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(console.Questions, Is.EqualTo(1));
		Assert.That(Program.UserSecrets.Get("notion_token_v2"), Is.EqualTo("typed-token"));
		Assert.That(output, Does.Not.Contain("typed-token"));
	}

	/// <summary>An empty value stores nothing and leaves what was kept before.</summary>
	[Test]
	public async Task AnEmptyValueStoresNothing() {
		Program.UserSecrets.Set("notion_api_key", "earlier-key");
		var (exitCode, output) = await Secrets(new ScriptedConsole(false, null), "  \r\n", "set", "notion_api_key");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR), output);
		Assert.That(output, Does.Contain("nothing was stored"));
		Assert.That(Program.UserSecrets.Get("notion_api_key"), Is.EqualTo("earlier-key"));
	}

	/// <summary>A list names the kept credentials in order, one to a line, and never a value.</summary>
	[Test]
	public async Task AListNamesTheSecretsWithoutTheirValues() {
		Program.UserSecrets.Set("notion_token_v2", "kept-token");
		Program.UserSecrets.Set("notion_api_key", "kept-key");
		var (exitCode, output) = await Secrets(new ScriptedConsole(false, null), "", "list");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries), Is.EqualTo(new[] { "notion_api_key", "notion_token_v2" }));
	}

	/// <summary>A removal forgets a kept credential, and a credential that is not kept is reported as a mistake.</summary>
	[Test]
	public async Task ARemovalForgetsAKeptSecret() {
		Program.UserSecrets.Set("notion_api_key", "kept-key");
		var (exitCode, output) = await Secrets(new ScriptedConsole(false, null), "", "remove", "notion_api_key");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_OK), output);
		Assert.That(Program.UserSecrets.Contains("notion_api_key"), Is.False);
		(exitCode, output) = await Secrets(new ScriptedConsole(false, null), "", "remove", "notion_api_key");
		Assert.That(exitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR), output);
		Assert.That(output, Does.Contain("No notion_api_key is kept"));
	}

	// Creates the repository of the test, whose registry holds the credentials of an earlier release, or none.
	private async Task CreateRepository(string apiKey, string tokenV2) {
		using var repository = await LocalNotionRepository.CreateNew(_repositoryFolder, apiKey, gitSettings: new GitSettings { Enabled = false }, notionTokenV2: tokenV2);
		await repository.SaveAsync();
	}

	// Pulls an empty workspace into the repository of the test, and returns what the command wrote and the credentials of its gateway.
	private async Task<(int ExitCode, string Output, string GivenKey, string GivenToken)> Pull(string apiKey = null) {
		var arguments = new Program.PullRepositoryCommandArguments {
			Path = _repositoryFolder, PullAll = true, Objects = [], Render = false, APIKey = apiKey, Verbose = true
		};
		string givenKey = null;
		string givenToken = null;
		var (exitCode, output) = await Capture(null, () => Program.ExecutePullCommandAsync(arguments, default, (key, token, _) => {
			givenKey = key;
			givenToken = token;
			return new NotionWorkspaceFixture().CreateGateway();
		}));
		return (exitCode, output, givenKey, givenToken);
	}

	// Runs the secrets command with a line, a console and what standard input gives.
	private static Task<(int ExitCode, string Output)> Secrets(ScriptedConsole console, string input, params string[] action) {
		string[] line = ["secrets", .. action];
		Assert.That(Program.LocalNotionCommandLine.TryParse(line, out Program.SecretsActionArgumentsBase arguments, out var message), Is.True, message);
		Program.TokenV2Console = console;
		return Capture(input, () => Program.ExecuteSecretsCommandAsync(arguments, default));
	}

	private JObject ReadRegistry()
		=> JObject.Parse(File.ReadAllText(Path.Combine(_repositoryFolder, Constants.DefaultRegistryFolderName, Constants.DefaultRegistryFileName)));

	// Runs a command with what standard input gives, and returns its exit code and what it wrote to either stream. The console is shared,
	// which is why the fixture does not run beside others.
	private static async Task<(int ExitCode, string Output)> Capture(string input, Func<Task<int>> command) {
		using var output = new StringWriter();
		var (originalIn, originalOut, originalError) = (Console.In, Console.Out, Console.Error);
		Console.SetIn(new StringReader(input ?? string.Empty));
		Console.SetOut(output);
		Console.SetError(output);
		try {
			return (await command(), output.ToString());
		} finally {
			Console.SetIn(originalIn);
			Console.SetOut(originalOut);
			Console.SetError(originalError);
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
