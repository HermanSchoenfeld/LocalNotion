// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

namespace LocalNotion.Core;

/// <summary>
/// Everything Local Notion reads from Notion, as the object model of this library. Pages, data sources, databases and views are read
/// through Notion's official API and gain what only its private API knows when the gateway has one. <see cref="Changes"/> tells a pull which
/// objects changed since the last one. Code above the gateway names neither API.
/// </summary>
/// <remarks>
/// Writing to Notion, which only the CMS commands do, goes through the official API's client directly. Dispose the gateway when done
/// with it. It ends the clients it was told to own and leaves any other to its owner.
/// </remarks>
public interface INotionGateway : IDisposable {

	/// <summary>Reads pages, blocks and the content of a page.</summary>
	INotionPageFetcher Pages { get; }

	/// <summary>Reads data sources and their rows.</summary>
	INotionDataSourceFetcher DataSources { get; }

	/// <summary>Reads databases.</summary>
	INotionDatabaseFetcher Databases { get; }

	/// <summary>Reads the views of databases and the pages each view shows.</summary>
	INotionViewFetcher Views { get; }

	/// <summary>Tells what an ID names and lists what the integration can see.</summary>
	INotionWorkspaceFetcher Workspace { get; }

	/// <summary>Finds what changed in Notion since a pull.</summary>
	INotionChangeFinder Changes { get; }

	/// <summary>Whether the gateway reads the private API as well, which needs the <c>token_v2</c> cookie of a signed-in user.</summary>
	bool UsesPrivateApi { get; }
}
