// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Covers who ends the connections to Notion. A gateway ends the clients it owns, as the one of each poll of a sync does, and leaves a
/// client it was merely given to its creator.
/// </summary>
[TestFixture]
[Category("Unit")]
public class NotionClientLifetimeTests {
	private const string PageID = "11111111-1111-4111-8111-111111111111";

	/// <summary>Checks that a gateway which owns its client keeps the connection for the pull and closes it when disposed.</summary>
	/// <param name="status">What the server answers with.</param>
	[TestCase(200)]
	[TestCase(400)]
	public async Task AGatewayClosesTheConnectionOfAClientItOwns(int status) {
		// A server that answers one request and then keeps the connection open.
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
		var endpoint = (IPEndPoint)listener.LocalEndpoint;
		var connectionClosed = ObserveConnection();

		// One request through a gateway that owns its client.
		var client = new V1.NotionClient(new V1.NotionClientOptions { AuthToken = "synthetic-key", BaseUrl = $"http://127.0.0.1:{endpoint.Port}/" });
		using (var gateway = new NotionGateway(client, ownsClients: true)) {
			if (status == 200)
				Assert.That((await gateway.Pages.FetchPageAsync(PageID, deadline.Token)).Id, Is.EqualTo(PageID));
			else
				Assert.That(async () => await gateway.Pages.FetchPageAsync(PageID, deadline.Token), Throws.InstanceOf<V1.NotionApiException>());
			Assert.That(connectionClosed.IsCompleted, Is.False, "The connection serves the next request of the pull.");
		}

		// The server left the socket open, so its end can only come from the client.
		Assert.That(await connectionClosed, Is.True, "A disposed gateway must not retain the keep-alive connection.");

		// Answers the request and tells whether the client then closed the connection.
		async Task<bool> ObserveConnection() {
			using var connection = await listener.AcceptTcpClientAsync(deadline.Token);
			using var stream = connection.GetStream();
			var buffer = new byte[4096];
			var headers = new StringBuilder();
			while (!headers.ToString().Contains("\r\n\r\n", StringComparison.Ordinal)) {
				var count = await stream.ReadAsync(buffer, deadline.Token);
				Assert.That(count, Is.GreaterThan(0));
				headers.Append(Encoding.ASCII.GetString(buffer, 0, count));
			}
			var body = status == 200
				? $"{{\"object\":\"page\",\"id\":\"{PageID}\"}}"
				: "{\"object\":\"error\",\"code\":\"validation_error\",\"message\":\"test\"}";
			var response = $"HTTP/1.1 {status} Test\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: keep-alive\r\n\r\n{body}";
			await stream.WriteAsync(Encoding.UTF8.GetBytes(response), deadline.Token);
			return await stream.ReadAsync(buffer, deadline.Token) == 0;
		}
	}

	/// <summary>Checks that a gateway leaves a client it was merely given to its creator.</summary>
	[Test]
	public async Task AGatewayLeavesAClientItDoesNotOwnOpen() {
		// A client that tells when its handler is disposed.
		var handler = new TrackingHandler();
		using var client = new HandlerClient(handler);
		using (var gateway = new NotionGateway(client))
			await gateway.Pages.FetchPageAsync(PageID);

		// The client answers after the gateway is gone, and its connection ends with its creator.
		Assert.That(handler.Disposed, Is.False);
		Assert.That((await client.Pages.RetrieveAsync(PageID)).Id, Is.EqualTo(PageID));
		client.Dispose();
		Assert.That(handler.Disposed, Is.True);
	}

	/// <summary>Checks that the client of the private API ends with a gateway that owns its clients, and outlives one that does not.</summary>
	/// <param name="ownsClients">Whether the gateway owns its clients.</param>
	[TestCase(true)]
	[TestCase(false)]
	public void AGatewayEndsThePrivateClientOnlyWhenItOwnsIt(bool ownsClients) {
		// Both clients are fixtures, of which the private one tells when it is disposed.
		var privateClient = new PrivateNotionFixture();
		using (new NotionGateway(new NotionWorkspaceFixture().CreateClient(), privateClient, ownsClients: ownsClients))
			Assert.That(privateClient.Disposed, Is.False);
		Assert.That(privateClient.Disposed, Is.EqualTo(ownsClients));
	}

	#region Inner Types

	/// <summary>The client of the official API with the network replaced by a handler.</summary>
	private sealed class HandlerClient : V1.NotionClient {
		private readonly HttpMessageHandler _handler;

		/// <summary>Creates the client.</summary>
		/// <param name="handler">Answers the requests.</param>
		public HandlerClient(HttpMessageHandler handler)
			: base(new V1.NotionClientOptions { AuthToken = "synthetic-key", BaseUrl = "http://example.invalid/" }) {
			_handler = handler;
		}

		/// <inheritdoc />
		protected override HttpMessageHandler CreateHttpMessageHandler()
			=> _handler;
	}

	/// <summary>Answers every request with the page and tells when it is disposed.</summary>
	private sealed class TrackingHandler : HttpMessageHandler {

		/// <summary>Whether the handler was disposed.</summary>
		public bool Disposed { get; private set; }

		/// <inheritdoc />
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{{\"object\":\"page\",\"id\":\"{PageID}\"}}") });

		/// <inheritdoc />
		protected override void Dispose(bool disposing) {
			Disposed = true;
			base.Dispose(disposing);
		}
	}

	#endregion
}
