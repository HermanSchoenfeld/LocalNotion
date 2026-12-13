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

// The sync command.
public static partial class Program {

	/// <summary>Synchronizes through a gateway that sends a failed request again, as the retry policy of a pull decides.</summary>
	public static Task<int> ExecuteSyncCommandAsync(SyncRepositoryCommandArguments arguments, CancellationToken cancellationToken)
		=> ExecuteSyncCommandAsync(arguments, cancellationToken, CreateNotionGateway);

	/// <summary>Pulls again and again until it is cancelled.</summary>
	/// <param name="arguments">The arguments.</param>
	/// <param name="cancellationToken">Cancels the sync.</param>
	/// <param name="gatewayFactory">Creates the gateway to Notion for an API key and the token of the private API, which is null when there is none.</param>
	public static async Task<int> ExecuteSyncCommandAsync(
		SyncRepositoryCommandArguments arguments,
		CancellationToken cancellationToken,
		Func<string, string, ILogger, INotionGateway> gatewayFactory
	) {
		// Poll until the sync is cancelled or, when it is not fault tolerant, until a pull fails.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		Console.WriteLine($"Synchronizing every {arguments.PollFrequency} seconds (send Break or CTRL-C to stop)");
		DateTime? previousPollStart = null;
		while (true) {
			Console.WriteLine($"Synchronizing Updates: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
			// The first poll reads the whole workspace, and later polls read only what was edited since the previous successful poll began.
			// Notion reports edit times to the minute, so the window reaches two minutes further back.
			var pollStart = DateTime.UtcNow;
			arguments.EditedSince = previousPollStart?.AddMinutes(-2);
			var result = await ExecutePullCommandAsync(arguments, cancellationToken, gatewayFactory);
			if (result != Constants.ERRORCODE_OK && !arguments.FaultTolerant)
				return result;

			// The next poll pulls the failed objects by name, so it need not read further back for them.
			if (result is Constants.ERRORCODE_OK or Constants.ERRORCODE_INCOMPLETE)
				previousPollStart = pollStart;
			await Task.Delay(TimeSpan.FromSeconds(arguments.PollFrequency), cancellationToken);
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}
		return Constants.ERRORCODE_OK;
	}

}
