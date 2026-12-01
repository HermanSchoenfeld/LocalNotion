// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Net.Http;
using Notion.Client;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>
/// Repeats the requests of a pull that Notion refused, failed or did not answer, four times at most and each time after a longer delay.
/// A rate-limited request was not processed, so it is always repeated. Otherwise only a read is, because a write whose answer was lost
/// may have been processed.
/// </summary>
/// <remarks>Adapted from the retry that Urs Hanselmann wrote for the komastudios fork of Local Notion.</remarks>
public class NotionRetryPolicy : DefaultRetryPolicy {

	private const int Retries = 4;

	private static readonly TimeSpan _maxServerDelay = TimeSpan.FromSeconds(60);

	private readonly ILogger _logger;

	/// <summary>Creates a policy that reports each repetition as a warning.</summary>
	/// <param name="logger">The logger to report to.</param>
	public NotionRetryPolicy(ILogger logger = null)
		: base(Retries) {
		_logger = logger ?? new NoOpLogger();
	}

	/// <inheritdoc />
	public override bool ShouldRetry(HttpResponseMessage response, HttpMethod method, int attempt)
		=> attempt < MaxRetries && (int)response.StatusCode switch {
			429 => CanRepeat(response.RequestMessage),
			500 or 502 or 503 or 504 => CanRepeat(response.RequestMessage) && IsRead(response.RequestMessage),
			_ => false
		};

	/// <inheritdoc />
	public override bool ShouldRetry(Exception error, HttpRequestMessage request, int attempt)
		=> attempt < MaxRetries && CanRepeat(request) && IsRead(request);

	/// <inheritdoc />
	public override TimeSpan GetDelay(HttpResponseMessage response, int attempt)
		=> Report($"HTTP {(int)response.StatusCode}", response.RequestMessage, attempt, GetServerDelay(response) ?? GetBackoff(attempt));

	/// <inheritdoc />
	public override TimeSpan GetDelay(Exception error, HttpRequestMessage request, int attempt)
		=> Report(error is TimeoutException ? "no answer in time" : error.Message, request, attempt, GetBackoff(attempt));

	/// <summary>Whether the request can be sent again. An upload's content is read once and cannot.</summary>
	/// <param name="request">The request.</param>
	private static bool CanRepeat(HttpRequestMessage request)
		=> request?.Content is null or StringContent;

	/// <summary>Whether the request reads. Notion's search and data source queries are posts that read.</summary>
	/// <param name="request">The request.</param>
	private static bool IsRead(HttpRequestMessage request) {
		// A request whose path is unknown is judged by its method alone.
		if (request == null)
			return false;
		var path = request.RequestUri?.AbsolutePath ?? string.Empty;
		return request.Method == HttpMethod.Get ||
			request.Method == HttpMethod.Post && (path.EndsWith("/search", StringComparison.Ordinal) || path.EndsWith("/query", StringComparison.Ordinal));
	}

	/// <summary>The delay that Notion asks for, a minute at most, or null when it asks for none.</summary>
	/// <param name="response">The response.</param>
	private static TimeSpan? GetServerDelay(HttpResponseMessage response) {
		// The header holds a number of seconds or a point in time.
		var header = response.Headers.RetryAfter;
		var delay = header?.Delta ?? header?.Date - DateTimeOffset.UtcNow;
		return delay is not { } wait || wait < TimeSpan.Zero
			? null
			: wait > _maxServerDelay ? _maxServerDelay : wait;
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
