// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.InteropServices;
using LocalNotion.Core;
using Sphere10.Framework;

namespace LocalNotion.CLI;

// The init command.
public static partial class Program {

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
		// The credentials the command was given are the user's, kept in their secrets rather than in the registry, which Git may publish.
		KeepSecret(LocalNotionSecret.NotionApiKey, arguments.APIKey, consoleLogger);
		KeepSecret(LocalNotionSecret.NotionTokenV2, arguments.TokenV2, consoleLogger);
		await using var repo = await LocalNotionRepository.CreateNew(
			arguments.Path,
			null,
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

		// A repository that its pulls have no token_v2 for says what they will miss, and a person at the console can give one now.
		if (string.IsNullOrWhiteSpace(ResolveNotionTokenV2(arguments.TokenV2)))
			RequestNotionTokenV2(consoleLogger, TokenV2Console);
		if (gitSettings.Enabled && !await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken))
			return Constants.ERRORCODE_FAIL;
		consoleLogger.Info("Location Notion repository has been created");
		return Constants.ERRORCODE_OK;
	}

	private static string GetInputPathRelativeToRepo(string repoPath, string userEnteredPath) {
		if (Path.IsPathFullyQualified(userEnteredPath))
			return Path.GetRelativePath(repoPath, userEnteredPath); ;
		return Path.GetRelativePath(repoPath, Path.GetFullPath(userEnteredPath, Environment.CurrentDirectory));
	}

}
