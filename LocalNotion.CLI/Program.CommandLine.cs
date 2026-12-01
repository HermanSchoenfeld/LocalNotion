// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.CommandLine;
using System.CommandLine.Help;
using System.CommandLine.Parsing;
using System.Reflection;
using LocalNotion.Core;
using Notion.Client;
using Sphere10.Framework;

namespace LocalNotion.CLI;

// The command line of Local Notion: its commands and their options, how a line is read into the arguments of a command, and how help, the
// version and a mistaken line are answered. The commands themselves are in the other parts of this class.
public static partial class Program {

	/// <summary>
	/// Reads a command line without running anything. The request says whether the line names a command, asks for help or the version, or
	/// cannot be read, and carries the command's arguments or the reasons.
	/// </summary>
	public static CommandLineRequest ParseCommandLineArguments(string[] args) {
		// An argument that starts with @ stays what it is. It names no file of further arguments.
		ArgumentNullException.ThrowIfNull(args);
		var commandLine = CreateCommandLine();
		var configuration = new ParserConfiguration { ResponseFileTokenReplacer = null };
		var parse = commandLine.Root.Parse(args, configuration);
		var command = parse.CommandResult.Command;

		// Help is answered before anything else, also for a line that could not run as it stands.
		var helpOption = commandLine.Root.Options.OfType<HelpOption>().Single();
		if (parse.GetResult(helpOption) != null)
			return new CommandLineRequest { Type = CommandLineRequestType.Help, Text = DescribeCommand(commandLine.Root, command, configuration) };
		if (ReferenceEquals(command, commandLine.Help) && parse.Errors.Count == 0) {
			var name = parse.GetValue(commandLine.HelpTopic);
			var topic = name == null ? commandLine.Root : commandLine.Root.Subcommands.FirstOrDefault(candidate => candidate.Name == name);
			return topic != null
				? new CommandLineRequest { Type = CommandLineRequestType.Help, Text = DescribeCommand(commandLine.Root, topic, configuration) }
				: new CommandLineRequest {
					Type = CommandLineRequestType.Invalid,
					Errors = [$"Command '{name}' is not recognized."],
					Text = DescribeCommand(commandLine.Root, commandLine.Root, configuration)
				};
		}

		// The version is the product's name and its informational version, as releases are checked for it.
		var versionOption = commandLine.Root.Options.OfType<VersionOption>().Single();
		if (parse.GetResult(versionOption) != null && parse.Errors.Count == 0 || ReferenceEquals(command, commandLine.Version) && parse.Errors.Count == 0)
			return new CommandLineRequest { Type = CommandLineRequestType.Version, Text = DescribeVersion() };

		// A line that cannot be read is answered with its mistakes and the help of the command it reached.
		if (parse.Errors.Count > 0)
			return new CommandLineRequest {
				Type = CommandLineRequestType.Invalid,
				Errors = parse.Errors.Select(error => error.Message).ToArray(),
				Text = DescribeCommand(commandLine.Root, command, configuration)
			};

		// The line names a command. Every command takes the hidden option that names its cancellation file.
		var verb = commandLine.Verbs.Single(candidate => ReferenceEquals(candidate.Command, command));
		var arguments = verb.Bind(parse);
		arguments.CancelTriggerPath = parse.GetValue(commandLine.CancelTrigger);
		return new CommandLineRequest { Type = CommandLineRequestType.Command, Arguments = arguments, Execute = factory => verb.Execute(arguments, factory) };
	}

	/// <summary>
	/// Runs a command line and returns the exit code. Help, the version and the mistakes of a line that cannot be read are written to the
	/// error stream, as every release has done, and help and a mistaken line both end with the command-line error code.
	/// </summary>
	public static async Task<int> ProcessCommandLineAsync(string[] args, Func<string, INotionClient> cmsClientFactory = null) {
		// A line that names a command runs it.
		var request = ParseCommandLineArguments(args);
		if (request.Type == CommandLineRequestType.Command)
			return await request.Execute(cmsClientFactory);

		// Say what is wrong before showing how the command is used.
		foreach (var error in request.Errors)
			Console.Error.WriteLine(error);
		if (request.Errors.Length > 0)
			Console.Error.WriteLine();
		Console.Error.WriteLine(request.Text);

		// Give the output time to reach a parent process before this one ends.
		await Task.Delay(200);
		return request.Type == CommandLineRequestType.Version ? Constants.ERRORCODE_OK : Constants.ERRORCODE_COMMANDLINE_ERROR;
	}

	// The commands and options of the program. They are built for each line, so that a default such as the current folder is read when it is used.
	private static CommandLine CreateCommandLine() {
		// Every command takes the hidden option, and the two words that older releases answered as commands still work.
		var cancelTrigger = new Option<string>("--cancel-trigger") { Hidden = true, Recursive = true };
		var helpTopic = new Argument<string>("command") { Description = "The command to describe", Arity = ArgumentArity.ZeroOrOne };
		var help = new Command("help", "Display more information on a specific command") { helpTopic };
		var version = new Command("version", "Display version information");
		CommandLineVerb[] verbs = [
			CreateStatusVerb(), CreateInitVerb(), CreateGitVerb(), CreateThemesVerb(), CreateRedirectsVerb(), CreateCMSVerb(), CreateCreateCMSVerb(),
			CreateCleanVerb(), CreateRemoveVerb(), CreateListVerb(), CreatePullVerb(), CreateSyncVerb(), CreateRenderVerb(), CreatePruneVerb()
		];

		// The root has no action of its own, so a line without a command is a mistake.
		var root = new RootCommand(typeof(Program).Assembly.GetCustomAttribute<AssemblyDescriptionAttribute>()?.Description ?? string.Empty) { cancelTrigger };
		foreach (var verb in verbs)
			root.Subcommands.Add(verb.Command);
		root.Subcommands.Add(help);
		root.Subcommands.Add(version);
		return new CommandLine(root, verbs, cancelTrigger, help, helpTopic, version);
	}

	#region Commands

	// The command that reports the status of a repository.
	private static CommandLineVerb CreateStatusVerb() {
		// The command takes the repository's folder and nothing else of its own.
		var path = RepositoryPath("Path to Local Notion repository");
		var verbose = Verbose();
		return Verb(new Command("status", "Provides status of the Local Notion repository") { path, verbose },
			parse => new StatusRepositoryCommandArguments { Path = parse.GetValue(path), Verbose = parse.GetValue(verbose) },
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteStatusCommandAsync));
	}

	// The command that creates a repository, with an option for every setting that a new repository has.
	private static CommandLineVerb CreateInitVerb() {
		// The settings of the repository come first, then the overrides of its folders, its link mode and its base address.
		var path = RepositoryPath("Path to Local Notion repository");
		var key = Text("--key", "Notion API key to use when contacting notion (do not pass in low security environment)", "-k");
		var cms = Text("--cms", "Specifies that this repo will mirror Notion CMS database", "-c");
		var logLevel = Choice("--log-level", "Logging level in log files (Options: debug, info, warning, error)", LogLevel.Info, "-l");
		var profile = Choice("--profile", "Determines how to organizes files and generate links in your repository (options: backup, offline, publishing, website)",
			LocalNotionProfileDescriptor.Backup, "-x");
		var themes = new Option<string[]>("--themes", "-t") {
			Description = "Built-in or custom theme(s) used for rendering",
			Arity = ArgumentArity.OneOrMore,
			AllowMultipleArgumentsPerToken = true,
			DefaultValueFactory = _ => ["default"]
		};
		var themeHosting = Choice("--theme-hosting", "Where online pages load their theme files from: their CDN or the website itself (options: cdn, local)",
			Sphere10.Framework.Web.VisualRenderer.ThemeHosting.Cdn);
		var verbose = Verbose();
		var git = Switch("--git", "Enable change tracking via git");
		var gitPush = Switch("--git-push", "Push changes to default git remote/branch when committed");
		var nginx = Switch("--nginx", "Enable NGINX hosting");
		var nginxReloadCommand = Text("--nginx-reload-cmd", "Command line used to reload NGINX web server (executed from the \".localnotion/nginx\" dir)");
		var apache = Switch("--apache", "Generate .htaccess file for Apache hosting");
		var objectsPath = Text("--override-objects-path", "Override path where notion objects are stored");
		var pagesPath = Text("--override-pages-path", "Override path where rendered pages are stored");
		var databasePath = Text("--override-db-path", "Override path where rendered databases are stored");
		var workspacePath = Text("--override-workspace-path", "Override path where rendered workspace pages are stored");
		var cmsPath = Text("--override-cms-path", "Override path where rendered cms pages are stored");
		var filesPath = Text("--override-files-path", "Override path where files are stored");
		var themesPath = Text("--override-themes-path", "Optional theme override folder (missing files use embedded defaults)");
		var logsPath = Text("--override-logs-path", "Override path that stores the log files");
		var mode = new Option<LocalNotionMode?>("--override-mode") {
			Description = "Override the link generation mode (\"offline\" generates links to local files whereas \"online\" links to remote web server",
			HelpName = ChoiceNames<LocalNotionMode>(),
			CustomParser = result => ParseChoice<LocalNotionMode>(result, "--override-mode", out var value) ? value : null
		};
		var baseUrl = Text("--override-base-url", "Override base URL for generated content links");
		var command = new Command("init", "Creates a Local Notion repository") {
			path, key, cms, logLevel, profile, themes, themeHosting, verbose, git, gitPush, nginx, nginxReloadCommand, apache, objectsPath, pagesPath, databasePath,
			workspacePath, cmsPath, filesPath, themesPath, logsPath, mode, baseUrl
		};
		return Verb(command,
			parse => new InitRepositoryCommandArguments {
				Path = parse.GetValue(path),
				APIKey = parse.GetValue(key),
				CMSDatabase = parse.GetValue(cms),
				LogLevel = parse.GetValue(logLevel),
				Profile = parse.GetValue(profile),
				Themes = parse.GetValue(themes),
				ThemeHosting = parse.GetValue(themeHosting),
				Verbose = parse.GetValue(verbose),
				EnableGit = parse.GetValue(git),
				PushRemote = parse.GetValue(gitPush),
				EnableNginx = parse.GetValue(nginx),
				NginxReloadCommand = parse.GetValue(nginxReloadCommand),
				EnableApache = parse.GetValue(apache),
				ObjectsPathOverride = parse.GetValue(objectsPath),
				PagesPathOverride = parse.GetValue(pagesPath),
				DatabasePathOverride = parse.GetValue(databasePath),
				WorkspacePathOverride = parse.GetValue(workspacePath),
				CMSPathOverride = parse.GetValue(cmsPath),
				FilesPathOverride = parse.GetValue(filesPath),
				ThemesPathOverride = parse.GetValue(themesPath),
				LogsPathOverride = parse.GetValue(logsPath),
				ModeOverride = parse.GetValue(mode),
				BaseUrlOverride = parse.GetValue(baseUrl)
			},
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteInitCommandAsync));
	}

	// The command that shows or changes whether later commands commit and push with Git.
	private static CommandLineVerb CreateGitVerb() {
		// A setting changes only when the line names its option, so neither option has a default.
		var path = RepositoryPath("Path to an existing Local Notion repository (default is current directory)");
		var enabled = Text("--enabled", "Set automatic Git staging/commits for later commands: true or false");
		var push = Text("--push", "Set automatic push after later commits: true or false (requires enabled=true to take effect)");
		return Verb(new Command("git", "Displays or changes repository Git settings without committing or pushing") { path, enabled, push },
			parse => new GitRepositoryCommandArguments { Path = parse.GetValue(path), Enabled = Given(parse, enabled), Push = Given(parse, push) },
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteGitCommandAsync));
	}

	// The command that shows or changes where a repository's online pages load their theme files from.
	private static CommandLineVerb CreateThemesVerb() {
		var path = RepositoryPath("Path to an existing Local Notion repository (default is current directory)");
		// Without the option the command only displays the setting, so the option has no default.
		var hosting = new Option<Sphere10.Framework.Web.VisualRenderer.ThemeHosting>("--hosting") {
			Description = "Load theme files from their CDN or the website itself, for pages rendered from now on (options: cdn, local)",
			HelpName = ChoiceNames<Sphere10.Framework.Web.VisualRenderer.ThemeHosting>(),
			CustomParser = result => ParseChoice<Sphere10.Framework.Web.VisualRenderer.ThemeHosting>(result, "--hosting", out var value) ? value : default
		};
		var description = "Displays or changes where a repository's online pages load their theme files from, without rendering them";
		return Verb(new Command("themes", description) { path, hosting },
			parse => new ThemesCommandArguments { Path = parse.GetValue(path), Hosting = Given(parse, hosting) },
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteThemesCommandAsync));
	}

	// The command that lists, adds or removes the redirects of a repository.
	private static CommandLineVerb CreateRedirectsVerb() {
		// Adding takes the old and the new address as the two values of one option.
		var path = RepositoryPath("Path to an existing Local Notion repository (default is current directory)");
		var add = new Option<string[]>("--add") {
			Description = "Add a redirect: the old address, then the new address, both site-relative",
			Arity = new ArgumentArity(2, 2),
			AllowMultipleArgumentsPerToken = true
		};
		var soft = Switch("--soft", "With --add, answer with 302 (temporary) instead of 301 (permanent)");
		var remove = Text("--remove", "Remove the redirect from this old address");
		var description = "Lists, adds or removes the redirects a repository keeps for changed page and file addresses";
		return Verb(new Command("redirects", description) { path, add, soft, remove },
			parse => new RedirectsCommandArguments {
				Path = parse.GetValue(path),
				Add = Given(parse, add),
				Soft = parse.GetValue(soft),
				Remove = parse.GetValue(remove)
			},
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteRedirectsCommandAsync));
	}

	// The command that shows the CMS database of a website, or adds, registers, unregisters, removes or fixes one.
	private static CommandLineVerb CreateCMSVerb() {
		// Every action is an option of its own, and the other options say what the action works on.
		var add = Switch("--add", "Create a blank CMS database in Notion beneath --parent (like create-cms)");
		var parent = Text("--parent", "With --add, ID of the Notion parent page shared with your integration");
		var title = Text("--title", "With --add, title of the new CMS database (default: My Website)");
		var register = Text("--register", "Publish this CMS database as the repository's website");
		var unregister = Switch("--unregister", "Stop publishing the registered CMS database and keep what was pulled");
		var remove = Switch("--remove", "Unregister the CMS database and delete what was pulled from it, leaving Notion as it is");
		var fix = Switch("--fix", "Add the properties and choices a CMS database lacks in Notion, and report what else differs");
		var database = Text("--database", "With --remove or --fix, the CMS database (default: the repository's)");
		var path = Text("--path", "Path to an existing Local Notion repository (default is current directory)", "-p");
		var key = Text("--key", "With --add or --fix, Notion API key (prefer NOTION_API_KEY_FILE to keep it out of shell history)", "-k");
		var verbose = Verbose();
		var description = "Displays, adds, registers, unregisters, removes or fixes the Notion CMS database of a website";
		return Verb(new Command("cms", description) { add, parent, title, register, unregister, remove, fix, database, path, key, verbose },
			parse => new CMSCommandArguments {
				Add = parse.GetValue(add),
				Parent = parse.GetValue(parent),
				Title = parse.GetValue(title),
				Register = Given(parse, register),
				Unregister = parse.GetValue(unregister),
				Remove = parse.GetValue(remove),
				Fix = parse.GetValue(fix),
				Database = Given(parse, database),
				Path = parse.GetValue(path),
				APIKey = parse.GetValue(key),
				Verbose = parse.GetValue(verbose)
			},
			(arguments, factory) => ExecuteCommandAsync(arguments, (commandArguments, token) => ExecuteCMSCommandAsync(commandArguments, token, factory)));
	}

	// The command that creates a blank CMS database in Notion beneath a parent page.
	private static CommandLineVerb CreateCreateCMSVerb() {
		// The parent page is the one option that a line must give.
		var parent = new Option<string>("--parent") { Description = "ID of the Notion parent page shared with your integration", Required = true };
		var title = new Option<string>("--title") { Description = "Title of the new CMS database", DefaultValueFactory = _ => "My Website" };
		var key = Text("--key", "Notion API key (prefer NOTION_API_KEY_FILE to keep it out of shell history)", "-k");
		var path = Text("--path", "Optional existing repository to read an API key from; no repository files are changed", "-p");
		var verbose = Verbose();
		var description = "Creates one blank Notion CMS database with the website schema and preset options";
		return Verb(new Command("create-cms", description) { parent, title, key, path, verbose },
			parse => new CreateCMSCommandArguments {
				Parent = parse.GetValue(parent),
				Title = parse.GetValue(title),
				APIKey = parse.GetValue(key),
				Path = parse.GetValue(path),
				Verbose = parse.GetValue(verbose)
			},
			(arguments, factory) => ExecuteCommandAsync(arguments,
				(commandArguments, token) => ExecuteCreateCMSCommandAsync(commandArguments, token, factory ?? CreateNotionClient)));
	}

	// The command that removes dangling pages, files and databases from a repository.
	private static CommandLineVerb CreateCleanVerb() {
		// The command takes the repository's folder and nothing else of its own.
		var path = RepositoryPath("Path to Local Notion repository");
		var verbose = Verbose();
		var description = "Cleans your local Notion repository by removing dangling pages, files and databases";
		return Verb(new Command("clean", description) { path, verbose },
			parse => new CleanRepositoryCommandArguments { Path = parse.GetValue(path), Verbose = parse.GetValue(verbose) },
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteCleanCommandAsync));
	}

	// The command that removes resources, or everything, from a repository.
	private static CommandLineVerb CreateRemoveVerb() {
		// The objects to remove are named one by one, and one switch stands for the whole repository.
		var path = RepositoryPath("Path to Local Notion repository (default is current working dir)");
		var all = Switch("--all", "Removes entire repository");
		var objects = Objects("List of Notion objects to remove (i.e. pages, databases, workspaces)");
		var verbose = Verbose();
		return Verb(new Command("remove", "Remove resources from a Local Notion repository") { path, all, objects, verbose },
			parse => new RemoveRepositoryCommandArguments {
				Path = parse.GetValue(path),
				All = parse.GetValue(all),
				Objects = Given(parse, objects),
				Verbose = parse.GetValue(verbose)
			},
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteRemoveCommandAsync));
	}

	// The command that lists the objects of Notion that can be pulled.
	private static CommandLineVerb CreateListVerb() {
		// The list can be narrowed to named objects and to the titles that match a filter.
		var objects = Objects("List only these objects");
		var all = Switch("--all", "Lists all objects your integration has access to (in CMS mode lists only CMS items)", "-a");
		var filter = Text("--filter", "Filter by object title", "-f");
		var key = Text("--key", "Notion API key to (overrides key specified in repository)", "-k");
		var path = RepositoryPath("Path to Local Notion repository (default is current working dir)");
		var verbose = Verbose();
		var description = "Lists objects from Notion which can be pulled into Local Notion";
		return Verb(new Command("list", description) { objects, all, filter, key, path, verbose },
			parse => new ListContentsCommandArguments {
				Objects = Given(parse, objects),
				All = parse.GetValue(all),
				Filter = parse.GetValue(filter),
				APIKey = parse.GetValue(key),
				Path = parse.GetValue(path),
				Verbose = parse.GetValue(verbose)
			},
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteListCommand));
	}

	// The command that pulls objects from Notion into a repository.
	private static CommandLineVerb CreatePullVerb() {
		// A pull has the options that it shares with a sync and no others.
		var options = new PullOptions();
		var command = new Command("pull", "Pulls Notion objects into a Local Notion repository");
		options.AddTo(command);
		return Verb(command,
			parse => options.Bind(parse, new PullRepositoryCommandArguments()),
			(arguments, _) => ExecuteCommandAsync(arguments, ExecutePullCommandAsync));
	}

	// The command that keeps a repository in step with Notion until the process is ended.
	private static CommandLineVerb CreateSyncVerb() {
		// A sync is a pull that repeats, so it takes every option of a pull.
		var options = new PullOptions();
		var pollFrequency = new Option<int>("--poll-frequency", "-f") { Description = "How often to poll Notion for changes", DefaultValueFactory = _ => 30 };
		var command = new Command("sync", "Synchronizes a Local Notion repository with Notion (until process manually terminated)");
		options.AddTo(command);
		command.Options.Add(pollFrequency);
		return Verb(command,
			parse => (SyncRepositoryCommandArguments)options.Bind(parse, new SyncRepositoryCommandArguments { PollFrequency = parse.GetValue(pollFrequency) }),
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteSyncCommandAsync));
	}

	// The command that renders objects from what the repository already holds.
	private static CommandLineVerb CreateRenderVerb() {
		// A line names the objects to render or asks for all of them, and may choose the type and the mode of the rendering.
		var path = RepositoryPath("Path to Local Notion repository (default is current working dir)");
		var objects = Objects("List of object ID's to render (i.e. page(s), database(s), workspace)");
		var all = Switch("--all", "Renders all objects in repository", "-a");
		var renderType = Choice("--render-type", "Type of rendering to use (HTML)", RenderType.HTML);
		var renderMode = Choice("--render-mode", "Rendering mode for objects (ReadOnly, Editable)", RenderMode.ReadOnly);
		var faultTolerant = Toggle("--fault-tolerant", "Continues processing on failures: true or false (a bare option means true)");
		var verbose = Verbose();
		var command = new Command("render", "Renders a Local Notion object (using local state only)") {
			path, objects, all, renderType, renderMode, faultTolerant, verbose
		};
		return Verb(command,
			parse => new RenderCommandArguments {
				Path = parse.GetValue(path),
				Objects = Given(parse, objects),
				RenderAll = parse.GetValue(all),
				RenderOutput = parse.GetValue(renderType),
				RenderMode = parse.GetValue(renderMode),
				FaultTolerantOption = parse.GetValue(faultTolerant),
				Verbose = parse.GetValue(verbose)
			},
			(arguments, _) => ExecuteCommandAsync(arguments, ExecuteRenderCommandAsync));
	}

	// The command that removes the objects from a repository that Notion no longer has.
	private static CommandLineVerb CreatePruneVerb() {
		// This command has always named its path with -r.
		var path = RepositoryPath("Path to Local Notion repository (default current working dir)", "-r");
		var objects = Objects("List of object ID's to keep (i.e. page(s), database(s), workspace)");
		var verbose = Verbose();
		return Verb(new Command("prune", "Removes objects from a Local Notion that no longer exist in Notion") { path, objects, verbose },
			parse => new PruneCommandArguments { Path = parse.GetValue(path), Objects = Given(parse, objects), Verbose = parse.GetValue(verbose) },
			(arguments, _) => ExecuteCommandAsync(arguments, ExecutePruneCommandAsync));
	}

	#endregion

	#region Options

	// An option that takes one text value.
	private static Option<string> Text(string name, string description, params string[] aliases) => new(name, aliases) { Description = description };

	// An option that is on when it is named. It takes no value, so a word after it is not read as one.
	private static Option<bool> Switch(string name, string description, params string[] aliases)
		=> new(name, aliases) { Description = description, Arity = ArgumentArity.Zero };

	// The repository's folder, which is the current folder unless the line names another.
	private static Option<string> RepositoryPath(string description, string alias = "-p")
		=> new("--path", alias) { Description = description, DefaultValueFactory = _ => GetDefaultRepoFolder() };

	// The switch that shows debug information in the console output.
	private static Option<bool> Verbose() => Switch("--verbose", "Display debug information in console output", "-v");

	// Notion object IDs, separated by spaces after one --objects or given with several.
	private static Option<Guid[]> Objects(string description) => new("--objects", "-o") {
		Description = description,
		Arity = ArgumentArity.OneOrMore,
		AllowMultipleArgumentsPerToken = true,
		CustomParser = result => {
			// Every value must be an object ID. The first that is not ends the reading.
			var identifiers = new List<Guid>();
			foreach (var token in result.Tokens) {
				if (!Guid.TryParse(token.Value, out var identifier)) {
					result.AddError($"Option '--objects' does not accept '{token.Value}': it is not a Notion object ID.");
					return [];
				}
				identifiers.Add(identifier);
			}
			return identifiers.ToArray();
		}
	};

	// An option that is on by default and takes true or false. Named alone it means true, and any other word after it is a mistake.
	private static Option<bool?> Toggle(string name, string description) => new(name) {
		Description = description,
		Arity = ArgumentArity.ZeroOrOne,
		CustomParser = result => {
			// The option without a word after it means true.
			if (result.Tokens.Count == 0)
				return true;
			if (bool.TryParse(result.Tokens[0].Value, out var value))
				return value;
			result.AddError($"Option '{name}' does not accept '{result.Tokens[0].Value}': use true or false.");
			return null;
		}
	};

	// An option whose value is one of an enumeration's names, written as the enumeration serializes them (for example "website").
	private static Option<TEnum> Choice<TEnum>(string name, string description, TEnum fallback, params string[] aliases)
		where TEnum : struct, Enum
		=> new(name, aliases) {
			Description = description,
			HelpName = ChoiceNames<TEnum>(),
			DefaultValueFactory = _ => fallback,
			CustomParser = result => ParseChoice<TEnum>(result, name, out var value) ? value : fallback
		};

	// The names that an enumeration option accepts, as the help shows them in place of a value.
	private static string ChoiceNames<TEnum>()
		where TEnum : struct, Enum
		=> string.Join("|", Enum.GetValues<TEnum>().Select(value => Tools.Enums.GetSerializableOrientedName(value)));

	// Reads the one value of an enumeration option, with the case and the names that earlier releases accepted. They also took the number of
	// a member, and refused a number that no member has.
	private static bool ParseChoice<TEnum>(ArgumentResult result, string name, out TEnum value)
		where TEnum : struct, Enum {
		// A number that no member has still parses, and it shows as a number again, which is how it is told apart and refused.
		var text = result.Tokens.Count == 1 ? result.Tokens[0].Value : string.Empty;
		if (Tools.Enums.TryParseEnum(typeof(TEnum), text, false, out var parsed) && !char.IsDigit(parsed.ToString()[0]) && parsed.ToString()[0] != '-') {
			value = (TEnum)parsed;
			return true;
		}
		result.AddError($"Option '{name}' does not accept '{text}'.");
		value = default;
		return false;
	}

	// The value of an option as the list that a command's arguments hold. The list is empty when the line does not name the option, and never null,
	// since the commands read it as a list.
	private static T[] Given<T>(ParseResult parse, Option<T> option) => parse.GetResult(option) is { Implicit: false } ? [parse.GetValue(option)] : [];

	// The values of a list option. The list is empty when the line does not name the option, and never null.
	private static T[] Given<T>(ParseResult parse, Option<T[]> option) => parse.GetResult(option) is { Implicit: false } ? parse.GetValue(option) ?? [] : [];

	#endregion

	#region Answers

	// The help of one command, as the parser writes it.
	private static string DescribeCommand(RootCommand root, Command command, ParserConfiguration configuration) {
		// Run the line that asks the parser for the command's help, and keep what it writes.
		using var writer = new StringWriter();
		string[] line = ReferenceEquals(command, root) ? ["--help"] : [command.Name, "--help"];
		root.Parse(line, configuration).Invoke(new InvocationConfiguration { Output = writer, Error = writer });
		return writer.ToString().TrimEnd();
	}

	// The product's name with the informational version of this build.
	private static string DescribeVersion() {
		// Both come from the attributes of this assembly.
		var assembly = typeof(Program).Assembly;
		return (assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title + " " +
			assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion).Trim();
	}

	// Makes a verb of a command, from a binding and an execution that are typed to the command's own arguments.
	private static CommandLineVerb Verb<TArguments>(Command command, Func<ParseResult, TArguments> bind, Func<TArguments, Func<string, INotionClient>, Task<int>> execute)
		where TArguments : CommandArgumentsBase
		=> new(command, bind, (arguments, factory) => execute((TArguments)arguments, factory));

	#endregion

	#region Inner Types

	// The commands of the program with the parts of the line that every command shares.
	private sealed record CommandLine(RootCommand Root, CommandLineVerb[] Verbs, Option<string> CancelTrigger, Command Help, Argument<string> HelpTopic, Command Version);

	// One command with the way to read its arguments from a line and the way to run it.
	private sealed record CommandLineVerb(
		Command Command, Func<ParseResult, CommandArgumentsBase> Bind, Func<CommandArgumentsBase, Func<string, INotionClient>, Task<int>> Execute
	);

	// The options that a pull and a sync share.
	private sealed class PullOptions {

		private readonly Option<Guid[]> _objects = Objects("List of Notion objects to pull (i.e. pages, databases)");

		private readonly Option<bool> _all = Switch("--all", "Pull all objects into repository (in CMS mode, all CMS items only)", "-a");

		private readonly Option<string> _key = Text("--key", "Notion API key to use (overrides repository key if any)", "-k");

		private readonly Option<string> _path = RepositoryPath("Path to Local Notion repository (default is current working dir)");

		private readonly Option<bool?> _render = Toggle("--render", "Renders objects after pull: true or false (a bare option means true)");

		private readonly Option<RenderType> _renderType = Choice("--render-type", "Type of rendering to use (HTML)", RenderType.HTML);

		private readonly Option<RenderMode> _renderMode = Choice("--render-mode", "Rendering mode for objects (ReadOnly, Editable)", RenderMode.ReadOnly);

		private readonly Option<bool> _nginxReloadForce = Switch("--nginx-reload-force", "Reloads NGINX server after pull irrespective of updates or not");

		private readonly Option<bool> _nginxReload = Switch("--nginx-reload", "Reloads NGINX server only on update");

		private readonly Option<bool?> _faultTolerant = Toggle("--fault-tolerant", "Continues processing on failures: true or false (a bare option means true)");

		private readonly Option<bool> _force = Switch("--force", "Forces downloading of objects even if unchanged");

		private readonly Option<bool> _verbose = Verbose();

		/// <summary>Gives a command the options, and the rule that a pull needs something to pull.</summary>
		public void AddTo(Command command) {
			// The options in the order of the help.
			foreach (var option in new Option[] {
				_objects, _all, _key, _path, _render, _renderType, _renderMode, _nginxReloadForce, _nginxReload, _faultTolerant, _force, _verbose
			})
				command.Options.Add(option);

			// A line names objects, or all of them.
			command.Validators.Add(result => {
				if (result.GetResult(_objects) == null && result.GetResult(_all) == null)
					result.AddError("At least one of the options '--objects' and '--all' is required.");
			});
		}

		/// <summary>Reads the options of a line into the arguments of a pull or a sync.</summary>
		public PullRepositoryCommandArguments Bind(ParseResult parse, PullRepositoryCommandArguments arguments) {
			// The caller creates the arguments, so that a sync receives its own kind back.
			arguments.Objects = Given(parse, _objects);
			arguments.PullAll = parse.GetValue(_all);
			arguments.APIKey = parse.GetValue(_key);
			arguments.Path = parse.GetValue(_path);
			arguments.RenderOption = parse.GetValue(_render);
			arguments.RenderOutput = parse.GetValue(_renderType);
			arguments.RenderMode = parse.GetValue(_renderMode);
			arguments.NginxReloadForce = parse.GetValue(_nginxReloadForce);
			arguments.NginxReload = parse.GetValue(_nginxReload);
			arguments.FaultTolerantOption = parse.GetValue(_faultTolerant);
			arguments.Force = parse.GetValue(_force);
			arguments.Verbose = parse.GetValue(_verbose);
			return arguments;
		}
	}

	#endregion
}
