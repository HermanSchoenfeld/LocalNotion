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
using System.Net;
using System.Threading.Tasks;
using LocalNotion.CLI;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>Covers the cms command.</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
[EmptyUserSecrets]
public class CliCMSTests {

	private const string DatabaseID = "c2c3fd36-bc08-4355-a0db-fb746b88d4a1";

	private const string ParentID = "33a865d7-7bed-48e8-880c-57aa191c55bf";

	private string _root;

	private string _site;

	private string _registryPath;

	private string _originalSecretFile;

	private string _receivedKey;

	private Func<V1.INotionClient> _client;

	/// <summary>Creates an ordinary repository with settings the command must not touch.</summary>
	[SetUp]
	public void SetUp() {
		// No key comes from the environment, and no client exists unless a test provides one.
		_originalSecretFile = Environment.GetEnvironmentVariable("NOTION_API_KEY_FILE");
		Environment.SetEnvironmentVariable("NOTION_API_KEY_FILE", null);
		_receivedKey = null;
		_client = () => throw new AssertionException("The action must not create a Notion client.");
		_root = Path.Combine(Path.GetTempPath(), "localnotion-cms-command-" + Guid.NewGuid().ToString("N"));
		_site = Path.Combine(_root, "site");
		_registryPath = Path.Combine(_site, ".localnotion", "registry.json");
		Directory.CreateDirectory(Path.GetDirectoryName(_registryPath));
		Tools.Json.WriteToFile(_registryPath, new LocalNotionRegistry {
			NotionApiKey = "synthetic-repository-key",
			Paths = new LocalNotionPathProfile { ThemesPathR = Path.Combine(_root, "themes"), BaseUrl = "/", Mode = LocalNotionMode.Online }
		});
	}

	/// <summary>Removes the fixture's folder.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		Environment.SetEnvironmentVariable("NOTION_API_KEY_FILE", _originalSecretFile);
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-cms-command-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>Without an action the command shows the registration and writes nothing.</summary>
	[Test]
	public async Task DisplayDoesNotRewriteTheRegistry() {
		// Compare the registry before and after.
		var before = await File.ReadAllBytesAsync(_registryPath);
		var result = await Run("cms", "--path", _site);
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(result.Output.Trim(), Is.EqualTo(Status(null, null)));
		Assert.That(await File.ReadAllBytesAsync(_registryPath), Is.EqualTo(before));
	}

	/// <summary>A database is registered, unregistered and registered again, and each step says what follows.</summary>
	[Test]
	public async Task RegistrationIsSavedAndUndone() {
		// Register, also without the dashes Notion leaves out of its links.
		var registered = await Run("cms", "--path", _site, "--register", DatabaseID.Replace("-", ""));
		Assert.That(registered.ExitCode, Is.Zero, registered.Output);
		Assert.That(registered.Output, Does.Contain(Status(DatabaseID, null)).And.Contain("localnotion pull --all"));
		Assert.That(registered.Output, Does.Not.Contain("--force"));
		Assert.That((string)ReadRegistry()["cms_database"], Is.EqualTo(DatabaseID));
		Assert.That((string)ReadRegistry()["notion_api_key"], Is.EqualTo("synthetic-repository-key"));

		// Registering it again changes nothing.
		var repeated = await Run("cms", "--path", _site, "--register", DatabaseID);
		Assert.That(repeated.Output.Trim(), Is.EqualTo(Status(DatabaseID, null)));

		// Unregister.
		var unregistered = await Run("cms", "--path", _site, "--unregister");
		Assert.That(unregistered.ExitCode, Is.Zero, unregistered.Output);
		Assert.That(unregistered.Output, Does.Contain(Status(null, DatabaseID)).And.Contain("What was pulled stays"));
		Assert.That(ReadRegistry()["cms_database"].Type, Is.EqualTo(JTokenType.Null));
	}

	/// <summary>What registering leads to depends on what the repository holds.</summary>
	[TestCase(true, false, "localnotion pull --all --force")]
	[TestCase(false, true, "localnotion render --all")]
	public async Task RegisteringNamesTheNextCommand(bool pulledBefore, bool unregisteredBefore, string command) {
		// The database was pulled as an ordinary one, or its website was unregistered.
		var registry = LocalNotionRegistry.Load(_registryPath);
		if (pulledBefore)
			registry.Add(Database());
		if (unregisteredBefore)
			registry.UnregisteredCMS = new UnregisteredCMS { Database = DatabaseID, Items = [new CMSItem { Slug = "page", Title = "Page", Parts = [] }] };
		Tools.Json.WriteToFile(_registryPath, registry);
		var result = await Run("cms", "--path", _site, "--register", DatabaseID);
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(result.Output, Does.Contain(command));
	}

	/// <summary>A second database is refused with the way out of it.</summary>
	[Test]
	public async Task AnotherDatabaseIsRefused() {
		// The first one stays.
		await Run("cms", "--path", _site, "--register", DatabaseID);
		var result = await Run("cms", "--path", _site, "--register", Guid.NewGuid().ToString());
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_REPO_ERROR));
		Assert.That(result.Output, Does.Contain(DatabaseID).And.Contain("cms --remove"));
		Assert.That((string)ReadRegistry()["cms_database"], Is.EqualTo(DatabaseID));
	}

	/// <summary>Removing deletes what was pulled, names how much it was and contacts nobody.</summary>
	[Test]
	public async Task RemovingDeletesWhatWasPulled([Values] bool unregisteredBefore) {
		// Pull a database without pages.
		await Run("cms", "--path", _site, "--register", DatabaseID);
		using (var repository = await LocalNotionRepository.Open(_site)) {
			repository.Resources.Create(Database());
			await repository.SaveAsync();
		}
		if (unregisteredBefore)
			await Run("cms", "--path", _site, "--unregister");

		// Remove it.
		var result = await Run("cms", "--path", _site, "--remove");
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(result.Output, Does.Contain("1 database resources, 0 website pages").And.Contain("Nothing was changed in Notion"));
		Assert.That(ReadRegistry()["cms_database"].Type, Is.EqualTo(JTokenType.Null));
		Assert.That(ReadRegistry()["resources"], Is.Empty);
		Assert.That(ReadRegistry().ContainsKey("unregistered_cms"), Is.False);
	}

	/// <summary>Removing generates the hosting files of a repository that has them, without a failure.</summary>
	[Test]
	public async Task RemovingGeneratesTheHostingFiles() {
		// Enable hosting and let it exist.
		var registry = LocalNotionRegistry.Load(_registryPath);
		registry.NGinxSettings = new NGinxSettings { Enabled = true, ReloadCommand = "synthetic-command-must-not-run" };
		registry.CMSDatabase = DatabaseID;
		registry.Add(Database());
		Tools.Json.WriteToFile(_registryPath, registry);
		var result = await Run("cms", "--path", _site, "--remove");
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(result.Output, Does.Contain("Updating NGINX hosting files").And.Not.Contain("[Error]"));
		Assert.That(File.Exists(Path.Combine(_site, ".localnotion", "nginx", "conf", "ln-urls.conf")), Is.True);
	}

	/// <summary>Without a CMS database, or for another one, there is nothing to remove.</summary>
	[Test]
	public async Task NothingIsRemovedWithoutTheDatabase() {
		// An ordinary repository has none.
		var none = await Run("cms", "--path", _site, "--remove");
		Assert.That(none.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR));
		Assert.That(none.Output, Does.Contain("no CMS database"));

		// The registered one is not another one.
		await Run("cms", "--path", _site, "--register", DatabaseID);
		var other = await Run("cms", "--path", _site, "--remove", "--database", Guid.NewGuid().ToString());
		Assert.That(other.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR));
		Assert.That((string)ReadRegistry()["cms_database"], Is.EqualTo(DatabaseID));
	}

	/// <summary>Adding is creating, with the repository's key when there is one.</summary>
	[TestCase(true)]
	[TestCase(false)]
	public async Task AddCreatesTheDatabase(bool explicitKey) {
		// The repository is only read.
		var transport = new RecordingNotionTransport();
		_client = transport.CreateClient;
		var before = await File.ReadAllBytesAsync(_registryPath);
		string[] key = explicitKey ? ["--key", "synthetic-explicit-key"] : [];
		var result = await Run(["cms", "--path", _site, "--add", "--parent", ParentID, "--title", "Second site", .. key]);
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(transport.CreateCount, Is.EqualTo(1));
		Assert.That((string)transport.Body["title"][0]["text"]["content"], Is.EqualTo("Second site"));
		Assert.That(_receivedKey, Is.EqualTo(explicitKey ? "synthetic-explicit-key" : "synthetic-repository-key"));
		Assert.That(result.Output, Does.Contain("localnotion cms --register").And.Not.Contain("synthetic"));
		Assert.That(await File.ReadAllBytesAsync(_registryPath), Is.EqualTo(before));
	}

	/// <summary>Adding needs a parent, and its title has a default.</summary>
	[Test]
	public async Task AddNeedsAParentAndDefaultsTheTitle() {
		// Without a parent nothing is sent.
		var transport = new RecordingNotionTransport();
		_client = transport.CreateClient;
		var missing = await Run("cms", "--path", _site, "--add");
		Assert.That(missing.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR));
		Assert.That(transport.CreateCount, Is.Zero);

		// The default title is My Website.
		await Run("cms", "--path", _site, "--add", "--parent", ParentID);
		Assert.That((string)transport.Body["title"][0]["text"]["content"], Is.EqualTo("My Website"));
	}

	/// <summary>Fixing adds what the registered database lacks, names it and succeeds when nothing is left.</summary>
	[Test]
	public async Task FixCompletesTheRegisteredDatabase() {
		// The database lacks a property and two themes.
		var transport = new CMSRepairTransport();
		transport.Schema.Remove("Keywords");
		transport.RemoveOptions("Themes", "navbar_refined", "navbar_standard");
		_client = transport.CreateClient;
		await Run("cms", "--path", _site, "--register", DatabaseID);
		var result = await Run("cms", "--path", _site, "--fix");
		Assert.That(result.ExitCode, Is.Zero, result.Output);
		Assert.That(_receivedKey, Is.EqualTo("synthetic-repository-key"));
		Assert.That(result.Output, Does.Contain("Added property 'Keywords'").And.Contain("Added 2 choices to 'Themes': "));
		Assert.That(result.Output, Does.Contain("navbar_refined").And.Contain("navbar_standard"));
		Assert.That(result.Output, Does.Not.Contain("synthetic"));

		// Nothing is left for a second run.
		var repeated = await Run("cms", "--path", _site, "--fix");
		Assert.That(repeated.ExitCode, Is.Zero, repeated.Output);
		Assert.That(repeated.Output, Does.Contain("all properties and choices").And.Not.Contain("Added"));
	}

	/// <summary>What the owner has to change is named, and the exit code tells that it is left.</summary>
	[Test]
	public async Task FixReportsWhatIsLeft() {
		// A property has another type, outside any repository.
		var transport = new CMSRepairTransport();
		transport.SetProperty("Summary", "url");
		transport.Schema.Remove("Keywords");
		_client = transport.CreateClient;
		var result = await Run("cms", "--path", _root, "--fix", "--database", DatabaseID, "--key", "synthetic-explicit-key");
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_INCOMPLETE), result.Output);
		Assert.That(result.Output, Does.Contain("Added property 'Keywords'").And.Contain("The type of 'Summary' is url and must be rich_text."));
		Assert.That(result.Output, Does.Not.Contain("all properties and choices"));
	}

	/// <summary>Fixing needs a database and a key before it contacts Notion.</summary>
	[Test]
	public async Task FixNeedsADatabaseAndAKey() {
		// The repository has no registration, and the other folder no key.
		var database = await Run("cms", "--path", _site, "--fix");
		Assert.That(database.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR));
		Assert.That(database.Output, Does.Contain("--database"));
		var key = await Run("cms", "--path", _root, "--fix", "--database", DatabaseID);
		Assert.That(key.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR));
		Assert.That(key.Output, Does.Contain("NOTION_API_KEY_FILE"));
	}

	/// <summary>A failure is named without what Notion answered.</summary>
	[TestCase(HttpStatusCode.Unauthorized, "API key")]
	[TestCase(HttpStatusCode.Forbidden, "update-content")]
	[TestCase(HttpStatusCode.NotFound, "share the database")]
	[TestCase(HttpStatusCode.TooManyRequests, "rate limit")]
	public async Task FixReportsARejectionWithoutItsContent(HttpStatusCode statusCode, string guidance) {
		// The answer holds something private.
		var transport = new CMSRepairTransport { Fail = _ => new V1.NotionApiException(statusCode, null, "synthetic-private-response") };
		_client = transport.CreateClient;
		var result = await Run("cms", "--path", _site, "--fix", "--database", DatabaseID);
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_FAIL));
		Assert.That(result.Output, Does.Contain($"HTTP {(int)statusCode}").And.Contain(guidance).And.Not.Contain("synthetic"));
	}

	/// <summary>An interrupted fix says what stays, and names a row it could not move to the trash.</summary>
	[TestCase("PATCH /v1/pages/", "https://www.notion.so/")]
	[TestCase("POST /v1/pages", "running the command again adds the rest")]
	[TestCase("GET /v1/data_sources/", "What was added stays")]
	public async Task FixReportsAnInterruption(string request, string message) {
		// Let the row be needed, and one kind of request fail.
		var transport = new CMSRepairTransport();
		transport.Fail = address => address.StartsWith(request, StringComparison.Ordinal) ? new IOException("synthetic-private-response") : null;
		transport.RemoveOptions("Themes", "navbar_refined");
		_client = transport.CreateClient;
		var result = await Run("cms", "--path", _site, "--fix", "--database", DatabaseID);
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_FAIL));
		Assert.That(result.Output, Does.Contain(message).And.Not.Contain("synthetic"));
	}

	/// <summary>One command does one thing, and each option belongs to its action.</summary>
	[TestCase("Choose one", "--add", "--fix")]
	[TestCase("Choose one", "--unregister", "--remove")]
	[TestCase("Choose one", "--register", DatabaseID, "--fix")]
	[TestCase("--parent and --title", "--parent", ParentID)]
	[TestCase("--parent and --title", "--fix", "--title", "Title")]
	[TestCase("--database applies", "--database", DatabaseID)]
	[TestCase("--database applies", "--unregister", "--database", DatabaseID)]
	[TestCase("ID of a CMS database", "--register", "not-an-id")]
	[TestCase("ID of a CMS database", "--register", "00000000-0000-0000-0000-000000000000")]
	[TestCase("ID of a CMS database", "--fix", "--database", "not-an-id")]
	public async Task InvalidCombinationIsRejected(string message, params string[] options) {
		// Nothing is written.
		var before = await File.ReadAllBytesAsync(_registryPath);
		var result = await Run(["cms", "--path", _site, .. options]);
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR), result.Output);
		Assert.That(result.Output, Does.Contain(message));
		Assert.That(await File.ReadAllBytesAsync(_registryPath), Is.EqualTo(before));
	}

	/// <summary>An option that names a database needs one.</summary>
	[TestCase("--register")]
	[TestCase("--fix", "--database")]
	public async Task MissingDatabaseIsRejected(params string[] options) {
		// The parser reports the option.
		var result = await Run(["cms", "--path", _site, .. options]);
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_COMMANDLINE_ERROR), result.Output);
	}

	/// <summary>A folder without a repository is reported as such.</summary>
	[TestCase]
	[TestCase("--register", DatabaseID)]
	[TestCase("--remove")]
	public async Task MissingRepositoryIsReported(params string[] options) {
		// Neither the folder nor a registry exists.
		var result = await Run(["cms", "--path", Path.Combine(_root, "missing"), .. options]);
		Assert.That(result.ExitCode, Is.EqualTo(Constants.ERRORCODE_REPO_NOT_FOUND), result.Output);
	}

	/// <summary>The help names the command and its actions.</summary>
	[TestCase("--help")]
	[TestCase("cms", "--help")]
	public async Task HelpNamesTheActions(params string[] arguments) {
		// The general help lists the command, and no longer the create-cms alias it replaced.
		var result = await Run(arguments);
		Assert.That(result.Output, arguments.Length > 1
			? Does.Contain("--add").And.Contain("--register").And.Contain("--unregister").And.Contain("--remove").And.Contain("--fix").And.Contain("--database")
			: Does.Contain("cms ").And.Not.Contain("create-cms"));
	}

	/// <summary>The database as a pull registers it.</summary>
	private static LocalNotionDatabase Database()
		=> new() { ID = DatabaseID, PrimaryDataSourceID = Guid.NewGuid().ToString(), Name = "cms", Title = "CMS", Keywords = [] };

	/// <summary>What the command prints about a registration.</summary>
	private static string Status(string database, string unregistered)
		=> new JObject { ["cms"] = new JObject { ["database"] = database, ["unregistered"] = unregistered } }.ToString(Newtonsoft.Json.Formatting.None);

	/// <summary>Runs a command and returns its exit code and what it printed.</summary>
	private async Task<(int ExitCode, string Output)> Run(params string[] arguments) {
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

		// A line that runs no cms command, such as help or a mistake, is answered by the program itself and needs no client.
		if (!Program.LocalNotionCommandLine.TryParse(arguments, out Program.CMSCommandArguments cms, out _))
			return (await LocalNotionFramework.RunProgramAsync(arguments), output.ToString());

		// Run the cms command that the line names, as the program does, with the client of the test.
		var exitCode = await Program.ExecuteCommandAsync(cms, (command, token) => Program.ExecuteCMSCommandAsync(command, token, key => {
			_receivedKey = key;
			return _client();
		}));
		return (exitCode, output.ToString());
	}

	/// <summary>The registry on disk.</summary>
	private JObject ReadRegistry() => JObject.Parse(File.ReadAllText(_registryPath));
}
