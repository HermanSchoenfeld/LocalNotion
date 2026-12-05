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

// The remove command.
public static partial class Program {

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

}
