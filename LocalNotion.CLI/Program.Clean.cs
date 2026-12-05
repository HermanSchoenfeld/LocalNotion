// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using LocalNotion.Core;
using Sphere10.Framework;

namespace LocalNotion.CLI;

// The clean command.
public static partial class Program {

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

}
