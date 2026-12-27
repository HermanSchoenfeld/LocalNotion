// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using V3 = Sphere10.Framework.Web.Notion.V3;

namespace LocalNotion.Core;

/// <summary>
/// The private API as the gateway uses it. Notion changes that API without notice and its token expires, so every call may fail. A
/// failed call is logged as a warning and answered with null, and after <see cref="FailureLimit"/> failures in a row the private API is
/// left alone for the rest of the run. A pull then goes on with what the official API tells.
/// </summary>
internal class V3Session {

	/// <summary>How many calls may fail one after another before the private API is left alone.</summary>
	public const int FailureLimit = 3;

	private readonly V3.INotionClient _client;
	private readonly ILogger _logger;
	private readonly Synchronized<int> _failures = new(0);

	/// <summary>Creates the session.</summary>
	/// <param name="client">The client of the private API.</param>
	/// <param name="logger">Receives the failures.</param>
	public V3Session(V3.INotionClient client, ILogger logger) {
		Guard.ArgumentNotNull(client, nameof(client));
		Guard.ArgumentNotNull(logger, nameof(logger));
		_client = client;
		_logger = logger;
	}

	/// <summary>Whether the private API is still asked.</summary>
	public bool Available => _failures.Value < FailureLimit;

	/// <summary>Calls the private API, and answers null when it is left alone or the call fails.</summary>
	/// <typeparam name="T">What the call returns.</typeparam>
	/// <param name="purpose">What the call is for, as the end of the sentence "Notion's private API failed while ...".</param>
	/// <param name="call">The call.</param>
	/// <param name="cancellationToken">The token of the caller, whose cancellation is not a failure.</param>
	public async Task<T> TryAsync<T>(string purpose, Func<V3.INotionClient, Task<T>> call, CancellationToken cancellationToken)
		where T : class {
		// A private API that kept failing is not asked again.
		if (!Available)
			return null;

		// A call that succeeds forgives the failures before it.
		try {
			var result = await call(_client);
			_failures.Value = 0;
			return result;
		} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
			throw;
		} catch (Exception error) {
			int failures;
			using (_failures.EnterWriteScope())
				failures = ++_failures.Value;
			_logger.Warning($"Notion's private API failed while {purpose}: {error.Message}");
			if (failures == FailureLimit)
				_logger.Warning("Notion's private API is left alone for the rest of this run. Check the token_v2 in your user secrets if this persists.");
			return null;
		}
	}
}
