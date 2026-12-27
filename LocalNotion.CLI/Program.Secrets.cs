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

// The secrets command.
public static partial class Program {

	/// <summary>
	/// Stores, removes or lists the credentials that the user's secrets keep for every repository of the user. A value is read unseen from a
	/// person at the console, or from standard input when a script gives it, and is never written out.
	/// </summary>
	public static Task<int> ExecuteSecretsCommandAsync(SecretsActionArgumentsBase arguments, CancellationToken cancellationToken) {
		Guard.ArgumentNotNull(arguments, nameof(arguments));
		cancellationToken.ThrowIfCancellationRequested();
		int exitCode;
		if (arguments is ListSecretsCommandArguments) {
			// A list names what is kept, in order, and never a value.
			foreach (var name in UserSecrets.Names.OrderBy(name => name, StringComparer.Ordinal))
				Console.WriteLine(name);
			exitCode = Constants.ERRORCODE_OK;
		} else if (arguments is RemoveSecretCommandArguments remove) {
			// A removal names a secret that is kept.
			var name = GetSecretName(remove.Name.Value);
			var removed = UserSecrets.Remove(name);
			if (removed)
				Console.WriteLine($"The {name} was removed from your user secrets.");
			else
				Console.Error.WriteLine($"No {name} is kept in your user secrets.");
			exitCode = removed ? Constants.ERRORCODE_OK : Constants.ERRORCODE_COMMANDLINE_ERROR;
		} else {
			// A person types the value unseen, and a script gives it on standard input, with the space and the quotes a copy can carry.
			var name = GetSecretName(((SetSecretCommandArguments)arguments).Name.Value);
			var console = TokenV2Console ?? new ProcessTokenV2Console();
			var value = (console.CanAsk ? console.Ask($"Paste the {name}, then press Enter: ") : Console.In.ReadToEnd())
				.ToNullWhenWhitespace()?.Trim().Trim('"');
			if (value is null) {
				Console.Error.WriteLine($"No {name} was given, so nothing was stored.");
				exitCode = Constants.ERRORCODE_COMMANDLINE_ERROR;
			} else {
				UserSecrets.Set(name, value);
				Console.WriteLine($"The {name} is kept in your user secrets, for every repository you use.");
				exitCode = Constants.ERRORCODE_OK;
			}
		}
		return Task.FromResult(exitCode);
	}

}
