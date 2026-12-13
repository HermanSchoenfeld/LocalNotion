// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Text;

namespace LocalNotion.CLI;

/// <summary>Asks for a <c>token_v2</c> at the console of the process, where the token never shows as it is typed or pasted.</summary>
public sealed class ProcessTokenV2Console : ITokenV2Console {

	/// <inheritdoc />
	/// <remarks>A console whose input or output is redirected belongs to a script, a service or a container, which cannot answer.</remarks>
	public bool CanAsk => Environment.UserInteractive && !Console.IsInputRedirected && !Console.IsOutputRedirected && !Console.IsErrorRedirected;

	/// <inheritdoc />
	public string Ask(string question) {
		Console.Write(question);
		var answer = new StringBuilder();
		while (true) {
			var key = Console.ReadKey(true);
			if (key.Key == ConsoleKey.Enter)
				break;
			if (key.Key == ConsoleKey.Backspace) {
				if (answer.Length > 0)
					answer.Length--;
			} else if (!char.IsControl(key.KeyChar)) {
				answer.Append(key.KeyChar);
			}
		}
		Console.WriteLine();
		return answer.ToString();
	}
}
