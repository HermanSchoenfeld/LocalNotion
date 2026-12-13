// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.CLI;

/// <summary>What a pull asks the person at the console for a missing <c>token_v2</c> through.</summary>
public interface ITokenV2Console {

	/// <summary>Whether a person can be asked: someone reads what is written and can type an answer.</summary>
	bool CanAsk { get; }

	/// <summary>Writes a question and reads the answer without showing what is typed.</summary>
	/// <param name="question">The question.</param>
	/// <returns>What was typed before Enter, which is empty when Enter was pressed alone.</returns>
	string Ask(string question);
}
