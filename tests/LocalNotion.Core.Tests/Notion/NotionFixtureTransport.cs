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
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>
/// A Notion that a fixture holds in memory. A fixture derives from it and answers the requests it expects with objects of Local
/// Notion's model, or with JSON. Its clients are the real client of the official API over an HTTP handler that asks the fixture, so
/// each request is written and each answer is read as JSON, as with Notion itself.
/// </summary>
/// <remarks>A request the fixture does not answer fails, so that a test notices a request it did not expect.</remarks>
public abstract class NotionFixtureTransport {

	/// <summary>Creates a client of the official API whose requests this fixture answers.</summary>
	public V1.INotionClient CreateClient()
		=> new FixtureClient(this);

	/// <summary>Creates a gateway that reads Notion from this fixture, by the official API alone.</summary>
	public INotionGateway CreateGateway()
		=> new NotionGateway(CreateClient());

	/// <summary>Answers a GET request. Fails unless the fixture expects one.</summary>
	/// <param name="uri">The path of the address, such as <c>/v1/pages/{id}</c>.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	protected virtual Task<object> AnswerGetAsync(string uri, CancellationToken cancellationToken)
		=> throw new InvalidOperationException("No GET expected: " + uri);

	/// <summary>Answers a GET request whose address has a query. Unless a fixture reads the query, the request is answered by its path alone.</summary>
	/// <param name="uri">The path of the address, such as <c>/v1/views</c>.</param>
	/// <param name="query">The values of the query, by name.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	protected virtual Task<object> AnswerGetAsync(string uri, IReadOnlyDictionary<string, string> query, CancellationToken cancellationToken)
		=> AnswerGetAsync(uri, cancellationToken);

	/// <summary>Answers a DELETE request. Fails unless the fixture expects one.</summary>
	/// <param name="uri">The path of the address, such as <c>/v1/blocks/{id}</c>.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	protected virtual Task<object> AnswerDeleteAsync(string uri, CancellationToken cancellationToken)
		=> throw new InvalidOperationException("No DELETE expected: " + uri);

	/// <summary>Answers a POST request. Fails unless the fixture expects one.</summary>
	/// <param name="uri">The path of the address, such as <c>/v1/search</c>.</param>
	/// <param name="body">The body the client sent, or null when it sent none.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	protected virtual Task<object> AnswerPostAsync(string uri, JObject body, CancellationToken cancellationToken)
		=> throw new InvalidOperationException("No POST expected: " + uri);

	/// <summary>Answers a PATCH request. Fails unless the fixture expects one.</summary>
	/// <param name="uri">The path of the address, such as <c>/v1/pages/{id}</c>.</param>
	/// <param name="body">The body the client sent, or null when it sent none.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	protected virtual Task<object> AnswerPatchAsync(string uri, JObject body, CancellationToken cancellationToken)
		=> throw new InvalidOperationException("No PATCH expected: " + uri);

	/// <summary>An answer that is ready.</summary>
	/// <param name="value">What Notion returns, as an object of the model or as JSON.</param>
	protected static Task<object> Answer(object value)
		=> Task.FromResult(value);

	/// <summary>The client of the official API with the network replaced by a fixture.</summary>
	private sealed class FixtureClient : V1.NotionClient {
		private readonly NotionFixtureTransport _fixture;

		/// <summary>Creates a client whose requests a fixture answers.</summary>
		/// <param name="fixture">The fixture that answers.</param>
		public FixtureClient(NotionFixtureTransport fixture)
			: base(new V1.NotionClientOptions { AuthToken = "synthetic-fixture-key", BaseUrl = "https://notion.fixture/" })
			=> _fixture = fixture;

		/// <inheritdoc />
		protected override HttpMessageHandler CreateHttpMessageHandler()
			=> new FixtureHandler(_fixture);
	}

	/// <summary>Answers each HTTP request from a fixture instead of sending it.</summary>
	private sealed class FixtureHandler : HttpMessageHandler {
		private readonly NotionFixtureTransport _fixture;

		/// <summary>Creates the handler.</summary>
		/// <param name="fixture">The fixture that answers.</param>
		public FixtureHandler(NotionFixtureTransport fixture)
			=> _fixture = fixture;

		/// <inheritdoc />
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			// The fixture sees the path and the body, as it would of a request that reached Notion.
			var uri = request.RequestUri.AbsolutePath;
			var sent = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
			var body = string.IsNullOrWhiteSpace(sent) ? null : JObject.Parse(sent);
			var answer = request.Method.Method switch {
				"GET" => await _fixture.AnswerGetAsync(uri, ReadQuery(request.RequestUri), cancellationToken),
				"DELETE" => await _fixture.AnswerDeleteAsync(uri, cancellationToken),
				"POST" => await _fixture.AnswerPostAsync(uri, body, cancellationToken),
				"PATCH" => await _fixture.AnswerPatchAsync(uri, body, cancellationToken),
				_ => throw new InvalidOperationException($"No {request.Method.Method} expected: {uri}")
			};

			// The model and the client library read the same JSON, so an answer of the one reaches the other through it.
			var json = answer switch {
				null => "null",
				string text => text,
				JToken token => token.ToString(Formatting.None),
				_ => JsonConvert.SerializeObject(answer, new JsonSerializerSettings())
			};
			return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json"), RequestMessage = request };
		}

		// The values of an address's query, by name.
		private static IReadOnlyDictionary<string, string> ReadQuery(Uri address)
			=> address.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
				.Select(pair => pair.Split('=', 2))
				.ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : string.Empty);
	}
}
