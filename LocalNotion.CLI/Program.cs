// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Sphere10.Framework.Application;
using Notion.Client;
using System.Runtime.Serialization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using LocalNotion.Core;
using Newtonsoft.Json.Linq;

namespace LocalNotion.CLI;

public static partial class Program {

	private const string LinuxNGinxReloadCommand = "systemctl reload nginx";
	private const string WinNGinxReloadCommand = "nginx -s reload";

	private static CancellationTokenSource CancelProgram { get; } = new CancellationTokenSource();

	/// <summary>Displays how many resources, objects and graphs a repository holds, and the folders it keeps them in.</summary>
	public static async Task<int> ExecuteStatusCommandAsync(StatusRepositoryCommandArguments arguments, CancellationToken cancellationToken) {
		// A folder that does not exist holds no repository.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		if (!Directory.Exists(arguments.Path)) {
			consoleLogger.Error($"Repository not found: {arguments.Path}");
			return Constants.ERRORCODE_REPO_NOT_FOUND;
		}

		// The totals of what the repository holds.
		await using var repo = await OpenRepository(arguments.Path, consoleLogger);
		System.Console.WriteLine(
$@"Local Notion Status:
	Total Resources: {repo.Resources.Count()}
	Total Objects: {repo.Objects.IDs.Count()}
	Total Graphs: {repo.Graphs.IDs.Count()}");

		// The folder of each type of resource, then the folders of the repository's own files.
		Console.WriteLine();
		Console.WriteLine($"\tLocal Notion Resource Paths (relative):");
		foreach (var resourceType in Enum.GetValues<LocalNotionResourceType>())
			Console.WriteLine($"\t\t{resourceType}: {repo.Paths.GetResourceTypeFolderPath(resourceType, FileSystemPathType.Relative)}");
		Console.WriteLine();
		Console.WriteLine($"\tInternal Resource Paths (relative):");
		Console.WriteLine($"\t\tRegistry: {repo.Paths.GetRegistryFilePath(FileSystemPathType.Relative)}");
		foreach (var internalResourceType in Enum.GetValues<InternalResourceType>())
			Console.WriteLine($"\t\t{internalResourceType}: {repo.Paths.GetInternalResourceFolderPath(internalResourceType, FileSystemPathType.Relative)}");
		return Constants.ERRORCODE_OK;
	}

	public static async Task<int> ExecuteGitCommandAsync(GitRepositoryCommandArguments arguments, CancellationToken cancellationToken) {
		Guard.ArgumentNotNull(arguments, nameof(arguments));
		// One-value sequence options require explicit values; the parser treats bool options as valueless switches.
		bool? enabled = null;
		bool? push = null;
		var enabledValues = arguments.Enabled?.ToArray() ?? Array.Empty<string>();
		var pushValues = arguments.Push?.ToArray() ?? Array.Empty<string>();
		if (enabledValues.Length > 0) {
			if (enabledValues.Length != 1 || !bool.TryParse(enabledValues[0], out var value)) {
				Console.Error.WriteLine("Provide --enabled with true or false.");
				return Constants.ERRORCODE_COMMANDLINE_ERROR;
			}
			enabled = value;
		}
		if (pushValues.Length > 0) {
			if (pushValues.Length != 1 || !bool.TryParse(pushValues[0], out var value)) {
				Console.Error.WriteLine("Provide --push with true or false.");
				return Constants.ERRORCODE_COMMANDLINE_ERROR;
			}
			push = value;
		}
		try {
			cancellationToken.ThrowIfCancellationRequested();
			await using var repo = await OpenRepository(arguments.Path);
			cancellationToken.ThrowIfCancellationRequested();
			repo.UpdateGitSettings(enabled, push);
			await repo.SaveAsync();
			var settings = repo.GitSettings;
			Console.WriteLine($"{{\"git\":{{\"enabled\":{settings.Enabled.ToString().ToLowerInvariant()},\"push\":{settings.Push.ToString().ToLowerInvariant()}}}}}");
			return Constants.ERRORCODE_OK;
		} catch (OperationCanceledException) {
			Console.Error.WriteLine("Git configuration cancelled. No Git operation was run.");
			return Constants.ERRORCODE_CANCELLED;
		} catch (FileNotFoundException) {
			Console.Error.WriteLine("Repository not found: select a folder containing .localnotion/registry.json with --path.");
			return Constants.ERRORCODE_REPO_NOT_FOUND;
		} catch (DirectoryNotFoundException) {
			Console.Error.WriteLine("Repository not found: select a folder containing .localnotion/registry.json with --path.");
			return Constants.ERRORCODE_REPO_NOT_FOUND;
		} catch (Exception error) when (error is Newtonsoft.Json.JsonException or InvalidDataException or DecoderFallbackException) {
			Console.Error.WriteLine("Unable to read Git settings: the registry must contain a valid Local Notion repository configuration.");
			return Constants.ERRORCODE_REPO_ERROR;
		} catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
			Console.Error.WriteLine("Unable to update or read Git settings. Check registry permissions and stop other repository writers before retrying.");
			return Constants.ERRORCODE_REPO_ERROR;
		} catch (ArgumentException) {
			Console.Error.WriteLine("Provide --path with a valid Local Notion repository folder.");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		} catch (InvalidOperationException) {
			Console.Error.WriteLine("Unable to open or save the Local Notion repository. Check its configuration and stop other repository writers before retrying.");
			return Constants.ERRORCODE_REPO_ERROR;
		}
	}

	/// <summary>Displays where a repository's online pages load their theme files from, after changing it if the command asks for that.</summary>
	public static async Task<int> ExecuteThemesCommandAsync(ThemesCommandArguments arguments, CancellationToken cancellationToken) {
		Guard.ArgumentNotNull(arguments, nameof(arguments));
		try {
			// Save a changed setting. Without one the command only reads.
			cancellationToken.ThrowIfCancellationRequested();
			await using var repo = await OpenRepository(arguments.Path);
			cancellationToken.ThrowIfCancellationRequested();
			var hosting = repo.ThemeHosting;
			foreach (var value in arguments.Hosting ?? [])
				repo.UpdateThemeHosting(value);
			await repo.SaveAsync();

			// Report the setting, and what applies a changed one to the pages that exist.
			Console.WriteLine($"{{\"themes\":{{\"hosting\":\"{repo.ThemeHosting.ToString().ToLowerInvariant()}\"}}}}");
			if (repo.ThemeHosting != hosting)
				Console.Error.WriteLine("Pages keep their current theme addresses until they are rendered again: localnotion render --all");

			// A site serves its own copies of the themes, which may be older than what the CDN serves.
			var changed = repo.ThemeHosting == hosting ? [] : RepositoryThemeDeployment.FindChangedResources(repo);
			if (repo.ThemeHosting == Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Local && changed.Length > 0) {
				Console.Error.WriteLine(
					"These files of the repository differ from the built-in themes and are hosted as they are. Delete a file to host the built-in one:"
				);
				foreach (var name in changed)
					Console.Error.WriteLine("  " + name);
			}
			return Constants.ERRORCODE_OK;
		} catch (Exception error) when (TryDescribeSettingsError(error, "theme", out var description, out var exitCode)) {
			Console.Error.WriteLine(description);
			return exitCode;
		}
	}

	public static async Task<int> ExecuteRedirectsCommandAsync(RedirectsCommandArguments arguments, CancellationToken cancellationToken) {
		Guard.ArgumentNotNull(arguments, nameof(arguments));
		var add = arguments.Add?.ToArray() ?? Array.Empty<string>();
		if (add.Length is not (0 or 2) || arguments.Soft && add.Length == 0) {
			Console.Error.WriteLine("Provide --add with the old and the new address; --soft applies only to --add.");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}
		try {
			cancellationToken.ThrowIfCancellationRequested();
			await using var repo = await OpenRepository(arguments.Path);
			cancellationToken.ThrowIfCancellationRequested();
			if (!string.IsNullOrWhiteSpace(arguments.Remove) && !repo.RemoveRedirect(arguments.Remove)) {
				Console.Error.WriteLine($"No redirect from '{arguments.Remove}'.");
				return Constants.ERRORCODE_COMMANDLINE_ERROR;
			}
			if (add.Length == 2 && !repo.AddRedirect(add[0], add[1], arguments.Soft ? RedirectType.Soft : RedirectType.Hard)) {
				Console.Error.WriteLine($"No redirect was added: '{add[0]}' is empty, equal to the new address, or still served by a page or file.");
				return Constants.ERRORCODE_COMMANDLINE_ERROR;
			}
			await repo.SaveAsync();
			foreach (var redirect in repo.Redirects.OrderBy(redirect => redirect.From, StringComparer.Ordinal))
				Console.WriteLine($"{redirect.CreatedOn:yyyy-MM-dd} {(redirect.Type == RedirectType.Soft ? 302 : 301)} /{redirect.From} -> /{redirect.To}");
			return Constants.ERRORCODE_OK;
		} catch (OperationCanceledException) {
			Console.Error.WriteLine("Redirect command cancelled. No change was saved.");
			return Constants.ERRORCODE_CANCELLED;
		} catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) {
			Console.Error.WriteLine("Repository not found: select a folder containing .localnotion/registry.json with --path.");
			return Constants.ERRORCODE_REPO_NOT_FOUND;
		} catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) {
			Console.Error.WriteLine("Unable to open or save the Local Notion repository. Check its permissions and stop other repository writers before retrying.");
			return Constants.ERRORCODE_REPO_ERROR;
		}
	}

	public static Task<int> ExecuteCreateCMSCommandAsync(CreateCMSCommandArguments arguments, CancellationToken cancellationToken)
		=> ExecuteCreateCMSCommandAsync(arguments, cancellationToken, CreateNotionClient);

	/// <summary>Creates a blank CMS database in Notion beneath a parent page and tells how to publish it. No repository is created or changed.</summary>
	/// <param name="arguments">The arguments.</param>
	/// <param name="cancellationToken">Cancels the creation.</param>
	/// <param name="clientFactory">Creates the client for an API key.</param>
	public static async Task<int> ExecuteCreateCMSCommandAsync(
		CreateCMSCommandArguments arguments,
		CancellationToken cancellationToken,
		Func<string, INotionClient> clientFactory
	) {
		// Refuse a parent that is no page identifier and a title of an unusable length before anything is sent.
		Guard.ArgumentNotNull(arguments, nameof(arguments));
		Guard.ArgumentNotNull(clientFactory, nameof(clientFactory));
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		if (!Guid.TryParse(arguments.Parent, out var parentPageID) || parentPageID == Guid.Empty) {
			consoleLogger.Error("Provide --parent with a valid, non-empty Notion page UUID shared with your integration.");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}
		if (string.IsNullOrWhiteSpace(arguments.Title) || arguments.Title.Length > 2000) {
			consoleLogger.Error("Provide --title with between 1 and 2000 characters.");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}

		// Once the request has been sent, a failure may have left a database in Notion, and the messages say so.
		var creationRequested = false;
		try {
			cancellationToken.ThrowIfCancellationRequested();
			// Read credentials only. Opening a repository can deploy themes and is unnecessary for creation.
			var apiKey = ResolveNotionApiKey(arguments.APIKey);
			if (string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(arguments.Path)) {
				var registryFile = System.IO.Path.Combine(ToFullPath(arguments.Path), Constants.DefaultRegistryFolderName, Constants.DefaultRegistryFileName);
				if (!File.Exists(registryFile)) {
					consoleLogger.Error("The --path repository has no .localnotion/registry.json. Supply an existing repository or another API key source.");
					return Constants.ERRORCODE_COMMANDLINE_ERROR;
				}
				var registry = JObject.Parse(await File.ReadAllTextAsync(registryFile, cancellationToken));
				apiKey = ResolveNotionApiKey(null, (string)registry["notion_api_key"]);
			}
			if (string.IsNullOrWhiteSpace(apiKey)) {
				consoleLogger.Error("Provide an API key through --key, NOTION_API_KEY_FILE, or --path to an existing repository.");
				return Constants.ERRORCODE_COMMANDLINE_ERROR;
			}

			// Create the database. An answer without a usable identifier cannot be reported as a database.
			var client = clientFactory(apiKey);
			creationRequested = true;
			var database = await new CMSDatabaseCreator(client).CreateAsync(parentPageID, arguments.Title, cancellationToken);
			if (database == null || !Guid.TryParse(database.Id, out var databaseID) || databaseID == Guid.Empty) {
				consoleLogger.Error("Notion returned no usable database ID. Check the parent page before retrying; a database may have been created.");
				return Constants.ERRORCODE_FAIL;
			}

			// Report what was created and how to publish it.
			const string verified = "all preset Type/Status/Tags/Themes options, and zero active rows";
			consoleLogger.Info($"Blank CMS database verified with {CMSDatabaseTemplate.PropertyCount} properties, {verified}.");
			consoleLogger.Info("One temporary Hidden setup row was created and moved to Notion's trash to add presets beyond the API's 100-option request limit.");
			consoleLogger.Info($"Database ID: {databaseID:D}");
			// Construct the URL from the validated ID rather than echoing arbitrary response content.
			consoleLogger.Info($"Database URL: https://www.notion.so/{databaseID:N}");
			consoleLogger.Info("Next: create an empty local folder, then run:");
			consoleLogger.Info($"localnotion init --cms {databaseID:D} --profile website --path <empty-local-folder>");
			consoleLogger.Info($"Or publish it from an existing repository: localnotion cms --register {databaseID:D} --path <repository>");
			consoleLogger.Info("Then configure credentials and create your homepage in Notion before running pull. No local repository was initialized or published.");
			return Constants.ERRORCODE_OK;
		} catch (CMSDatabaseCreationException error) {
			consoleLogger.Error("A CMS database was created, but setup or verification is incomplete. No create request was retried.");
			consoleLogger.Info($"Database ID: {error.DatabaseID:D}");
			consoleLogger.Info($"Database URL: https://www.notion.so/{error.DatabaseID:N}");
			if (error.SetupPageID != Guid.Empty) {
				consoleLogger.Info($"Temporary setup row: https://www.notion.so/{error.SetupPageID:N}");
				consoleLogger.Warning(error.SetupPageArchived
					? "The temporary setup row was moved to the trash."
					: "The temporary Hidden setup row could not be confirmed in the trash; move it there before publishing.");
			} else {
				consoleLogger.Warning("If setup-row creation was interrupted, inspect the database for a temporary Hidden row and move it to the trash.");
			}
			consoleLogger.Warning(
				"Inspect and recover this database before rerunning create-cms, which would create another database. " +
				"Read-content, insert-content and update-content capabilities are required."
			);
			return error.InnerException is OperationCanceledException ? Constants.ERRORCODE_CANCELLED : Constants.ERRORCODE_FAIL;
		} catch (OperationCanceledException) {
			consoleLogger.Warning("CMS creation cancelled. Check the parent page before retrying if a request was sent; it may have completed in Notion.");
			return Constants.ERRORCODE_CANCELLED;
		} catch (NotionApiException error) {
			// API messages may echo input. Keep authentication data and raw responses out of output/logs.
			var guidance = (int)error.StatusCode switch {
				401 => "Check the selected integration API key; Notion did not accept it.",
				403 => "Check the integration's read-content, insert-content and update-content capabilities and access to the parent page.",
				404 => "Check the parent page ID and share that page with the integration.",
				429 => "Notion's rate limit was reached. Wait before retrying.",
				_ => "Check the parent page, integration capabilities and compatibility with the CMS schema."
			};
			consoleLogger.Error($"Notion rejected CMS creation (HTTP {(int)error.StatusCode}). {guidance}");
			consoleLogger.Warning("No retry was attempted. Check the parent page before retrying after a server error.");
			return Constants.ERRORCODE_FAIL;
		} catch (IOException) {
			consoleLogger.Error(creationRequested
				? "CMS creation encountered an I/O failure. No retry was attempted. Check the parent page before retrying; a database may have been created."
				: "Unable to read the API-key file or repository registry. Check the configured file and its read permissions.");
			return Constants.ERRORCODE_FAIL;
		} catch (UnauthorizedAccessException) {
			consoleLogger.Error("Unable to read the API-key file or repository registry. Check its read permissions.");
			return Constants.ERRORCODE_FAIL;
		} catch (Newtonsoft.Json.JsonException) {
			consoleLogger.Error("Unable to read the CMS template, repository registry, or Notion response. Check the parent page before retrying if a request was sent.");
			return Constants.ERRORCODE_FAIL;
		} catch (Exception) {
			consoleLogger.Error("CMS creation failed. No retry was attempted. Check connectivity and the parent page before retrying; a database may have been created.");
			return Constants.ERRORCODE_FAIL;
		}
	}

	public enum LocalNotionProfileDescriptor {
		[EnumMember(Value = "backup")]
		Backup,

		[EnumMember(Value = "offline")]
		Offline,

		[EnumMember(Value = "publishing")]
		Publishing,

		[EnumMember(Value = "website")]
		WebHosting,

	}

	public abstract class CommandArgumentsBase {

		public string CancelTriggerPath { get; set; } = null;

	}

	public class StatusRepositoryCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		public bool Verbose { get; set; } = false;
	}

	public class InitRepositoryCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		public string APIKey { get; set; } = null;

		public string CMSDatabase { get; set; } = null;

		public LogLevel LogLevel { get; set; }

		public LocalNotionProfileDescriptor Profile { get; set; }

		public IEnumerable<string> Themes { get; set; } = new[] { "default" };

		/// <summary>Where the online pages of the new repository load their theme files from.</summary>
		public Sphere10.Framework.Web.VisualRenderer.ThemeHosting ThemeHosting { get; set; } = Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Cdn;

		public bool Verbose { get; set; } = false;

		public bool EnableGit { get; set; }

		public bool PushRemote { get; set; }

		public bool EnableNginx { get; set; }

		public string NginxReloadCommand { get; set; }

		public bool EnableApache { get; set; }

		public string ObjectsPathOverride { get; set; } = null;

		public string PagesPathOverride { get; set; } = null;

		public string DatabasePathOverride { get; set; } = null;

		public string WorkspacePathOverride { get; set; } = null;

		public string CMSPathOverride { get; set; } = null;

		public string FilesPathOverride { get; set; } = null;

		public string ThemesPathOverride { get; set; } = null;

		public string LogsPathOverride { get; set; } = null;

		public LocalNotionMode? ModeOverride { get; set; } = null;

		public string BaseUrlOverride { get; set; } = null;

	}

	public class GitRepositoryCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		public IEnumerable<string> Enabled { get; set; }

		public IEnumerable<string> Push { get; set; }
	}

	/// <summary>The options of the themes command.</summary>
	public class ThemesCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The setting to change to. Without one the command displays the current setting.</summary>
		public IEnumerable<Sphere10.Framework.Web.VisualRenderer.ThemeHosting> Hosting { get; set; }
	}

	public class RedirectsCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		public IEnumerable<string> Add { get; set; }

		public bool Soft { get; set; }

		public string Remove { get; set; }
	}

	public class CreateCMSCommandArguments : CommandArgumentsBase {

		public string Parent { get; set; }

		public string Title { get; set; } = "My Website";

		public string APIKey { get; set; }

		public string Path { get; set; }

		public bool Verbose { get; set; }
	}

	public class CleanRepositoryCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		public bool Verbose { get; set; } = false;

	}

	public class RemoveRepositoryCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		public bool All { get; set; }

		/// <summary>The Notion objects to remove.</summary>
		public IEnumerable<Guid> Objects { get; set; } = [];

		public bool Verbose { get; set; } = false;

	}

	public class ListContentsCommandArguments : CommandArgumentsBase {

		/// <summary>The Notion objects to list. Without any, the workspace is listed.</summary>
		public IEnumerable<Guid> Objects { get; set; } = [];

		public bool All { get; set; } = false;

		public string Filter { get; set; } = null;

		public string APIKey { get; set; } = null;

		public string Path { get; set; } = GetDefaultRepoFolder();

		public bool Verbose { get; set; } = false;
	}

	public class PullRepositoryCommandArguments : CommandArgumentsBase {

		/// <summary>The Notion objects to pull.</summary>
		public IEnumerable<Guid> Objects { get; set; } = [];

		public bool PullAll { get; set; }

		public string APIKey { get; set; } = null;

		public string Path { get; set; } = GetDefaultRepoFolder();

		public bool? RenderOption { get; set; }

		public bool Render { get => RenderOption ?? true; set => RenderOption = value; }

		public RenderType RenderOutput { get; set; }

		public RenderMode RenderMode { get; set; }

		public bool NginxReloadForce { get; set; }

		public bool NginxReload { get; set; }

		public bool? FaultTolerantOption { get; set; }

		public bool FaultTolerant { get => FaultTolerantOption ?? true; set => FaultTolerantOption = value; }

		public bool Force { get; set; } = false;

		public bool Verbose { get; set; } = false;

		/// <summary>Set by sync between polls, so that pulling all objects reads only those edited since, newest first.</summary>
		public DateTime? EditedSince { get; set; }

		/// <summary>Set by every pull to the objects that failed, in whole or in part. The next poll of a sync pulls them again.</summary>
		public Guid[] FailedObjects { get; set; } = [];

	}

	public class SyncRepositoryCommandArguments : PullRepositoryCommandArguments {

		public int PollFrequency { get; set; }
	}

	public class RenderCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The objects to render.</summary>
		public IEnumerable<Guid> Objects { get; set; } = [];

		public bool RenderAll { get; set; }

		public RenderType RenderOutput { get; set; }

		public RenderMode RenderMode { get; set; }

		public bool? FaultTolerantOption { get; set; }

		public bool FaultTolerant { get => FaultTolerantOption ?? true; set => FaultTolerantOption = value; }

		public bool Verbose { get; set; } = false;

	}

	public class PruneCommandArguments : CommandArgumentsBase {

		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The objects to keep.</summary>
		public IEnumerable<Guid> Objects { get; set; } = [];

		public bool Verbose { get; set; } = false;

	}

	/// <summary>Creates a repository in an existing folder from the profile and the settings of the command, and commits it when Git is enabled.</summary>
	public static async Task<int> ExecuteInitCommandAsync(InitRepositoryCommandArguments arguments, CancellationToken cancellationToken) {
		// The repository is created in a folder that exists.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		arguments.Path = ToFullPath(arguments.Path);
		if (!Directory.Exists(arguments.Path))
			throw new DirectoryNotFoundException(arguments.Path);

		// The profile says how the repository organizes its files and generates its links.
		var pathProfile = arguments.Profile switch {
			LocalNotionProfileDescriptor.Backup => LocalNotionPathProfile.Backup,
			LocalNotionProfileDescriptor.Offline => LocalNotionPathProfile.Offline,
			LocalNotionProfileDescriptor.Publishing => LocalNotionPathProfile.Publishing,
			LocalNotionProfileDescriptor.WebHosting => LocalNotionPathProfile.WebHosting,
			_ => throw new NotSupportedException(arguments.Profile.ToString())
		};

		// The parser takes any number for an optional enumeration.
		if (arguments.ModeOverride is { } requestedMode && !Enum.IsDefined(requestedMode)) {
			consoleLogger.Error("Provide --override-mode with offline or online.");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}

		// Apply the overrides of the profile.
		if (arguments.ModeOverride is { } mode)
			pathProfile.Mode = mode;
		if (!string.IsNullOrWhiteSpace(arguments.BaseUrlOverride))
			pathProfile.BaseUrl = arguments.BaseUrlOverride;
		if (!string.IsNullOrWhiteSpace(arguments.DatabasePathOverride))
			pathProfile.DatabasesPathR = GetInputPathRelativeToRepo(arguments.Path, arguments.DatabasePathOverride);
		if (!string.IsNullOrWhiteSpace(arguments.FilesPathOverride))
			pathProfile.FilesPathR = GetInputPathRelativeToRepo(arguments.Path, arguments.FilesPathOverride);
		if (!string.IsNullOrWhiteSpace(arguments.LogsPathOverride))
			pathProfile.LogsPathR = GetInputPathRelativeToRepo(arguments.Path, arguments.LogsPathOverride);
		if (!string.IsNullOrWhiteSpace(arguments.ObjectsPathOverride))
			pathProfile.ObjectsPathR = GetInputPathRelativeToRepo(arguments.Path, arguments.ObjectsPathOverride);
		if (!string.IsNullOrWhiteSpace(arguments.PagesPathOverride))
			pathProfile.PagesPathR = GetInputPathRelativeToRepo(arguments.Path, arguments.PagesPathOverride);
		if (!string.IsNullOrWhiteSpace(arguments.ThemesPathOverride))
			pathProfile.ThemesPathR = GetInputPathRelativeToRepo(arguments.Path, arguments.ThemesPathOverride);
		if (!string.IsNullOrWhiteSpace(arguments.WorkspacePathOverride))
			pathProfile.WorkspacePathR = GetInputPathRelativeToRepo(arguments.Path, arguments.WorkspacePathOverride);
		if (!string.IsNullOrWhiteSpace(arguments.CMSPathOverride))
			pathProfile.CMSPathR = GetInputPathRelativeToRepo(arguments.Path, arguments.CMSPathOverride);

		// Git, NGINX and Apache keep their default settings unless the command enables them.
		var gitSettings =
			arguments.EnableGit ?
			new GitSettings {
				Enabled = true,
				Push = arguments.PushRemote
			} :
			GitSettings.Default;
		var nginxSettings =
			arguments.EnableNginx ?
			new NGinxSettings {
				Enabled = true,
				ReloadCommand = arguments.NginxReloadCommand.ToNullWhenWhitespace()
					?? (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? WinNGinxReloadCommand : LinuxNGinxReloadCommand)
			} :
			NGinxSettings.Default;
		var apacheSettings =
			arguments.EnableApache ?
			new ApacheSettings {
				Enabled = true
			} :
			ApacheSettings.Default;

		// Create git repo if required
		if (gitSettings.Enabled)
			await GitHelper.InitializeAsync(arguments.Path, pathProfile, consoleLogger, cancellationToken);

		// Create the repository, and commit it when Git tracks it.
		await using var repo = await LocalNotionRepository.CreateNew(
			arguments.Path,
			arguments.APIKey,
			arguments.CMSDatabase,
			arguments.Themes.ToArray(),
			arguments.LogLevel,
			pathProfile,
			gitSettings,
			nginxSettings,
			apacheSettings,
			logger: consoleLogger,
			themeHosting: arguments.ThemeHosting
		);
		if (gitSettings.Enabled && !await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken))
			return Constants.ERRORCODE_FAIL;
		consoleLogger.Info("Location Notion repository has been created");
		return Constants.ERRORCODE_OK;
	}

	/// <summary>Removes the dangling pages, files and databases of a repository, and commits the result when Git is enabled.</summary>
	public static async Task<int> ExecuteCleanCommandAsync(CleanRepositoryCommandArguments arguments, CancellationToken cancellationToken) {
		// A folder that does not exist holds no repository to clean.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		arguments.Path = ToFullPath(arguments.Path);
		if (!Directory.Exists(arguments.Path))
			throw new DirectoryNotFoundException(arguments.Path);

		// Clean the repository and save what changed.
		await using var repo = await OpenRepository(arguments.Path, consoleLogger);
		await repo.CleanAsync();
		if (repo.RequiresSave)
			await repo.SaveAsync();

		// Do git processing if available
		if (repo.GitSettings.Enabled)
			await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken);
		consoleLogger.Info("Location Notion repository has been cleaned");
		return Constants.ERRORCODE_OK;
	}

	/// <summary>Removes the named objects from a repository, or the whole repository.</summary>
	public static async Task<int> ExecuteRemoveCommandAsync(RemoveRepositoryCommandArguments arguments, CancellationToken cancellationToken) {
		// Unless the whole repository goes, remove the resource and the Notion object of each named object.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		if (!arguments.All) {
			await using var repo = await OpenRepository(arguments.Path, consoleLogger);
			foreach (var objectID in arguments.Objects.Select(x => x.ToString())) {
				if (!ILocalNotionRepository.IsValidObjectID(objectID)) {
					consoleLogger.Warning($"ObjectID '{objectID}' was malformed");
					continue;
				}
				if (repo.Resources.Contains(objectID)) {
					repo.Resources.Delete(objectID, true);
					consoleLogger.Info($"Removed resource: {objectID}");
				}
				if (repo.Objects.Contains(objectID)) {
					repo.Objects.Delete(objectID);
					consoleLogger.Info($"Removed object: {objectID}");
				}
			}

			// Generate nginx mapping if applicable
			if (repo.NGinxSettings.Enabled) {
				try {
					var folderPath = await NginxMappingsGenerator.GenerateNGinxFiles(repo);
					consoleLogger.Info($"Updating NGINX hosting files: {folderPath}");
				} catch (Exception error) {
					consoleLogger.Exception(error);
				}
			}

			// Save what changed.
			if (repo.RequiresSave)
				await repo.SaveAsync();

			// Do git processing if available
			if (repo.GitSettings.Enabled)
				await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken);
		} else {
			if (await LocalNotionRepository.Remove(arguments.Path, consoleLogger))
				consoleLogger.Info("Local Notion repository has been removed");
			else
				consoleLogger.Warning("No Local Notion repository was found");
		}
		return Constants.ERRORCODE_OK;
	}

	/// <summary>Lists the objects of the workspace that the integration can see, or the named pages and databases.</summary>
	public static async Task<int> ExecuteListCommand(ListContentsCommandArguments arguments, CancellationToken cancellationToken) {
		// The API key comes from the command, from the key file or from the repository.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		var apiKey = ResolveNotionApiKey(arguments.APIKey);
		if (string.IsNullOrWhiteSpace(apiKey) && LocalNotionRepository.Exists(arguments.Path)) {
			await using var repo = await OpenRepository(arguments.Path, consoleLogger);
			apiKey = repo.DefaultNotionApiKey;
		}
		if (string.IsNullOrWhiteSpace(apiKey)) {
			consoleLogger.Info("No API key was supplied by --key, NOTION_API_KEY_FILE, or the repository");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}

		// List the workspace when no object is named, and each named object otherwise.
		var client = CreateRetryingNotionClient(apiKey, consoleLogger);
		if (!arguments.Objects.Any()) {
			// List workspace level
			Console.WriteLine(
				$"Listing workspace {$"filtering by '{arguments.Filter}'".AsAmendmentIf(!string.IsNullOrWhiteSpace(arguments.Filter))}" +
				$"{"(use --all switch to include child objects)".AsAmendmentIf(!arguments.All)}"
			);
			var searchParameters = new SearchRequest { Query = arguments.Filter };
			var results = client.EnumerateAllWorkspaceObjectsAsync(searchParameters, cancellationToken: cancellationToken);
			if (!arguments.All)
				results = results.Where(IsWorkspaceRoot);
			await foreach (var obj in results.WithCancellation(cancellationToken))
				PrintObject(obj);
		} else {
			// Lists database contents
			foreach (var @obj in arguments.Objects.Select(x => x.ToString())) {
				switch (await client.QualifyObjectAsync(@obj, cancellationToken)) {
					case (LocalNotionResourceType.Database, _, _):
						PrintObject(await client.Databases.RetrieveAsync(@obj, cancellationToken));
						if (arguments.All) {
							var searchParameters = new QueryDataSourceRequest();
							var results = client.DataSources.EnumerateAsync(@obj, searchParameters, cancellationToken);
							await foreach (var dbPage in results)
								PrintObject(dbPage);
						}
						break;
					case (LocalNotionResourceType.Page, _, _):
						PrintObject(await client.Pages.RetrieveAsync(@obj, cancellationToken));
						break;
					default:
						Console.WriteLine($"Unrecognized object: {@obj}");
						break;
				}
				;
			}
		}

		// Whether an object sits directly in the workspace.
		bool IsWorkspaceRoot(IObject obj) {
			var parent = obj.GetParent();
			return parent.Type == ParentObject.ParentType.Workspace;
		}

		// Writes the line of one object, which holds its identifier, its kind, when it was last edited and its title.
		void PrintObject(IObject obj) {
			Console.WriteLine($"{obj.Id}   {ToAcronym(obj.Object).PadRight(2)}   {obj.GetLastEditedDate():yyyy-MM-dd HH:mm}   {obj.GetTitle()}");
		}

		// The letters that stand for a kind of object in the listing.
		string ToAcronym(ObjectType objectType)
			=> objectType.ToString() switch {
				ObjectType.PageValue => "P",
				ObjectType.DatabaseValue => "DB",
				ObjectType.DataSourceValue => "DS",
				ObjectType.BlockValue => "B",
				ObjectType.UserValue => "U",
				ObjectType.CommentValue => "C",
				ObjectType.FileUploadValue => "F",
				_ => throw new ArgumentOutOfRangeException(nameof(objectType), objectType, null)
			};

		// The listing is complete.
		return Constants.ERRORCODE_OK;
	}

	/// <summary>Pulls objects with a client that sends a failed request again, as the retry policy of a pull decides.</summary>
	public static Task<int> ExecutePullCommandAsync(PullRepositoryCommandArguments arguments, CancellationToken cancellationToken)
		=> ExecutePullCommandAsync(arguments, cancellationToken, CreateRetryingNotionClient);

	/// <summary>Pulls objects, and reports at the end what could not be pulled.</summary>
	/// <param name="arguments">The arguments. <see cref="PullRepositoryCommandArguments.FailedObjects" /> holds the objects that failed afterwards.</param>
	/// <param name="cancellationToken">Cancels the pull.</param>
	/// <param name="clientFactory">Creates the client for an API key.</param>
	public static async Task<int> ExecutePullCommandAsync(
		PullRepositoryCommandArguments arguments,
		CancellationToken cancellationToken,
		Func<string, ILogger, INotionClient> clientFactory
	) {
		// Open the repository that the objects are pulled into.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		await using var repo = await OpenRepository(arguments.Path, consoleLogger);

		// The whole pull is one batch of changes, which the repository saves once at its end.
		var failures = Array.Empty<PullFailure>();
		await using (repo.Resources.EnterUpdateScope()) {
			var apiKey = ResolveNotionApiKey(arguments.APIKey, repo.DefaultNotionApiKey);
			if (string.IsNullOrWhiteSpace(apiKey)) {
				consoleLogger.Info("No API key was supplied by --key, NOTION_API_KEY_FILE, or the repository");
				return -1;
			}
			var client = clientFactory(apiKey, consoleLogger);

			// One pull session spans every object of the command, so that they share the bookmark metadata it fetches.
			var syncOrchestrator = new NotionSyncOrchestrator(client, repo);
			using var pullSession = syncOrchestrator.BeginPull();

			// The arguments keep only what was asked for. A sync uses them again for its next poll, which finds its own objects.
			var objects = arguments.Objects.Union(arguments.FailedObjects).ToArray();

			// If pulling all, add all objects into list of objects to pull
			if (arguments.PullAll) {
				if (repo.CMSDatabaseID is null) {
					consoleLogger.Info("Querying Notion for objects to pull");
					// Under API version 2025-09-03 Search returns Page and DataSource objects and never a
					// Database, so a database sitting directly at the workspace root would never be seen.
					// EnumerateAllWorkspaceObjectsAsync resolves each DataSource back to its parent Database
					// and yields both, which restores those roots.
					var visibleObjects = await client
						.EnumerateAllWorkspaceObjectsAsync(new SearchRequest(), arguments.EditedSince, cancellationToken)
						.Where(x => x is Database or Page)
						.ToArrayAsync(cancellationToken);

					// Whether an object sits directly in the workspace.
					bool IsWorkspaceRoot(IObject obj)
						=> obj.TryGetParent(out var parent) && parent.Type == ParentObject.ParentType.Workspace;

					// Workspace roots first, so page trees are pulled parent-before-child.
					var rootItems = visibleObjects.Where(IsWorkspaceRoot).Select(x => Guid.Parse(x.Id));

					// Then everything else Search can see. Recursion through the block tree cannot be
					// relied on to reach every page: Notion reports some pages as having a block parent
					// while that block returns has_children=false and lists no children, so the page is
					// unreachable by any tree walk. Those pages are only discoverable through Search.
					// Objects already pulled by recursion are unchanged by the time their own turn comes,
					// so this sweep is cheap rather than duplicated work.
					var nestedItems = visibleObjects.Where(x => !IsWorkspaceRoot(x)).Select(x => Guid.Parse(x.Id));

					// What the command names stays in front, then come the roots and then the rest.
					objects = objects.Union(rootItems).Union(nestedItems).ToArray();
				} else {
					consoleLogger.Info($"Pulling from CMS database: {repo.CMSDatabaseID} ");
					objects = objects.Union([Guid.Parse(repo.CMSDatabaseID)]).ToArray();
				}
			}

			// Pull explicitly specified objects if applicable
			var itemsDownloaded = 0L;
			var failedObjects = new List<Guid>();
			foreach (var objectID in objects) {
				var @obj = objectID.ToString();
				var failuresBefore = syncOrchestrator.Failures.Length;
				var downloads = Array.Empty<LocalNotionResource>();
				// One unusable root must not cost the whole mirror. The download phase reaches into
				// parsing, CMS, rendering and repository code, each of which throws on data shapes
				// Notion introduces without notice; the handlers inside the orchestrator cover the
				// objects *within* a root, never the root itself. Without this, one bad root aborts
				// every root after it.
				try {
					var objType = await client.QualifyObjectAsync(@obj, cancellationToken);
					switch (objType) {
						case (null, _, _):
							consoleLogger.Info($"Unrecognized object: {@obj}");
							break;
						case (_, _, true):
							if (repo.Resources.Contains(obj))
								repo.Resources.Delete(@obj, true);
							break;
						case (LocalNotionResourceType.Database, var lastEditedTime, _):
							downloads = await syncOrchestrator.DownloadDatabaseAsync(
								@obj,
								lastEditedTime,
								new DownloadOptions {
									Render = arguments.Render,
									RenderType = arguments.RenderOutput,
									RenderMode = arguments.RenderMode,
									ForceRefresh = arguments.Force,
									FaultTolerant = arguments.FaultTolerant
								},
								cancellationToken
							);
							break;
						case (LocalNotionResourceType.Page, var lastEditTimeNotion, _):
							downloads = await syncOrchestrator.DownloadPageAsync(
								@obj,
								lastEditTimeNotion,
								new DownloadOptions() {
									Render = arguments.Render,
									RenderType = arguments.RenderOutput,
									RenderMode = arguments.RenderMode,
									ForceRefresh = arguments.Force,
									FaultTolerant = arguments.FaultTolerant
								},
								cancellationToken
							);
							break;
						default:
							consoleLogger.Info($"Synchronizing objects of type {objType} is not supported yet");
							break; ;
					}
				} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
					throw;
				} catch (Exception error) {
					syncOrchestrator.ReportFailure($"Failed to pull object '{@obj}'.", error);
					if (!arguments.FaultTolerant)
						throw;
				}
				itemsDownloaded += downloads.Length;

				// Something within the object may have failed and left the rest of it pulled.
				if (syncOrchestrator.Failures.Length > failuresBefore)
					failedObjects.Add(objectID);
			}
			arguments.FailedObjects = failedObjects.ToArray();
			failures = syncOrchestrator.Failures;
			consoleLogger.Info($"Updated {itemsDownloaded} items");

			// Generate nginx mapping if applicable
			if (repo.NGinxSettings.Enabled) {
				try {
					var nginxMappingFilePath = NginxMappingsGenerator.CalculateMappingFile(repo);
					var specifiesNginxReload = arguments.NginxReload || arguments.NginxReloadForce;
					var shouldReloadNGinx = arguments.NginxReloadForce || (arguments.NginxReload && !File.Exists(nginxMappingFilePath) || itemsDownloaded > 0);
					if (shouldReloadNGinx) {
						var folderPath = await NginxMappingsGenerator.GenerateNGinxFiles(repo);
						consoleLogger.Info($"Generated NGINX hosting files: {folderPath}");

						// Run the repository's reload command in the folder of the hosting files.
						if (arguments.NginxReload) {
							var reloadCmd = repo.NGinxSettings.ReloadCommand;
							consoleLogger.Info($"Reloading NGINX configuration: {reloadCmd}");
							var (executable, args) = Tools.Runtime.ParseCommandLine(reloadCmd);
							var process = Process.Start(new ProcessStartInfo(executable, args) { UseShellExecute = true, WorkingDirectory = folderPath });
							await process.WaitForExitAsync(cancellationToken);
							consoleLogger.Info($"NGINX reload exited with code {process.ExitCode}");
						}
					} else {
						consoleLogger.Info("NGINX configurations not changed as no changes detected");
					}
				} catch (Exception error) {
					consoleLogger.Exception(error);
				}
			}

			// Save what changed.
			if (repo.RequiresSave)
				await repo.SaveAsync();

			// Do git processing if available
			if (repo.GitSettings.Enabled)
				await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken);
		}

		// The failures come last, where they are not lost among the objects that were pulled.
		if (failures.Length == 0)
			return Constants.ERRORCODE_OK;
		consoleLogger.Error($"Not everything could be pulled. {failures.Length} failed in {arguments.FailedObjects.Length} of the requested objects:");
		foreach (var failure in failures)
			consoleLogger.Error($"  {failure.Description} {failure.Error.Message}");
		return Constants.ERRORCODE_INCOMPLETE;
	}

	/// <summary>Synchronizes with a client that sends a failed request again, as the retry policy of a pull decides.</summary>
	public static Task<int> ExecuteSyncCommandAsync(SyncRepositoryCommandArguments arguments, CancellationToken cancellationToken)
		=> ExecuteSyncCommandAsync(arguments, cancellationToken, CreateRetryingNotionClient);

	/// <summary>Pulls again and again until it is cancelled.</summary>
	/// <param name="arguments">The arguments.</param>
	/// <param name="cancellationToken">Cancels the sync.</param>
	/// <param name="clientFactory">Creates the client for an API key.</param>
	public static async Task<int> ExecuteSyncCommandAsync(
		SyncRepositoryCommandArguments arguments,
		CancellationToken cancellationToken,
		Func<string, ILogger, INotionClient> clientFactory
	) {
		// Poll until the sync is cancelled or, when it is not fault tolerant, until a pull fails.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		Console.WriteLine($"Synchronizing every {arguments.PollFrequency} seconds (send Break or CTRL-C to stop)");
		DateTime? previousPollStart = null;
		while (true) {
			Console.WriteLine($"Synchronizing Updates: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
			// The first poll reads the whole workspace, and later polls read only what was edited since the previous successful poll began.
			// Notion reports edit times to the minute, so the window reaches two minutes further back.
			var pollStart = DateTime.UtcNow;
			arguments.EditedSince = previousPollStart?.AddMinutes(-2);
			var result = await ExecutePullCommandAsync(arguments, cancellationToken, clientFactory);
			if (result != Constants.ERRORCODE_OK && !arguments.FaultTolerant)
				return result;

			// The next poll pulls the failed objects by name, so it need not read further back for them.
			if (result is Constants.ERRORCODE_OK or Constants.ERRORCODE_INCOMPLETE)
				previousPollStart = pollStart;
			await Task.Delay(TimeSpan.FromSeconds(arguments.PollFrequency), cancellationToken);
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}
		return Constants.ERRORCODE_OK;
	}

	/// <summary>Renders the named resources and the pages of the website that refer to them, or everything, from what the repository already holds.</summary>
	public static async Task<int> ExecuteRenderCommandAsync(RenderCommandArguments arguments, CancellationToken cancellationToken) {
		// Work out which resources and which pages of the website to render.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		await using var repo = await OpenRepository(arguments.Path, consoleLogger);
		var hadRenderFailures = false;
		await using (repo.Resources.EnterUpdateScope()) {
			var renderer = new RenderingManager(repo, repo.Logger);
			using var renderBatch = renderer.BeginBatch();
			var toRender = (arguments.RenderAll
				? LocalNotionHelper.FilterRenderableResources(repo.Resources).Select(x => x.ID)
				: arguments.Objects.Select(x => x.ToString())
			).ToHashSet();
			var cmsItemsToRender = (arguments.RenderAll ? repo.CMSItems : repo.CMSItems.Where(x => x.ReferencesAnyResources(toRender))).ToArray();
			// CMS sites host cms/ output. --all should re-render those pages, not every source resource.
			if (arguments.RenderAll && cmsItemsToRender.Length > 0)
				toRender.Clear();
			if (toRender.Count == 0 && cmsItemsToRender.Length == 0) {
				consoleLogger.Warning("Nothing to render");
				return Constants.ERRORCODE_OK;
			}

			// Prepare the paths of everything that will be rendered, then render the resources.
			renderer.PrepareRenderPaths(toRender, arguments.RenderOutput, cmsItemsToRender, arguments.FaultTolerant, cancellationToken);
			foreach (var resource in toRender) {
				try {
					cancellationToken.ThrowIfCancellationRequested();
					renderer.RenderLocalResource(resource, arguments.RenderOutput, arguments.RenderMode);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					hadRenderFailures = true;
					consoleLogger.Exception(error);
					if (!arguments.FaultTolerant)
						throw;
				}
			}

			// Then the pages of the website.
			foreach (var cmsItem in cmsItemsToRender) {
				try {
					cancellationToken.ThrowIfCancellationRequested();
					renderer.RenderCMSItem(cmsItem);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					hadRenderFailures = true;
					consoleLogger.Exception(error);
					if (!arguments.FaultTolerant)
						throw;
				}
			}
		}

		// Save what changed.
		if (repo.RequiresSave)
			await repo.SaveAsync();

		// Publish hosting only after a full batch has finalized every CMS destination.
		if (repo.NGinxSettings.Enabled && arguments.RenderAll) {
			if (hadRenderFailures) {
				consoleLogger.Warning("Skipped NGINX hosting generation and CMS cleanup because one or more renders failed.");
			} else {
				var folderPath = await NginxMappingsGenerator.GenerateNGinxFiles(repo);
				consoleLogger.Info($"Generated NGINX hosting files: {folderPath}");
			}
		}

		// Do git processing if available
		if (repo.GitSettings.Enabled)
			await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken);
		return Constants.ERRORCODE_OK;
	}

	public static async Task<int> ExecutePruneCommandAsync(PruneCommandArguments arguments, CancellationToken cancellationToken) {
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		consoleLogger.Warning("Local Notion pruning is not currently implemented");
		return Constants.ERRORCODE_NOT_IMPLEMENTED;
	}

	/// <summary>Runs a command under the program's cancellation, which a deleted cancel-trigger file also raises, and turns a failure into an exit code.</summary>
	public static async Task<int> ExecuteCommandAsync<T>(T args, Func<T, CancellationToken, Task<int>> command) where T : CommandArgumentsBase {
		try {
			// Deleting the cancel-trigger file cancels the command.
			Guard.ArgumentNotNull(args, nameof(args));
			using var disposables = new Disposables();
			if (args.CancelTriggerPath != null && File.Exists(args.CancelTriggerPath)) {
				var monitor = Tools.FileSystem.MonitorFile(args.CancelTriggerPath, (changeType, path) => {
					if (changeType == WatcherChangeTypes.Deleted)
						CancelProgram.Cancel();
				});
				disposables.Add(monitor);
			}

			// Run the command while the file is watched.
			return await command(args, CancelProgram.Token);
		} catch (OperationCanceledException) when (CancelProgram.IsCancellationRequested) {
			Console.WriteLine("Cancelled successfully");
			return Constants.ERRORCODE_CANCELLED;
		} catch (Exception error) {
			SystemLog.Exception(error);
			Console.WriteLine(error.ToDisplayString());
			return Constants.ERRORCODE_FAIL;
		}
	}

	/// <summary>
	/// The main entry point for the application.
	/// </summary>
	[STAThread]
	public static async Task<int> Main(string[] args) {
		// Keep what Newtonsoft.Json reaches by reflection in a native build. An ordinary build is not affected.
		AOTFixes.Retain();

		// Start the Framework, process the command line and end the Framework whatever the command did.
		try {
			var frameworkOptions = Sphere10FrameworkOptions.Default;
			Sphere10Framework.Instance.Build()
				.WithOptions(frameworkOptions)
				.AddModule<ModuleConfiguration>()
				.Start();

			// Break and CTRL-C cancel the command instead of ending the process at once.
			Console.CancelKeyPress += (sender, args) => {
				Console.WriteLine("Cancelling");
				args.Cancel = true;
				CancelProgram.Cancel();
			};
			return await ProcessCommandLineAsync(args);
		} finally {
			if (Sphere10Framework.Instance.IsStarted)
				Sphere10Framework.Instance.EndFramework();
		}
	}

	private static string GetDefaultRepoFolder()
		=> System.IO.Path.Combine(Environment.CurrentDirectory);

	private static string ResolveNotionApiKey(string explicitKey, string repositoryKey = null) {
		// A key that the command line gives wins.
		if (!string.IsNullOrWhiteSpace(explicitKey))
			return explicitKey;

		// Then comes the key in the file that NOTION_API_KEY_FILE names.
		var secretPath = Environment.GetEnvironmentVariable("NOTION_API_KEY_FILE");
		if (!string.IsNullOrWhiteSpace(secretPath) && File.Exists(secretPath)) {
			var secret = File.ReadAllText(secretPath).Trim();
			if (!string.IsNullOrWhiteSpace(secret))
				return secret;
		}

		// Otherwise the repository's key, which may be absent.
		return repositoryKey;
	}

	private static string ToFullPath(string userEnteredPath) {
		if (Path.IsPathFullyQualified(userEnteredPath))
			return userEnteredPath;
		return Path.GetFullPath(userEnteredPath, Environment.CurrentDirectory);
	}

	private static string GetInputPathRelativeToRepo(string repoPath, string userEnteredPath) {
		if (Path.IsPathFullyQualified(userEnteredPath))
			return Path.GetRelativePath(repoPath, userEnteredPath); ;
		return Path.GetRelativePath(repoPath, Path.GetFullPath(userEnteredPath, Environment.CurrentDirectory));
	}

	// Sends each request once, so that create-cms never creates twice.
	private static INotionClient CreateNotionClient(string apiKey)
		=> NotionClientFactory.Create(new ClientOptions { AuthToken = apiKey });

	// Sends requests under the retry policy of a pull, each with a timeout of thirty seconds.
	private static INotionClient CreateRetryingNotionClient(string apiKey, ILogger logger)
		=> NotionClientFactory.Create(new ClientOptions {
			AuthToken = apiKey,
			RetryPolicy = new NotionRetryPolicy(logger),
			RequestTimeout = TimeSpan.FromSeconds(30)
		});

	private static async Task<ILocalNotionRepository> OpenRepository(string path, ILogger logger = null)
		=> await LocalNotionRepository.Open(path, logger);

}
