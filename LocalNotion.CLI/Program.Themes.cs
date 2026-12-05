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

// The themes command.
public static partial class Program {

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

}
