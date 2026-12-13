// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Net.Http;
using Sphere10.Framework;
using Sphere10.Framework.Application;

namespace LocalNotion.Core;

/// <summary>
/// Repeats the requests of a pull that Notion refused, failed or did not answer, four times at most and each time after a longer delay.
/// A rate-limited request was not processed, so it is always repeated. Otherwise only a read is, because a write whose answer was lost
/// may have been processed.
/// </summary>
/// <remarks>Adapted from the retry that Urs Hanselmann wrote for the komastudios fork of Local Notion.</remarks>
public class NotionRetryPolicy : RestRetryPolicy {

	private const int Retries = 4;

	private readonly ILogger _logger;

	/// <summary>Creates a policy that reports each repetition as a warning.</summary>
	/// <param name="logger">The logger to report to.</param>
	public NotionRetryPolicy(ILogger logger = null)
		: base(Retries) {
		_logger = logger ?? new NoOpLogger();
	}

	/// <inheritdoc />
	public override TimeSpan GetDelay(HttpRequestMessage request, HttpResponseMessage response, int attempt)
		=> Report($"HTTP {(int)response.StatusCode}", request, attempt, base.GetDelay(request, response, attempt));

	/// <inheritdoc />
	public override TimeSpan GetDelay(HttpRequestMessage request, Exception error, int attempt)
		=> Report(error is TimeoutException ? "no answer in time" : error.Message, request, attempt, base.GetDelay(request, error, attempt));

	/// <summary>
	/// Whether the request reads, which is what makes it safe to send twice. Notion's search and data source queries are posts that read,
	/// and so is every call that Local Notion makes to the private API.
	/// </summary>
	/// <param name="request">The request.</param>
	protected override bool IsIdempotent(HttpRequestMessage request) {
		// A request without an address is judged by its method alone.
		var path = request.RequestUri?.AbsolutePath ?? string.Empty;
		if (request.Method == HttpMethod.Get)
			return true;
		return request.Method == HttpMethod.Post &&
			(path.EndsWith("/search", StringComparison.Ordinal) || path.EndsWith("/query", StringComparison.Ordinal) || path.Contains("/api/v3/", StringComparison.Ordinal));
	}

	/// <summary>Reports a repetition and returns its delay.</summary>
	/// <param name="reason">Why the request is repeated.</param>
	/// <param name="request">The request.</param>
	/// <param name="attempt">The attempt that failed, from zero.</param>
	/// <param name="delay">The delay.</param>
	private TimeSpan Report(string reason, HttpRequestMessage request, int attempt, TimeSpan delay) {
		// The path names the object, and the query and headers stay out of the log.
		var subject = $"{request?.Method} {request?.RequestUri?.AbsolutePath}";
		_logger.Warning($"Notion: {subject}: {reason}. Trying again in {delay.TotalSeconds:0.#} s ({attempt + 1} of {MaxRetries}).");
		return delay;
	}
}
