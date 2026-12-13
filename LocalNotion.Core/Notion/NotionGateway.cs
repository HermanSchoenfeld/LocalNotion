// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Sphere10.Framework.Web.Notion;
using V1 = Sphere10.Framework.Web.Notion.V1;
using V3 = Sphere10.Framework.Web.Notion.V3;

namespace LocalNotion.Core;

/// <summary>
/// The gateway to Notion. It reads through a client of the official API, which every repository has a token for. Given a client of the
/// private API as well, a page's content also tells how Notion presents each block, a view also tells how its author arranged it, and
/// <see cref="Changes"/> also asks Notion for the current version of every held object, which finds an edit that the official search
/// has not indexed yet and an edit of a view, which that search never finds.
/// </summary>
/// <remarks>
/// The private API is not a contract and its token expires, so nothing depends on it: when it fails, the failure is logged and the pull
/// goes on with what the official API tells.
/// </remarks>
public class NotionGateway : INotionGateway {
	private readonly IDisposable[] _ownedClients;

	/// <summary>Creates the gateway.</summary>
	/// <param name="officialClient">The client of the official API, signed with the token of the integration.</param>
	/// <param name="privateClient">The client of the private API, signed with the <c>token_v2</c> cookie of a user, or null to read the official API alone.</param>
	/// <param name="logger">Receives what the gateway reports, such as a failure of the private API, or null for no logging.</param>
	/// <param name="ownsClients">Whether disposing the gateway disposes the clients. Otherwise they stay their creator's.</param>
	public NotionGateway(V1.INotionClient officialClient, V3.INotionClient privateClient = null, ILogger logger = null, bool ownsClients = false) {
		// The official API reads everything.
		Guard.ArgumentNotNull(officialClient, nameof(officialClient));
		logger ??= new NoOpLogger();
		INotionPageFetcher pages = new V1PageFetcher(officialClient);
		INotionViewFetcher views = new V1ViewFetcher(officialClient);
		INotionChangeFinder changes = new V1ChangeFinder(officialClient, logger);
		DataSources = new V1DataSourceFetcher(officialClient);
		Databases = new V1DatabaseFetcher(officialClient);
		Workspace = new V1WorkspaceFetcher(officialClient);

		// The private API adds to what the official one read.
		if (privateClient != null) {
			var session = new V3Session(privateClient, logger);
			pages = new V3PageFetcher(pages, session);
			views = new V3ViewFetcher(views, session);
			changes = new V3ChangeFinder(changes, session, pages, Databases, DataSources, views, Workspace, logger);
			UsesPrivateApi = true;
		}
		Pages = pages;
		Views = views;
		Changes = changes;
		_ownedClients = ownsClients ? new IDisposable[] { officialClient, privateClient }.Where(client => client != null).ToArray() : [];
	}

	/// <summary>Creates the gateway over the clients of both APIs.</summary>
	/// <param name="api">The clients of Notion's APIs. The private one is read only when it is signed with the cookie of a user.</param>
	/// <param name="logger">Receives what the gateway reports, such as a failure of the private API, or null for no logging.</param>
	/// <param name="ownsApi">Whether disposing the gateway disposes the clients. Otherwise they stay their creator's.</param>
	public NotionGateway(INotionApi api, ILogger logger = null, bool ownsApi = false)
		: this((api ?? throw new ArgumentNullException(nameof(api))).V1, api.HasPrivateSession ? api.V3 : null, logger) {
		// The clients end through the object that made them.
		if (ownsApi)
			_ownedClients = [api];
	}

	/// <inheritdoc />
	public INotionPageFetcher Pages { get; }

	/// <inheritdoc />
	public INotionDataSourceFetcher DataSources { get; }

	/// <inheritdoc />
	public INotionDatabaseFetcher Databases { get; }

	/// <inheritdoc />
	public INotionViewFetcher Views { get; }

	/// <inheritdoc />
	public INotionWorkspaceFetcher Workspace { get; }

	/// <inheritdoc />
	public INotionChangeFinder Changes { get; }

	/// <inheritdoc />
	public bool UsesPrivateApi { get; }

	/// <inheritdoc />
	public void Dispose() {
		foreach (var client in _ownedClients)
			client.Dispose();
	}
}
