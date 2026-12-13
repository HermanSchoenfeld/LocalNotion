// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using LocalNotion.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework;
using Sphere10.Framework.Application;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>Verifies which requests a pull repeats, how long it waits, and how a request that is never answered ends.</summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.Children)]
public class NotionClientRetryTests {

	/// <summary>Checks that a read is repeated until Notion answers it.</summary>
	/// <param name="failure">What happens to the first two attempts.</param>
	[Test]
	public async Task AReadIsRepeatedUntilItIsAnswered([Values] Failure failure) {
		// Two failures and then an answer.
		var transport = new ScriptedTransport(failure, failure);
		var answer = await transport.CreateClient(new ImmediateRetryPolicy()).GetAsync<JObject>("v1/pages/1");
		Assert.That((string)answer["object"], Is.EqualTo("page"));
		Assert.That(transport.Attempts, Is.EqualTo(3));
	}

	/// <summary>Checks that a write is only repeated when Notion refused it without processing it.</summary>
	/// <param name="failure">What happens to the first attempt.</param>
	/// <param name="repeated">Whether it is repeated.</param>
	[TestCase(Failure.RateLimited, true)]
	[TestCase(Failure.BadGateway, false)]
	[TestCase(Failure.Unavailable, false)]
	[TestCase(Failure.NetworkError, false)]
	[TestCase(Failure.Timeout, false)]
	public async Task AWriteIsOnlyRepeatedWhenItWasNotProcessed(Failure failure, bool repeated) {
		// Creating a database twice would leave two of them in the workspace.
		var transport = new ScriptedTransport(failure);
		var client = transport.CreateClient(new ImmediateRetryPolicy());
		if (repeated)
			await client.PostAsync<JObject>("v1/databases", new { title = "New" });
		else
			await Assert.ThatAsync(async () => await client.PostAsync<JObject>("v1/databases", new { title = "New" }), Throws.Exception);
		Assert.That(transport.Attempts, Is.EqualTo(repeated ? 2 : 1));
	}

	/// <summary>Checks that the posts with which Notion reads are repeated like other reads, with their body.</summary>
	/// <param name="path">The path posted to.</param>
	[TestCase("v1/search")]
	[TestCase("v1/data_sources/2c488c62-d537-4b8f-898d-d6484f9476b9/query")]
	public async Task APostThatReadsIsRepeatedWithItsBody(string path) {
		// Each attempt has a request of its own.
		var transport = new ScriptedTransport(Failure.BadGateway, Failure.Timeout);
		await transport.CreateClient(new ImmediateRetryPolicy()).PostAsync<JObject>(path, new { query = "text" });
		Assert.That(transport.Bodies, Is.EqualTo(Enumerable.Repeat("{\"query\":\"text\"}", 3)));
	}

	/// <summary>Checks that a pull gives up after the last attempt, with what the last attempt ended with.</summary>
	/// <param name="failure">What happens to every attempt.</param>
	/// <param name="error">The type of the error.</param>
	[TestCase(Failure.RateLimited, typeof(V1.NotionApiRateLimitException))]
	[TestCase(Failure.BadGateway, typeof(V1.NotionApiException))]
	[TestCase(Failure.NetworkError, typeof(HttpRequestException))]
	[TestCase(Failure.Timeout, typeof(TimeoutException))]
	public async Task APullGivesUpAfterTheLastAttempt(Failure failure, Type error) {
		// Four repetitions follow the first attempt.
		var transport = new ScriptedTransport(Enumerable.Repeat(failure, 10).ToArray());
		await Assert.ThatAsync(async () => await transport.CreateClient(new ImmediateRetryPolicy()).GetAsync<JObject>("v1/pages/1"), Throws.TypeOf(error));
		Assert.That(transport.Attempts, Is.EqualTo(5));
	}

	/// <summary>Checks that what Notion rejects is not asked for again.</summary>
	/// <param name="status">The status Notion answers with.</param>
	[TestCase(400)]
	[TestCase(401)]
	[TestCase(403)]
	[TestCase(404)]
	[TestCase(409)]
	[TestCase(501)]
	public void ARejectedRequestIsNotRepeated(int status) {
		// The policy is asked with the request and what Notion answered to it.
		using var response = CreateResponse(HttpMethod.Get, "/v1/pages/1", status);
		Assert.That(new NotionRetryPolicy().ShouldRetry(response.RequestMessage, response, 0), Is.False);
	}

	/// <summary>Checks that an upload is never repeated, because its content is gone after the first attempt.</summary>
	[Test]
	public void AnUploadIsNotRepeated() {
		// Not even when Notion refused it without processing it.
		using var response = CreateResponse(HttpMethod.Post, "/v1/file_uploads/1/send", 429);
		response.RequestMessage.Content = new MultipartFormDataContent();
		Assert.That(new NotionRetryPolicy().ShouldRetry(response.RequestMessage, response, 0), Is.False);
	}

	/// <summary>Checks that a pull waits as long as Notion asks for, and a minute at most.</summary>
	/// <param name="requested">The seconds that Notion asks for.</param>
	/// <param name="expected">The seconds waited.</param>
	[TestCase(7, 7)]
	[TestCase(60, 60)]
	[TestCase(3600, 60)]
	public void APullWaitsAsLongAsNotionAsksFor(int requested, int expected) {
		// The header as a number of seconds.
		using var response = CreateResponse(HttpMethod.Get, "/v1/pages/1", 429);
		response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(requested));
		Assert.That(new NotionRetryPolicy().GetDelay(response.RequestMessage, response, 0), Is.EqualTo(TimeSpan.FromSeconds(expected)));

		// The header as a point in time.
		response.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddSeconds(requested));
		Assert.That(new NotionRetryPolicy().GetDelay(response.RequestMessage, response, 0).TotalSeconds, Is.EqualTo(expected).Within(2));
	}

	/// <summary>Checks that the delay doubles from a second, plus up to a second, when Notion asks for none.</summary>
	/// <param name="attempt">The attempt that failed.</param>
	/// <param name="seconds">The least number of seconds waited.</param>
	[TestCase(0, 1)]
	[TestCase(1, 2)]
	[TestCase(2, 4)]
	[TestCase(3, 8)]
	public void TheDelayDoublesWhenNotionAsksForNone(int attempt, int seconds) {
		// A response without the header, and no response.
		using var response = CreateResponse(HttpMethod.Get, "/v1/pages/1", 503);
		var policy = new NotionRetryPolicy();
		Assert.That(policy.GetDelay(response.RequestMessage, response, attempt).TotalSeconds, Is.InRange(seconds, seconds + 1));
		Assert.That(policy.GetDelay(response.RequestMessage, new TimeoutException(), attempt).TotalSeconds, Is.InRange(seconds, seconds + 1));
	}

	/// <summary>Checks that a repetition is reported by its path, without the query.</summary>
	[Test]
	public void ARepetitionIsReportedByItsPath() {
		// A pull that waits for Notion looks stuck otherwise.
		var logger = new RecordingLogger();
		using var response = CreateResponse(HttpMethod.Get, "/v1/blocks/1/children?start_cursor=private", 502);
		new NotionRetryPolicy(logger).GetDelay(response.RequestMessage, response, 1);
		Assert.That(logger.Warnings.Single(), Does.Contain("GET /v1/blocks/1/children: HTTP 502").And.Contain("(2 of 4)").And.Not.Contain("private"));
	}

	/// <summary>Checks that a request which outlives its timeout fails, and is not taken for a cancellation.</summary>
	[Test]
	public async Task ARequestThatIsNotAnsweredFailsAsATimeout() {
		// Without a policy, as a request of cms --add is sent.
		var transport = new ScriptedTransport(Failure.Timeout);
		await Assert.ThatAsync(
			async () => await transport.CreateClient(null).GetAsync<JObject>("v1/pages/1"),
			Throws.TypeOf<TimeoutException>().With.Message.Contains("/v1/pages/1")
		);
		Assert.That(transport.Attempts, Is.EqualTo(1));
	}

	/// <summary>Checks that every call of the private API is repeated like a read, because Local Notion only reads through it.</summary>
	/// <param name="failure">What happens to the first attempt.</param>
	[TestCase(Failure.BadGateway)]
	[TestCase(Failure.NetworkError)]
	[TestCase(Failure.Timeout)]
	public async Task ACallOfThePrivateApiIsRepeated(Failure failure) {
		// The private API reads with posts.
		var transport = new ScriptedTransport(failure);
		await transport.CreateClient(new ImmediateRetryPolicy()).PostAsync<JObject>("api/v3/syncRecordValuesMain", new { requests = Array.Empty<object>() });
		Assert.That(transport.Attempts, Is.EqualTo(2));
	}

	/// <summary>Checks that cancelling ends the request at once, whether it waits for an answer or for its next attempt.</summary>
	/// <param name="failure">What the request waits after or for.</param>
	[TestCase(Failure.Timeout)]
	[TestCase(Failure.BadGateway)]
	public async Task CancellingEndsTheRequest(Failure failure) {
		// The timeout is long and so is the delay, so only the cancellation can end it. The caller gives up once the first attempt
		// has arrived, however long the machine took to send it.
		using var cancellation = new CancellationTokenSource();
		var transport = new ScriptedTransport(failure, failure) { AttemptReceived = () => cancellation.CancelAfter(TimeSpan.FromMilliseconds(20)) };
		var client = transport.CreateClient(new NotionRetryPolicy(), TimeSpan.FromMinutes(5));
		await Assert.ThatAsync(
			async () => await client.GetAsync<JObject>("v1/pages/1", cancellationToken: cancellation.Token),
			Throws.InstanceOf<OperationCanceledException>()
		);
		Assert.That(transport.Attempts, Is.EqualTo(1));
	}

	/// <summary>Creates a response to a request.</summary>
	/// <param name="method">The request's method.</param>
	/// <param name="path">The request's path.</param>
	/// <param name="status">The response's status.</param>
	private static HttpResponseMessage CreateResponse(HttpMethod method, string path, int status)
		=> new((HttpStatusCode)status) { RequestMessage = new HttpRequestMessage(method, "https://api.notion.com" + path) };

	#region Inner Types

	/// <summary>What can happen to a request.</summary>
	public enum Failure {

		/// <summary>Notion refuses it because there were too many, without saying how long to wait.</summary>
		RateLimited,

		/// <summary>Notion fails.</summary>
		ServerError,

		/// <summary>Something before Notion gets no answer from it.</summary>
		BadGateway,

		/// <summary>Notion is not available.</summary>
		Unavailable,

		/// <summary>The connection fails.</summary>
		NetworkError,

		/// <summary>Nothing is answered.</summary>
		Timeout
	}

	/// <summary>The policy of a pull without its delays.</summary>
	private sealed class ImmediateRetryPolicy : NotionRetryPolicy {

		/// <inheritdoc />
		public override TimeSpan GetDelay(HttpRequestMessage request, HttpResponseMessage response, int attempt) => TimeSpan.Zero;

		/// <inheritdoc />
		public override TimeSpan GetDelay(HttpRequestMessage request, Exception error, int attempt) => TimeSpan.Zero;
	}

	/// <summary>The client of the official API with the network replaced by a handler.</summary>
	private sealed class ScriptedClient : V1.NotionClient {

		private readonly HttpMessageHandler _handler;

		/// <summary>Creates the client.</summary>
		/// <param name="handler">Answers the requests.</param>
		/// <param name="options">The address, retry policy and time limit.</param>
		public ScriptedClient(HttpMessageHandler handler, V1.NotionClientOptions options)
			: base(options) {
			_handler = handler;
		}

		/// <inheritdoc />
		protected override HttpMessageHandler CreateHttpMessageHandler()
			=> _handler;
	}

	/// <summary>Fails the first requests as it is told, and answers the rest.</summary>
	private sealed class ScriptedTransport : HttpMessageHandler {

		private readonly Queue<Failure> _failures;

		private readonly List<string> _bodies = new();

		/// <summary>Creates a transport.</summary>
		/// <param name="failures">What happens to the first requests.</param>
		public ScriptedTransport(params Failure[] failures) {
			_failures = new Queue<Failure>(failures);
		}

		/// <summary>The number of requests received.</summary>
		public int Attempts { get; private set; }

		/// <summary>The bodies of the requests received.</summary>
		public string[] Bodies => _bodies.ToArray();

		/// <summary>Called when a request arrives, before it is answered or left unanswered.</summary>
		public Action AttemptReceived { get; init; }

		/// <summary>Creates a client that sends its requests here.</summary>
		/// <param name="policy">The client's retry policy.</param>
		/// <param name="timeout">
		/// The time a request may take. When not given it is a quarter of a second, which an answered request stays well within on
		/// a busy machine and an unanswered one reaches soon.
		/// </param>
		public V1.NotionClient CreateClient(IRestRetryPolicy policy, TimeSpan? timeout = null)
			=> new ScriptedClient(this, new V1.NotionClientOptions {
				AuthToken = "synthetic-key",
				BaseUrl = "http://example.invalid/",
				RetryPolicy = policy,
				RequestTimeout = timeout ?? TimeSpan.FromMilliseconds(250)
			});

		/// <inheritdoc />
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			// The content is gone once the request is.
			Attempts++;
			AttemptReceived?.Invoke();
			if (request.Content != null)
				_bodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
			if (!_failures.TryDequeue(out var failure))
				return Answer(HttpStatusCode.OK, "{\"object\":\"page\"}");

			// A request that is not answered ends when its timeout cancels it.
			if (failure == Failure.Timeout)
				await Task.Delay(Timeout.Infinite, cancellationToken);
			return failure switch {
				Failure.RateLimited => Answer(HttpStatusCode.TooManyRequests, "{\"object\":\"error\",\"code\":\"rate_limited\",\"message\":\"slow down\"}"),
				Failure.ServerError => Answer(HttpStatusCode.InternalServerError, string.Empty),
				Failure.BadGateway => Answer(HttpStatusCode.BadGateway, "<html>Bad gateway</html>"),
				Failure.Unavailable => Answer(HttpStatusCode.ServiceUnavailable, string.Empty),
				_ => throw new HttpRequestException("The connection was reset.")
			};

			// HttpClient sets the request of a response only when its own handler creates it.
			HttpResponseMessage Answer(HttpStatusCode status, string body)
				=> new(status) { Content = new StringContent(body), RequestMessage = request };
		}
	}

	/// <summary>Keeps the warnings it is given.</summary>
	private sealed class RecordingLogger : LoggerBase {

		private readonly List<string> _warnings = new();

		/// <summary>The warnings received.</summary>
		public string[] Warnings => _warnings.ToArray();

		/// <inheritdoc />
		protected override void Log(LogLevel logLevel, string message) {
			// Nothing else is expected, and nothing else is kept.
			if (logLevel == LogLevel.Warning)
				_warnings.Add(message);
		}
	}

	#endregion
}
