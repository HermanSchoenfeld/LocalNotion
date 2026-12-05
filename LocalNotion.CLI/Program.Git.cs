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

namespace LocalNotion.CLI;

// The git command.
public static partial class Program {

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

}
