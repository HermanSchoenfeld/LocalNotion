// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.Serialization;
using LocalNotion.Core;
using Sphere10.Framework;
using Sphere10.Framework.Application;

namespace LocalNotion.CLI;

// The command line: the classes a line is read into. Main reads it and runs the command it names.
public static partial class Program {

	/// <summary>
	/// The command line of Local Notion. Each command is a property whose arguments class declares its options, and a line names exactly one of
	/// them. The header, the help and the version come from this assembly's product attributes.
	/// </summary>
	[CommandLineArguments(Product = "{ProductName}", Version = "{ProductLongVersion}", Copyright = "{CopyrightNotice}", Description = "{ProductDescription}")]
	[CommandLineArgGroup("command", CommandLineArgGroupPolicy.ExactlyOne)]
	public sealed class LocalNotionCommandLine : CommandLineArguments<LocalNotionCommandLine> {

		/// <summary>The file whose appearance cancels the running command. Every command takes it, and no help shows it.</summary>
		[CommandLineArg("--cancel-trigger", Hidden = true, Global = true)]
		public string CancelTrigger { get; set; }

		/// <summary>The status command.</summary>
		[CommandLineArg("status", HelpText = "Provides status of the Local Notion repository", Group = "command")]
		public StatusRepositoryCommandArguments Status { get; set; }

		/// <summary>The init command.</summary>
		[CommandLineArg("init", HelpText = "Creates a Local Notion repository", Group = "command")]
		public InitRepositoryCommandArguments Init { get; set; }

		/// <summary>The git command.</summary>
		[CommandLineArg("git", HelpText = "Displays or changes repository Git settings without committing or pushing", Group = "command")]
		public GitRepositoryCommandArguments Git { get; set; }

		/// <summary>The themes command.</summary>
		[CommandLineArg("themes", HelpText = "Displays or changes where a repository's online pages load their theme files from, without rendering them", Group = "command")]
		public ThemesCommandArguments Themes { get; set; }

		/// <summary>The redirects command.</summary>
		[CommandLineArg("redirects", HelpText = "Lists, adds or removes the redirects a repository keeps for changed page and file addresses", Group = "command")]
		public RedirectsCommandArguments Redirects { get; set; }

		/// <summary>The cms command.</summary>
		[CommandLineArg("cms", HelpText = "Displays, adds, registers, unregisters, removes or fixes the Notion CMS database of a website", Group = "command")]
		public CMSCommandArguments CMS { get; set; }

		/// <summary>The clean command.</summary>
		[CommandLineArg("clean", HelpText = "Cleans your local Notion repository by removing dangling pages, files and databases", Group = "command")]
		public CleanRepositoryCommandArguments Clean { get; set; }

		/// <summary>The remove command.</summary>
		[CommandLineArg("remove", HelpText = "Remove resources from a Local Notion repository", Group = "command")]
		public RemoveRepositoryCommandArguments Remove { get; set; }

		/// <summary>The list command.</summary>
		[CommandLineArg("list", HelpText = "Lists objects from Notion which can be pulled into Local Notion", Group = "command")]
		public ListContentsCommandArguments List { get; set; }

		/// <summary>The pull command.</summary>
		[CommandLineArg("pull", HelpText = "Pulls Notion objects into a Local Notion repository", Group = "command")]
		public PullRepositoryCommandArguments Pull { get; set; }

		/// <summary>The sync command.</summary>
		[CommandLineArg("sync", HelpText = "Synchronizes a Local Notion repository with Notion (until process manually terminated)", Group = "command")]
		public SyncRepositoryCommandArguments Sync { get; set; }

		/// <summary>The render command.</summary>
		[CommandLineArg("render", HelpText = "Renders a Local Notion object (using local state only)", Group = "command")]
		public RenderCommandArguments Render { get; set; }

		/// <summary>The prune command.</summary>
		[CommandLineArg("prune", HelpText = "Removes objects from a Local Notion that no longer exist in Notion", Group = "command")]
		public PruneCommandArguments Prune { get; set; }

		/// <summary>The secrets command.</summary>
		[CommandLineArg("secrets", HelpText = "Sets, removes or lists the Notion API key and token_v2 kept in your user secrets, for every repository you use",
			Group = "command")]
		public SecretsCommandArguments Secrets { get; set; }

		/// <summary>The help names of every release, including the Windows forms.</summary>
		protected override string[] HelpOptionNames => ["--help", "-h", "/h", "-?", "/?"];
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

	/// <summary>
	/// The options of a command, which <see cref="LocalNotionCommandLine"/> reads from the line. Every command also receives the file whose
	/// appearance cancels it.
	/// </summary>
	public abstract class CommandArgumentsBase : CommandLine {

		/// <summary>The file whose appearance cancels the command, as the line names it, or null.</summary>
		public string CancelTriggerPath => (Arguments as LocalNotionCommandLine)?.CancelTrigger;

	}

	/// <summary>The options of the status command.</summary>
	public class StatusRepositoryCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to Local Notion repository")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;
	}

	/// <summary>The options of the init command: the settings of the repository, then the overrides of its folders, link mode and base address.</summary>
	public class InitRepositoryCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the new repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to Local Notion repository")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The API key for Notion, which the user's secrets keep for every repository of the user.</summary>
		[CommandLineArg("--key", "-k", HelpText =
			"Notion API key, kept in your user secrets for every repository you use (prefer 'localnotion secrets set notion_api_key', which " +
			"keeps it out of shell history)")]
		public string APIKey { get; set; } = null;

		/// <summary>The token_v2 cookie of a Notion user, which the user's secrets keep so that pulls read Notion's private API as well.</summary>
		[CommandLineArg("--token-v2", HelpText =
			"Notion token_v2 cookie of a signed-in user (browser F12 > Application > Cookies > https://www.notion.so), kept in your user secrets so pulls " +
			"also read Notion's private API; without one, page width, fonts, dragged sizes and view arrangement cannot be read (it grants that " +
			"user's whole account)")]
		public string TokenV2 { get; set; } = null;

		/// <summary>The CMS database the repository mirrors.</summary>
		[CommandLineArg("--cms", "-c", HelpText = "Specifies that this repo will mirror Notion CMS database")]
		public string CMSDatabase { get; set; } = null;

		/// <summary>The level of the log files.</summary>
		[CommandLineArg("--log-level", "-l", HelpText = "Logging level in log files (Options: debug, info, warning, error)", Default = LogLevel.Info)]
		public LogLevel LogLevel { get; set; }

		/// <summary>How the repository organizes its files and generates its links.</summary>
		[CommandLineArg("--profile", "-x", HelpText = "Determines how to organizes files and generate links in your repository (options: backup, offline, publishing, website)",
			Default = LocalNotionProfileDescriptor.Backup)]
		public LocalNotionProfileDescriptor Profile { get; set; }

		/// <summary>The themes that pages are rendered with.</summary>
		[CommandLineArg("--themes", "-t", HelpText = "Built-in or custom theme(s) used for rendering")]
		public IEnumerable<string> Themes { get; set; } = new[] { "default" };

		/// <summary>Where the online pages of the new repository load their theme files from.</summary>
		[CommandLineArg("--theme-hosting", HelpText = "Where online pages load their theme files from: their CDN or the website itself (options: cdn, local)")]
		public Sphere10.Framework.Web.VisualRenderer.ThemeHosting ThemeHosting { get; set; } = Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Cdn;

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;

		/// <summary>Commits changes with Git.</summary>
		[CommandLineArg("--git", HelpText = "Enable change tracking via git")]
		public bool EnableGit { get; set; }

		/// <summary>Pushes the commits to the default remote.</summary>
		[CommandLineArg("--git-push", HelpText = "Push changes to default git remote/branch when committed")]
		public bool PushRemote { get; set; }

		/// <summary>Hosts the website with NGINX.</summary>
		[CommandLineArg("--nginx", HelpText = "Enable NGINX hosting")]
		public bool EnableNginx { get; set; }

		/// <summary>The command that reloads NGINX.</summary>
		[CommandLineArg("--nginx-reload-cmd", HelpText = "Command line used to reload NGINX web server (executed from the \".localnotion/nginx\" dir)")]
		public string NginxReloadCommand { get; set; }

		/// <summary>Writes an .htaccess file for Apache.</summary>
		[CommandLineArg("--apache", HelpText = "Generate .htaccess file for Apache hosting")]
		public bool EnableApache { get; set; }

		/// <summary>The folder of the Notion objects, or null for the profile's.</summary>
		[CommandLineArg("--override-objects-path", HelpText = "Override path where notion objects are stored")]
		public string ObjectsPathOverride { get; set; } = null;

		/// <summary>The folder of the rendered pages, or null for the profile's.</summary>
		[CommandLineArg("--override-pages-path", HelpText = "Override path where rendered pages are stored")]
		public string PagesPathOverride { get; set; } = null;

		/// <summary>The folder of the rendered databases, or null for the profile's.</summary>
		[CommandLineArg("--override-db-path", HelpText = "Override path where rendered databases are stored")]
		public string DatabasePathOverride { get; set; } = null;

		/// <summary>The folder of the rendered workspace pages, or null for the profile's.</summary>
		[CommandLineArg("--override-workspace-path", HelpText = "Override path where rendered workspace pages are stored")]
		public string WorkspacePathOverride { get; set; } = null;

		/// <summary>The folder of the rendered CMS pages, or null for the profile's.</summary>
		[CommandLineArg("--override-cms-path", HelpText = "Override path where rendered cms pages are stored")]
		public string CMSPathOverride { get; set; } = null;

		/// <summary>The folder of the files, or null for the profile's.</summary>
		[CommandLineArg("--override-files-path", HelpText = "Override path where files are stored")]
		public string FilesPathOverride { get; set; } = null;

		/// <summary>The folder of theme overrides, or null for none.</summary>
		[CommandLineArg("--override-themes-path", HelpText = "Optional theme override folder (missing files use embedded defaults)")]
		public string ThemesPathOverride { get; set; } = null;

		/// <summary>The folder of the log files, or null for the profile's.</summary>
		[CommandLineArg("--override-logs-path", HelpText = "Override path that stores the log files")]
		public string LogsPathOverride { get; set; } = null;

		/// <summary>The link mode, or null for the profile's.</summary>
		[CommandLineArg("--override-mode",
			HelpText = "Override the link generation mode (\"offline\" generates links to local files whereas \"online\" links to remote web server")]
		public LocalNotionMode? ModeOverride { get; set; } = null;

		/// <summary>The base address of the links, or null for the profile's.</summary>
		[CommandLineArg("--override-base-url", HelpText = "Override base URL for generated content links")]
		public string BaseUrlOverride { get; set; } = null;

	}

	/// <summary>The options of the git command. A setting changes only when the line names its option.</summary>
	public class GitRepositoryCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to an existing Local Notion repository (default is current directory)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>Whether later commands commit, as a list of one when the line names it.</summary>
		[CommandLineArg("--enabled", HelpText = "Set automatic Git staging/commits for later commands: true or false", Max = 1)]
		public IEnumerable<string> Enabled { get; set; }

		/// <summary>Whether later commits are pushed, as a list of one when the line names it.</summary>
		[CommandLineArg("--push", HelpText = "Set automatic push after later commits: true or false (requires enabled=true to take effect)", Max = 1)]
		public IEnumerable<string> Push { get; set; }
	}

	/// <summary>The options of the themes command.</summary>
	public class ThemesCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to an existing Local Notion repository (default is current directory)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The setting to change to, as a list of one. Without one the command displays the current setting.</summary>
		[CommandLineArg("--hosting", HelpText = "Load theme files from their CDN or the website itself, for pages rendered from now on (options: cdn, local)", Max = 1)]
		public IEnumerable<Sphere10.Framework.Web.VisualRenderer.ThemeHosting> Hosting { get; set; }
	}

	/// <summary>The options of the redirects command.</summary>
	public class RedirectsCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to an existing Local Notion repository (default is current directory)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The old and the new address of a redirect to add, or none.</summary>
		[CommandLineArg("--add", HelpText = "Add a redirect: the old address, then the new address, both site-relative", Min = 2, Max = 2)]
		public IEnumerable<string> Add { get; set; }

		/// <summary>Adds the redirect as temporary.</summary>
		[CommandLineArg("--soft", HelpText = "With --add, answer with 302 (temporary) instead of 301 (permanent)")]
		public bool Soft { get; set; }

		/// <summary>The old address of the redirect to remove.</summary>
		[CommandLineArg("--remove", HelpText = "Remove the redirect from this old address")]
		public string Remove { get; set; }
	}

	/// <summary>What cms --add creates a blank CMS database from. No command line reads it directly.</summary>
	public class CreateCMSCommandArguments : CommandArgumentsBase {

		public string ParentPage { get; set; }

		public string Title { get; set; } = "My Website";

		public string APIKey { get; set; }

		public string Path { get; set; }

		public bool Verbose { get; set; }
	}

	/// <summary>The options of the cms command, each action an option of its own and the others what the action works on.</summary>
	public class CMSCommandArguments : CommandArgumentsBase {

		/// <summary>Creates a blank CMS database in Notion.</summary>
		[CommandLineArg("--add", HelpText = "Create a blank CMS database in Notion beneath --parent")]
		public bool Add { get; set; }

		/// <summary>The Notion page to create the database beneath.</summary>
		[CommandLineArg("--parent", HelpText = "With --add, ID of the Notion parent page shared with your integration")]
		public string ParentPage { get; set; }

		/// <summary>The title of the new database.</summary>
		[CommandLineArg("--title", HelpText = "With --add, title of the new CMS database (default: My Website)")]
		public string Title { get; set; }

		/// <summary>The database to publish from the repository, as a list of one when the line names it.</summary>
		[CommandLineArg("--register", HelpText = "Publish this CMS database as the repository's website", Max = 1)]
		public IEnumerable<string> Register { get; set; }

		/// <summary>Stops publishing the registered database.</summary>
		[CommandLineArg("--unregister", HelpText = "Stop publishing the registered CMS database and keep what was pulled")]
		public bool Unregister { get; set; }

		/// <summary>Deletes what was pulled from the database.</summary>
		[CommandLineArg("--remove", HelpText = "Unregister the CMS database and delete what was pulled from it, leaving Notion as it is")]
		public bool Remove { get; set; }

		/// <summary>Completes the schema of the database in Notion.</summary>
		[CommandLineArg("--fix", HelpText = "Add the properties and choices a CMS database lacks in Notion, and report what else differs")]
		public bool Fix { get; set; }

		/// <summary>The database to remove or fix, as a list of one when the line names it.</summary>
		[CommandLineArg("--database", HelpText = "With --remove or --fix, the CMS database (default: the repository's)", Max = 1)]
		public IEnumerable<string> Database { get; set; }

		/// <summary>The folder of the repository, or null for the current folder.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to an existing Local Notion repository (default is current directory)")]
		public string Path { get; set; }

		/// <summary>The API key for Notion.</summary>
		[CommandLineArg("--key", "-k", HelpText = "With --add or --fix, Notion API key (prefer NOTION_API_KEY_FILE to keep it out of shell history)")]
		public string APIKey { get; set; }

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; }
	}

	/// <summary>The options of the clean command.</summary>
	public class CleanRepositoryCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to Local Notion repository")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;

	}

	/// <summary>The options of the remove command, which names the objects one by one or the whole repository.</summary>
	public class RemoveRepositoryCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to Local Notion repository (default is current working dir)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>Removes the whole repository.</summary>
		[CommandLineArg("--all", HelpText = "Removes entire repository")]
		public bool All { get; set; }

		/// <summary>The Notion objects to remove.</summary>
		[CommandLineArg("--objects", "-o", HelpText = "List of Notion objects to remove (i.e. pages, databases, workspaces)")]
		public IEnumerable<Guid> Objects { get; set; } = [];

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;

	}

	/// <summary>The options of the list command, which may narrow the list to named objects and to titles that match a filter.</summary>
	public class ListContentsCommandArguments : CommandArgumentsBase {

		/// <summary>The Notion objects to list. Without any, the workspace is listed.</summary>
		[CommandLineArg("--objects", "-o", HelpText = "List only these objects")]
		public IEnumerable<Guid> Objects { get; set; } = [];

		/// <summary>Lists every object the integration can reach.</summary>
		[CommandLineArg("--all", "-a", HelpText = "Lists all objects your integration has access to (in CMS mode lists only CMS items)")]
		public bool All { get; set; } = false;

		/// <summary>The text that listed titles contain.</summary>
		[CommandLineArg("--filter", "-f", HelpText = "Filter by object title")]
		public string Filter { get; set; } = null;

		/// <summary>The API key for Notion, over the repository's.</summary>
		[CommandLineArg("--key", "-k", HelpText = "Notion API key to (overrides key specified in repository)")]
		public string APIKey { get; set; } = null;

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to Local Notion repository (default is current working dir)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;
	}

	/// <summary>The options of the pull command, which a sync shares. A line names objects, or all of them.</summary>
	[CommandLineArgGroup("target", CommandLineArgGroupPolicy.AtLeastOne)]
	public class PullRepositoryCommandArguments : CommandArgumentsBase {

		/// <summary>The Notion objects to pull.</summary>
		[CommandLineArg("--objects", "-o", HelpText = "List of Notion objects to pull (i.e. pages, databases)", Group = "target")]
		public IEnumerable<Guid> Objects { get; set; } = [];

		/// <summary>Pulls every object, or every CMS item in CMS mode.</summary>
		[CommandLineArg("--all", "-a", HelpText = "Pull all objects into repository (in CMS mode, all CMS items only)", Group = "target")]
		public bool PullAll { get; set; }

		/// <summary>The API key for Notion, over the one the user's secrets or the repository keep.</summary>
		[CommandLineArg("--key", "-k", HelpText = "Notion API key to use (overrides NOTION_API_KEY_FILE and your user secrets)")]
		public string APIKey { get; set; } = null;

		/// <summary>
		/// The token_v2 cookie of a Notion user, over the one the user's secrets or the repository keep. With one, a pull reads Notion's private
		/// API as well.
		/// </summary>
		[CommandLineArg("--token-v2", HelpText =
			"Notion token_v2 cookie (browser F12 > Application > Cookies > https://www.notion.so) that lets the pull also read Notion's private API " +
			"(overrides NOTION_TOKEN_V2_FILE and your user secrets; prefer 'localnotion secrets set notion_token_v2')")]
		public string TokenV2 { get; set; } = null;

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to Local Notion repository (default is current working dir)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>Whether the line asked to render after the pull, or null when it did not say.</summary>
		[CommandLineArg("--render", HelpText = "Renders objects after pull: true or false (a bare option means true)")]
		public bool? RenderOption { get; set; }

		public bool Render { get => RenderOption ?? true; set => RenderOption = value; }

		/// <summary>The output of the rendering.</summary>
		[CommandLineArg("--render-type", HelpText = "Type of rendering to use (HTML)", Default = RenderType.HTML)]
		public RenderType RenderOutput { get; set; }

		/// <summary>The mode of the rendering.</summary>
		[CommandLineArg("--render-mode", HelpText = "Rendering mode for objects (ReadOnly, Editable)", Default = RenderMode.ReadOnly)]
		public RenderMode RenderMode { get; set; }

		/// <summary>Reloads NGINX after the pull whether or not anything changed.</summary>
		[CommandLineArg("--nginx-reload-force", HelpText = "Reloads NGINX server after pull irrespective of updates or not")]
		public bool NginxReloadForce { get; set; }

		/// <summary>Reloads NGINX after a pull that changed something.</summary>
		[CommandLineArg("--nginx-reload", HelpText = "Reloads NGINX server only on update")]
		public bool NginxReload { get; set; }

		/// <summary>Whether the line asked to continue after a failure, or null when it did not say.</summary>
		[CommandLineArg("--fault-tolerant", HelpText = "Continues processing on failures: true or false (a bare option means true)")]
		public bool? FaultTolerantOption { get; set; }

		public bool FaultTolerant { get => FaultTolerantOption ?? true; set => FaultTolerantOption = value; }

		/// <summary>Downloads objects even when they are unchanged.</summary>
		[CommandLineArg("--force", HelpText = "Forces downloading of objects even if unchanged")]
		public bool Force { get; set; } = false;

		/// <summary>Pulls a database only where Notion changed it since its last pull, instead of comparing every page.</summary>
		[CommandLineArg("--fast", HelpText = "Pulls only what changed in Notion since the last pull of each database (moves and deletions made through the API below a row need a full pull)")]
		public bool Fast { get; set; } = false;

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;

		/// <summary>Set by sync between polls, so that pulling all objects reads only those edited since, newest first.</summary>
		public DateTime? EditedSince { get; set; }

		/// <summary>Set by every pull to the objects that failed, in whole or in part. The next poll of a sync pulls them again.</summary>
		public Guid[] FailedObjects { get; set; } = [];

	}

	/// <summary>The options of the sync command, which is a pull that repeats.</summary>
	public class SyncRepositoryCommandArguments : PullRepositoryCommandArguments {

		/// <summary>The seconds between polls.</summary>
		[CommandLineArg("--poll-frequency", "-f", HelpText = "How often to poll Notion for changes", Default = 30)]
		public int PollFrequency { get; set; }
	}

	/// <summary>The options of the render command, which renders from what the repository already holds.</summary>
	public class RenderCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-p", HelpText = "Path to Local Notion repository (default is current working dir)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The objects to render.</summary>
		[CommandLineArg("--objects", "-o", HelpText = "List of object ID's to render (i.e. page(s), database(s), workspace)")]
		public IEnumerable<Guid> Objects { get; set; } = [];

		/// <summary>Renders every object of the repository.</summary>
		[CommandLineArg("--all", "-a", HelpText = "Renders all objects in repository")]
		public bool RenderAll { get; set; }

		/// <summary>The output of the rendering.</summary>
		[CommandLineArg("--render-type", HelpText = "Type of rendering to use (HTML)", Default = RenderType.HTML)]
		public RenderType RenderOutput { get; set; }

		/// <summary>The mode of the rendering.</summary>
		[CommandLineArg("--render-mode", HelpText = "Rendering mode for objects (ReadOnly, Editable)", Default = RenderMode.ReadOnly)]
		public RenderMode RenderMode { get; set; }

		/// <summary>Whether the line asked to continue after a failure, or null when it did not say.</summary>
		[CommandLineArg("--fault-tolerant", HelpText = "Continues processing on failures: true or false (a bare option means true)")]
		public bool? FaultTolerantOption { get; set; }

		public bool FaultTolerant { get => FaultTolerantOption ?? true; set => FaultTolerantOption = value; }

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;

	}

	/// <summary>The secrets command, which names one action. A line returns the action, which is a <see cref="SecretsActionArgumentsBase"/>.</summary>
	[CommandLineArgGroup("action", CommandLineArgGroupPolicy.ExactlyOne)]
	public class SecretsCommandArguments : CommandArgumentsBase {

		/// <summary>Stores a secret.</summary>
		[CommandLineArg("set", HelpText = "Store a secret, read from a hidden prompt or, when input is redirected, from standard input", Group = "action")]
		public SetSecretCommandArguments Set { get; set; }

		/// <summary>Removes a secret.</summary>
		[CommandLineArg("remove", HelpText = "Remove a secret", Group = "action")]
		public RemoveSecretCommandArguments Remove { get; set; }

		/// <summary>Lists the names of the secrets.</summary>
		[CommandLineArg("list", HelpText = "List the names of the stored secrets, never their values", Group = "action")]
		public ListSecretsCommandArguments List { get; set; }
	}

	/// <summary>An action of the secrets command, which is what a secrets line returns.</summary>
	public abstract class SecretsActionArgumentsBase : CommandArgumentsBase {
	}

	/// <summary>The options of secrets set.</summary>
	public class SetSecretCommandArguments : SecretsActionArgumentsBase {

		/// <summary>The secret to store.</summary>
		[CommandLineValue(0, "name", Required = true, HelpText = "The secret: notion_api_key or notion_token_v2")]
		public LocalNotionSecret? Name { get; set; }
	}

	/// <summary>The options of secrets remove.</summary>
	public class RemoveSecretCommandArguments : SecretsActionArgumentsBase {

		/// <summary>The secret to remove.</summary>
		[CommandLineValue(0, "name", Required = true, HelpText = "The secret: notion_api_key or notion_token_v2")]
		public LocalNotionSecret? Name { get; set; }
	}

	/// <summary>The options of secrets list, which has none.</summary>
	public class ListSecretsCommandArguments : SecretsActionArgumentsBase {
	}

	/// <summary>The options of the prune command, which has always named its path with -r.</summary>
	public class PruneCommandArguments : CommandArgumentsBase {

		/// <summary>The folder of the repository.</summary>
		[CommandLineArg("--path", "-r", HelpText = "Path to Local Notion repository (default current working dir)")]
		public string Path { get; set; } = GetDefaultRepoFolder();

		/// <summary>The objects to keep.</summary>
		[CommandLineArg("--objects", "-o", HelpText = "List of object ID's to keep (i.e. page(s), database(s), workspace)")]
		public IEnumerable<Guid> Objects { get; set; } = [];

		/// <summary>Displays debug information.</summary>
		[CommandLineArg("--verbose", "-v", HelpText = "Display debug information in console output")]
		public bool Verbose { get; set; } = false;

	}

}
