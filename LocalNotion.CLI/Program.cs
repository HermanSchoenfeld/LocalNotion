// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Text;
using LocalNotion.Core;
using Notion.Client;
using Sphere10.Framework;
using Sphere10.Framework.Application;

namespace LocalNotion.CLI;

// The program: its globals, Main, and what the commands share. The command line and each command are in the other parts of this class.
public static partial class Program {

	private const string LinuxNGinxReloadCommand = "systemctl reload nginx";
	private const string WinNGinxReloadCommand = "nginx -s reload";

	private static CancellationTokenSource CancelProgram { get; } = new CancellationTokenSource();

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
	/// The main entry point for the application. It runs the command that the line names and returns its exit code. Help, the version and the
	/// answer to a line that cannot be read are written to the error stream, as every release has done, and only the version ends with success.
	/// </summary>
	[STAThread]
	public static async Task<int> Main(string[] args) {
		// Keep what Newtonsoft.Json reaches by reflection in a native build. An ordinary build is not affected.
		AOTFixes.Retain();

		// Run the command line while the Framework is started. Leaving the block ends it, whatever the command did.
		using (BuildFramework().Start()) {
			// Break and CTRL-C cancel the command instead of ending the process at once.
			Console.CancelKeyPress += (sender, args) => {
				Console.WriteLine("Cancelling");
				args.Cancel = true;
				CancelProgram.Cancel();
			};

			// A line that names no command is answered with its message, which holds its mistakes before the help of the command it reached.
			if (!LocalNotionCommandLine.TryParse(args, out CommandArgumentsBase command, out var message, out var errorType)) {
				Console.Error.WriteLine(message);
				// Give the output time to reach a parent process before this one ends.
				await Task.Delay(200);
				return errorType == CommandLineErrorType.Version ? Constants.ERRORCODE_OK : Constants.ERRORCODE_COMMANDLINE_ERROR;
			}

			// Run the command that the line names. A sync is a pull, so it is matched first.
			return command switch {
				StatusRepositoryCommandArguments status => await ExecuteCommandAsync(status, ExecuteStatusCommandAsync),
				InitRepositoryCommandArguments init => await ExecuteCommandAsync(init, ExecuteInitCommandAsync),
				GitRepositoryCommandArguments git => await ExecuteCommandAsync(git, ExecuteGitCommandAsync),
				ThemesCommandArguments themes => await ExecuteCommandAsync(themes, ExecuteThemesCommandAsync),
				RedirectsCommandArguments redirects => await ExecuteCommandAsync(redirects, ExecuteRedirectsCommandAsync),
				CMSCommandArguments cms => await ExecuteCommandAsync(cms, (arguments, token) => ExecuteCMSCommandAsync(arguments, token)),
				CleanRepositoryCommandArguments clean => await ExecuteCommandAsync(clean, ExecuteCleanCommandAsync),
				RemoveRepositoryCommandArguments remove => await ExecuteCommandAsync(remove, ExecuteRemoveCommandAsync),
				ListContentsCommandArguments list => await ExecuteCommandAsync(list, ExecuteListCommand),
				SyncRepositoryCommandArguments sync => await ExecuteCommandAsync(sync, ExecuteSyncCommandAsync),
				PullRepositoryCommandArguments pull => await ExecuteCommandAsync(pull, ExecutePullCommandAsync),
				RenderCommandArguments render => await ExecuteCommandAsync(render, ExecuteRenderCommandAsync),
				PruneCommandArguments prune => await ExecuteCommandAsync(prune, ExecutePruneCommandAsync),
				_ => throw new NotSupportedException($"No command runs {command.GetType().Name}.")
			};
		}
	}

	/// <summary>
	/// Composes the Framework that the program runs in. It describes this assembly's product under any host, so the command line's texts carry its
	/// product tokens, and the renderer's and the content library's modules build the chain of theme providers that rendering reads.
	/// </summary>
	public static Sphere10FrameworkBuilder BuildFramework()
		=> Sphere10Framework.Instance
			.Build()
			.WithOptions(Sphere10FrameworkOptions.Default)
			.UseAssemblyInfo(typeof(Program).Assembly)
			.AddModule<Sphere10.Framework.Web.VisualRenderer.ModuleConfiguration>()
			.AddModule<LocalNotion.Core.ModuleConfiguration>()
			.AddModule<ModuleConfiguration>();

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

	// Sends each request once, so that cms --add never creates twice.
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

}
