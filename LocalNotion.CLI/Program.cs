// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Text;
using LocalNotion.Core;
using Sphere10.Framework;
using Sphere10.Framework.Application;
using Sphere10.Framework.Web.Notion;
using V1 = Sphere10.Framework.Web.Notion.V1;
using V3 = Sphere10.Framework.Web.Notion.V3;

namespace LocalNotion.CLI;

// The program: its globals, Main, and what the commands share. The command line and each command are in the other parts of this class.
public static partial class Program {

	private const string LinuxNGinxReloadCommand = "systemctl reload nginx";
	private const string WinNGinxReloadCommand = "nginx -s reload";

	/// <summary>What Local Notion cannot learn of a workspace without a <c>token_v2</c>, as its warning tells it.</summary>
	public const string TokenV2MissingFeatures =
		"Without it Local Notion reads Notion's official API alone and cannot glean a lot of what Notion shows: whether a page is full width, " +
		"in small text or in another font, where a page cover and a card cover were moved to, the sizes that images, videos, embeds and table " +
		"columns were dragged to, wrapped code, the title, description and picture of a bookmark, and the order and hiding of board groups with " +
		"the order rows were dragged into. A fast pull also finds an edit only once Notion's search lists it.";

	/// <summary>How a person gets the <c>token_v2</c> of their Notion account, and what it grants.</summary>
	public const string TokenV2HowToGet =
		"To get it, sign in to https://www.notion.so in a browser, open the developer tools (F12) and copy the value of the cookie named token_v2 " +
		"(Chrome and Edge: Application > Cookies > https://www.notion.so; Firefox: Storage > Cookies). It grants that user's whole account and " +
		"stops working when the user signs out.";

	// The console that a missing token is asked for through, and whether the person at it already went on without a token, which a
	// sync must not ask again at every poll.
	private static ITokenV2Console _tokenV2Console;
	private static bool _tokenV2Declined;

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

	private static string ResolveNotionApiKey(string explicitKey, string repositoryKey = null)
		=> ResolveSecret(explicitKey, "NOTION_API_KEY_FILE", repositoryKey);

	// The token_v2 cookie that opens Notion's private API to a pull. Null leaves a pull to the official API alone.
	private static string ResolveNotionTokenV2(string explicitToken, string repositoryToken = null)
		=> ResolveSecret(explicitToken, "NOTION_TOKEN_V2_FILE", repositoryToken);

	/// <summary>
	/// The console that a pull asks for a missing <c>token_v2</c> through. Null, the default, is the console of the process, which
	/// asks only when a person can answer: its input and its output are not redirected.
	/// </summary>
	public static ITokenV2Console TokenV2Console {
		get => _tokenV2Console;
		set {
			// Another console has not been asked yet.
			_tokenV2Console = value;
			_tokenV2Declined = false;
		}
	}

	/// <summary>
	/// Complains that a pull, or the set-up of a repository, has no <c>token_v2</c> and asks for it at the console. A token that is given is
	/// kept in the repository, which the caller saves. Without an answer the command goes on with the official API alone.
	/// </summary>
	/// <param name="repository">The repository that keeps the token.</param>
	/// <param name="logger">Receives the complaint.</param>
	/// <param name="console">The console to ask through, or null for the console of the process.</param>
	/// <returns>The token, or null when none was given.</returns>
	public static string RequestNotionTokenV2(ILocalNotionRepository repository, ILogger logger, ITokenV2Console console = null) {
		// Say every way of giving the token, what cannot be read without it and how to get it.
		logger.Warning(
			"No token_v2 was supplied by --token-v2, NOTION_TOKEN_V2_FILE, or the repository (notion_token_v2 in registry.json). " +
			TokenV2MissingFeatures + " " + TokenV2HowToGet
		);

		// Ask once, and only a person.
		console ??= new ProcessTokenV2Console();
		if (_tokenV2Declined || !console.CanAsk)
			return null;
		var token = console.Ask(
			"Paste the token_v2 cookie of a signed-in Notion user, then press Enter. It is kept in this repository's registry.json. " +
			"Press Enter alone to go on without it: "
		).ToNullWhenWhitespace()?.Trim().Trim('"');
		if (token is null) {
			_tokenV2Declined = true;
			logger.Warning("Going on without token_v2.");
			return null;
		}

		// The pull saves the repository at its end, and the token with it.
		repository.UpdateNotionTokenV2(token);
		logger.Info("The token_v2 is kept in the repository.");
		return token;
	}

	private static string ResolveSecret(string explicitSecret, string fileVariable, string repositorySecret) {
		// A secret that the command line gives wins.
		if (!string.IsNullOrWhiteSpace(explicitSecret))
			return explicitSecret;

		// Then comes the secret in the file that the environment variable names.
		var secretPath = Environment.GetEnvironmentVariable(fileVariable);
		if (!string.IsNullOrWhiteSpace(secretPath) && File.Exists(secretPath)) {
			var secret = File.ReadAllText(secretPath).Trim();
			if (!string.IsNullOrWhiteSpace(secret))
				return secret;
		}

		// Otherwise the repository's secret, which may be absent.
		return repositorySecret;
	}

	private static string ToFullPath(string userEnteredPath) {
		if (Path.IsPathFullyQualified(userEnteredPath))
			return userEnteredPath;
		return Path.GetFullPath(userEnteredPath, Environment.CurrentDirectory);
	}

	// Sends each request once, so that cms --add never creates twice. A request that Notion never answers fails as a timeout, which a
	// time limit of the HTTP client alone would report as a cancellation.
	private static V1.INotionClient CreateNotionClient(string apiKey)
		=> new V1.NotionClient(new V1.NotionClientOptions { AuthToken = apiKey, RequestTimeout = TimeSpan.FromSeconds(90) });

	// The options of a client of the official API that sends requests under the retry policy of a pull, each with a timeout of thirty seconds.
	private static V1.NotionClientOptions RetryingClientOptions(string apiKey, ILogger logger)
		=> new() { AuthToken = apiKey, RetryPolicy = new NotionRetryPolicy(logger), RequestTimeout = TimeSpan.FromSeconds(30) };

	// Sends requests under the retry policy of a pull, for a command that changes Notion in steps it can repeat.
	private static V1.INotionClient CreateRetryingNotionClient(string apiKey, ILogger logger) => new V1.NotionClient(RetryingClientOptions(apiKey, logger));

	/// <summary>
	/// Creates what a pull or a listing reads Notion through: the official API, and the private API as well when there is a token for it.
	/// Both send their requests under the retry policy of a pull, each with a timeout of thirty seconds, and end with the gateway.
	/// </summary>
	/// <param name="apiKey">The API key of the integration.</param>
	/// <param name="tokenV2">The <c>token_v2</c> cookie of a Notion user, or null or blank to read the official API alone.</param>
	/// <param name="logger">Receives what the clients and the gateway report.</param>
	public static INotionGateway CreateNotionGateway(string apiKey, string tokenV2, ILogger logger)
		=> new NotionGateway(
			new NotionApi(
				new NotionApiOptions {
					V1 = RetryingClientOptions(apiKey, logger),
					V3 = new V3.NotionClientOptions {
						TokenV2 = tokenV2.ToNullWhenWhitespace(),
						RetryPolicy = new NotionRetryPolicy(logger),
						RequestTimeout = TimeSpan.FromSeconds(30)
					}
				}
			),
			logger,
			true
		);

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
