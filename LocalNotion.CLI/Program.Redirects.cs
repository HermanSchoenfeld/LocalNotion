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

// The redirects command.
public static partial class Program {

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

}
