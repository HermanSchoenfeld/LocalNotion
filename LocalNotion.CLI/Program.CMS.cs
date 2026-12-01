// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Text;
using LocalNotion.Core;
using Newtonsoft.Json.Linq;
using Notion.Client;
using Sphere10.Framework;

namespace LocalNotion.CLI;

// The cms command.
public static partial class Program {

	/// <summary>Displays the CMS database of a repository, or adds, registers, unregisters, removes or fixes one.</summary>
	/// <param name="arguments">The arguments.</param>
	/// <param name="cancellationToken">Cancels the command.</param>
	/// <param name="clientFactory">Creates the client for an API key, or null for the client that suits the action.</param>
	public static async Task<int> ExecuteCMSCommandAsync(
		CMSCommandArguments arguments,
		CancellationToken cancellationToken,
		Func<string, INotionClient> clientFactory = null
	) {
		// One command does one thing, and each option belongs to its action.
		Guard.ArgumentNotNull(arguments, nameof(arguments));
		var register = arguments.Register?.FirstOrDefault();
		var database = arguments.Database?.FirstOrDefault();
		var problem = new[] { arguments.Add, register != null, arguments.Unregister, arguments.Remove, arguments.Fix }.Count(action => action) > 1
			? "Choose one of --add, --register, --unregister, --remove and --fix."
			: (arguments.Parent ?? arguments.Title) != null && !arguments.Add
				? "--parent and --title apply to --add."
				: database != null && !arguments.Remove && !arguments.Fix
					? "--database applies to --remove and --fix."
					: new[] { register, database }.Any(id => id != null && (!Guid.TryParse(id, out var value) || value == Guid.Empty))
						? "Provide the ID of a CMS database."
						: null;
		if (problem != null) {
			Console.Error.WriteLine(problem);
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}

		// Adding and fixing work in Notion, the others in the repository.
		if (arguments.Add)
			return await ExecuteAddCMSAsync(arguments, cancellationToken, clientFactory ?? CreateNotionClient);
		if (arguments.Fix)
			return await ExecuteFixCMSAsync(arguments, database, cancellationToken, clientFactory);
		try {
			cancellationToken.ThrowIfCancellationRequested();
			await using var repo = await OpenRepository(ToFullPath(arguments.Path ?? GetDefaultRepoFolder()));
			cancellationToken.ThrowIfCancellationRequested();
			return arguments.Remove
				? await RemoveCMSAsync(repo, database, cancellationToken)
				: await RegisterCMSAsync(repo, register, arguments.Unregister);
		} catch (Exception error) when (TryDescribeSettingsError(error, "CMS", out var description, out var exitCode)) {
			Console.Error.WriteLine(description);
			return exitCode;
		}
	}

	/// <summary>Describes why a command could not read or change the settings of a repository, without their content.</summary>
	private static bool TryDescribeSettingsError(Exception error, string settings, out string description, out int exitCode) {
		// Anything else is a fault of the command.
		const string notOpened = "Unable to open or save the Local Notion repository. Check its permissions and stop other repository writers before retrying.";
		(description, exitCode) = error switch {
			OperationCanceledException => ($"The {settings} configuration was cancelled. No change was saved.", Constants.ERRORCODE_CANCELLED),
			FileNotFoundException or DirectoryNotFoundException =>
				("Repository not found: select a folder containing .localnotion/registry.json with --path.", Constants.ERRORCODE_REPO_NOT_FOUND),
			Newtonsoft.Json.JsonException or InvalidDataException or DecoderFallbackException =>
				($"Unable to read {settings} settings: the registry must contain a valid Local Notion repository configuration.", Constants.ERRORCODE_REPO_ERROR),
			IOException or UnauthorizedAccessException or InvalidOperationException => (notOpened, Constants.ERRORCODE_REPO_ERROR),
			_ => (null, Constants.ERRORCODE_FAIL)
		};
		return description != null;
	}

	private static Task<int> ExecuteAddCMSAsync(CMSCommandArguments arguments, CancellationToken cancellationToken, Func<string, INotionClient> clientFactory) {
		// The repository is only a source of the API key, and need not exist unless it was asked for.
		var path = arguments.Path ?? GetDefaultRepoFolder();
		var creation = new CreateCMSCommandArguments {
			Parent = arguments.Parent,
			APIKey = arguments.APIKey,
			Path = arguments.Path != null || LocalNotionRepository.Exists(ToFullPath(path)) ? path : null,
			Verbose = arguments.Verbose
		};
		creation.Title = arguments.Title ?? creation.Title;
		return ExecuteCreateCMSCommandAsync(creation, cancellationToken, clientFactory);
	}

	private static async Task<int> RegisterCMSAsync(ILocalNotionRepository repo, string register, bool unregister) {
		// Save a changed registration. Without one the command only reads.
		var previous = repo.CMSDatabaseID;
		var keptItems = repo.UnregisteredCMS?.Items.Length ?? 0;
		try {
			if (register != null || unregister)
				repo.UpdateCMSDatabase(register);
		} catch (InvalidOperationException error) {
			Console.Error.WriteLine(error.Message + " Remove it first: localnotion cms --remove");
			return Constants.ERRORCODE_REPO_ERROR;
		}
		await repo.SaveAsync();

		// Report the registration, and what follows from a changed one.
		Console.WriteLine(new JObject {
			["cms"] = new JObject { ["database"] = repo.CMSDatabaseID, ["unregistered"] = repo.UnregisteredCMS?.Database }
		}.ToString(Newtonsoft.Json.Formatting.None));
		if (repo.CMSDatabaseID == previous)
			return Constants.ERRORCODE_OK;
		Console.Error.WriteLine(
			unregister ? "The website is no longer rendered, and is no longer hosted once its hosting files are generated again. What was pulled stays." :
			keptItems > 0 ? "The website of this database is back. Render its pages: localnotion render --all" :
			repo.Resources.Contains(repo.CMSDatabaseID) ? "Pages pulled before are ordinary pages. Pull them as a website: localnotion pull --all --force" :
			"Pull the website: localnotion pull --all"
		);
		return Constants.ERRORCODE_OK;
	}

	private static async Task<int> RemoveCMSAsync(ILocalNotionRepository repo, string database, CancellationToken cancellationToken) {
		// A repository has one CMS database, registered or not.
		var consoleLogger = new ConsoleLogger { Options = LogOptions.UserDisplayProfile };
		database ??= repo.CMSDatabaseID ?? repo.UnregisteredCMS?.Database;
		if (database is null) {
			consoleLogger.Error("The repository has no CMS database.");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}
		CMSDatabaseRemoval removal;
		try {
			removal = repo.RemoveCMSDatabase(database);
		} catch (InvalidOperationException error) {
			consoleLogger.Error(error.Message);
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}
		await repo.SaveAsync();

		// Publish the removal like that of other resources.
		if (repo.NGinxSettings.Enabled) {
			try {
				consoleLogger.Info($"Updating NGINX hosting files: {await NginxMappingsGenerator.GenerateNGinxFiles(repo)}");
			} catch (Exception error) {
				consoleLogger.Exception(error);
			}
		}
		if (repo.GitSettings.Enabled)
			await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken);
		var kinds = removal.Resources.GroupBy(resource => resource.Type).Select(group => $"{group.Count()} {group.Key.ToString().ToLowerInvariant()} resources");
		consoleLogger.Info($"Removed CMS database {database} from the repository: {string.Join(", ", kinds.Append($"{removal.Items.Length} website pages"))}");
		consoleLogger.Info("Nothing was changed in Notion.");
		return Constants.ERRORCODE_OK;
	}

	private static async Task<int> ExecuteFixCMSAsync(
		CMSCommandArguments arguments,
		string database,
		CancellationToken cancellationToken,
		Func<string, INotionClient> clientFactory
	) {
		// Read the registration and the credentials only. Opening a repository can deploy themes and is unnecessary here.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		try {
			cancellationToken.ThrowIfCancellationRequested();
			var registryFile = Path.Combine(ToFullPath(arguments.Path ?? GetDefaultRepoFolder()), Constants.DefaultRegistryFolderName, Constants.DefaultRegistryFileName);
			var registry = File.Exists(registryFile) ? JObject.Parse(await File.ReadAllTextAsync(registryFile, cancellationToken)) : null;
			database ??= (string)registry?["cms_database"];
			if (database is null) {
				consoleLogger.Error("Provide --database, or --path to a repository with a registered CMS database.");
				return Constants.ERRORCODE_COMMANDLINE_ERROR;
			}
			var apiKey = ResolveNotionApiKey(arguments.APIKey, (string)registry?["notion_api_key"]);
			if (string.IsNullOrWhiteSpace(apiKey)) {
				consoleLogger.Error("Provide an API key through --key, NOTION_API_KEY_FILE, or --path to an existing repository.");
				return Constants.ERRORCODE_COMMANDLINE_ERROR;
			}

			// Add what is missing, and name what is left.
			var client = clientFactory?.Invoke(apiKey) ?? CreateRetryingNotionClient(apiKey, consoleLogger);
			var repair = await new CMSDatabaseRepairer(client).RepairAsync(Guid.Parse(database), cancellationToken);
			foreach (var property in repair.Added.MissingProperties)
				consoleLogger.Info($"Added property '{property}'");
			foreach (var options in repair.Added.MissingOptions)
				consoleLogger.Info($"Added {options.Options.Length} choices to '{options.Property}': {string.Join(", ", options.Options)}");
			foreach (var property in repair.Remaining.MissingProperties)
				consoleLogger.Warning($"Property '{property}' could not be added.");
			foreach (var options in repair.Remaining.MissingOptions)
				consoleLogger.Warning($"{options.Options.Length} choices of '{options.Property}' could not be added: {string.Join(", ", options.Options)}");
			foreach (var incompatibility in repair.Remaining.Incompatibilities)
				consoleLogger.Warning(incompatibility);
			if (!repair.Remaining.IsCompliant)
				return Constants.ERRORCODE_INCOMPLETE;
			consoleLogger.Info("The CMS database has all properties and choices of the template.");
			return Constants.ERRORCODE_OK;
		} catch (OperationCanceledException) {
			consoleLogger.Warning("Cancelled. What was added to the CMS database stays, and running the command again adds the rest.");
			return Constants.ERRORCODE_CANCELLED;
		} catch (CMSDatabaseRepairException error) {
			consoleLogger.Error("Not all choices were added. What was added stays, and running the command again adds the rest.");
			if (error.SetupPageID != Guid.Empty)
				consoleLogger.Warning(error.SetupPageArchived
					? "The temporary setup row was moved to the trash."
					: $"Move the temporary Hidden setup row to the trash: https://www.notion.so/{error.SetupPageID:N}");
			return error.InnerException is OperationCanceledException ? Constants.ERRORCODE_CANCELLED : Constants.ERRORCODE_FAIL;
		} catch (NotionApiException error) {
			// API messages may echo input. Keep authentication data and raw responses out of output and logs.
			var guidance = (int)error.StatusCode switch {
				401 => "Check the selected integration API key; Notion did not accept it.",
				403 => "Check the integration's read-content, insert-content and update-content capabilities and its access to the database.",
				404 => "Check the database ID and share the database with the integration.",
				429 => "Notion's rate limit was reached. Wait before retrying.",
				_ => "Check the database and the integration's capabilities."
			};
			consoleLogger.Error($"Notion rejected the request (HTTP {(int)error.StatusCode}). {guidance} What was added stays.");
			return Constants.ERRORCODE_FAIL;
		} catch (Newtonsoft.Json.JsonException) {
			consoleLogger.Error("Unable to read the CMS template, repository registry, or Notion response.");
			return Constants.ERRORCODE_FAIL;
		} catch (Exception error) when (error is IOException or UnauthorizedAccessException or HttpRequestException or TimeoutException or InvalidOperationException) {
			consoleLogger.Error("The CMS database could not be completed. Check connectivity, the database ID and the registry's permissions. What was added stays.");
			return Constants.ERRORCODE_FAIL;
		}
	}

	#region Inner Types

	/// <summary>The options of the cms command.</summary>
	public class CMSCommandArguments : CommandArgumentsBase {

		/// <summary>Creates a blank CMS database in Notion.</summary>
		public bool Add { get; set; }

		/// <summary>The Notion page to create the database beneath.</summary>
		public string Parent { get; set; }

		/// <summary>The title of the new database.</summary>
		public string Title { get; set; }

		/// <summary>The database to publish from the repository.</summary>
		public IEnumerable<string> Register { get; set; }

		/// <summary>Stops publishing the registered database.</summary>
		public bool Unregister { get; set; }

		/// <summary>Deletes what was pulled from the database.</summary>
		public bool Remove { get; set; }

		/// <summary>Completes the schema of the database in Notion.</summary>
		public bool Fix { get; set; }

		/// <summary>The database to remove or fix.</summary>
		public IEnumerable<string> Database { get; set; }

		/// <summary>The folder of the repository.</summary>
		public string Path { get; set; }

		/// <summary>The API key for Notion.</summary>
		public string APIKey { get; set; }

		/// <summary>Displays debug information.</summary>
		public bool Verbose { get; set; }
	}

	#endregion
}
