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
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Sphere10.Framework;
using V3 = Sphere10.Framework.Web.Notion.V3;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Notion's private API as a fixture holds it: the records of blocks, collections and views by their ID. It answers the calls a pull
/// makes, the records of named objects, blocks or views and the records of a page, and keeps what was asked for. Any other call fails.
/// </summary>
public sealed class PrivateNotionFixture : V3.INotionClient {
	private readonly List<string[]> _recordRequests = new();
	private readonly List<string[]> _blockRequests = new();
	private readonly List<string[]> _viewRequests = new();
	private readonly List<string> _pageRequests = new();
	private readonly List<V3.GetPageOptions> _pageOptions = new();

	/// <summary>The records the fixture holds.</summary>
	public V3.RecordMap Records { get; } = new();

	/// <summary>What every call fails with, or null for calls that answer.</summary>
	public Exception Failure { get; set; }

	/// <summary>Called before a call is answered, with the name of the call.</summary>
	public Action<string> Calling { get; set; } = _ => { };

	/// <summary>The IDs each call for records named, in the order of the calls.</summary>
	public string[][] RecordRequests => _recordRequests.ToArray();

	/// <summary>The IDs each call for the records of blocks named, in the order of the calls.</summary>
	public string[][] BlockRequests => _blockRequests.ToArray();

	/// <summary>The IDs each call for the records of views named, in the order of the calls.</summary>
	public string[][] ViewRequests => _viewRequests.ToArray();

	/// <summary>The pages whose records were asked for, in the order of the calls.</summary>
	public string[] PageRequests => _pageRequests.ToArray();

	/// <summary>What each call for the records of a page asked to come with them, in the order of the calls.</summary>
	public V3.GetPageOptions[] PageOptions => _pageOptions.ToArray();

	/// <summary>How many calls arrived, failed ones included.</summary>
	public int Calls { get; private set; }

	/// <summary>Whether the client was disposed.</summary>
	public bool Disposed { get; private set; }

	/// <summary>Sets the record of a page, database or block.</summary>
	/// <param name="id">The ID, with dashes.</param>
	/// <param name="version">The version of the record.</param>
	/// <param name="edited">When Notion says it was last edited.</param>
	/// <param name="alive">Whether it is outside the trash.</param>
	/// <param name="json">Further members of the record as JSON, such as its format and properties, or null for none.</param>
	public V3.Block SetBlock(string id, long version, DateTime edited, bool alive = true, string json = null) {
		// The further members are read as Notion's reply would be.
		var block = json is null ? new V3.Block() : JsonConvert.DeserializeObject<V3.Block>(json);
		block.Id = id;
		block.Version = version;
		block.Alive = alive;
		block.LastEditedTime = new DateTimeOffset(DateTime.SpecifyKind(edited, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
		Records.Blocks[id] = new V3.RecordBox<V3.Block> { Role = "reader", Value = block };
		return block;
	}

	/// <summary>Sets the record of a data source, which the private API calls a collection.</summary>
	/// <param name="id">The ID, with dashes.</param>
	/// <param name="version">The version of the record.</param>
	/// <param name="alive">Whether it is outside the trash.</param>
	public void SetCollection(string id, long version, bool alive = true)
		=> Records.Collections[id] = new V3.RecordBox<V3.Collection> { Role = "reader", Value = new V3.Collection { Id = id, Version = version, Alive = alive } };

	/// <summary>Sets the record of a view, which the private API calls a collection view.</summary>
	/// <param name="id">The ID, with dashes.</param>
	/// <param name="version">The version of the record.</param>
	/// <param name="alive">Whether it is outside the trash.</param>
	/// <param name="json">Further members of the record as JSON, such as its type and format, or null for none.</param>
	public V3.CollectionView SetView(string id, long version, bool alive = true, string json = null) {
		// The further members are read as Notion's reply would be.
		var view = json is null ? new V3.CollectionView() : JsonConvert.DeserializeObject<V3.CollectionView>(json);
		view.Id = id;
		view.Version = version;
		view.Alive = alive;
		Records.CollectionViews[id] = new V3.RecordBox<V3.CollectionView> { Role = "reader", Value = view };
		return view;
	}

	/// <inheritdoc />
	public Task<V3.PageChunk> SyncRecordValuesAsync(IEnumerable<V3.RecordPointer> records, CancellationToken cancellationToken = default) {
		var pointers = records.ToArray();
		Enter(nameof(SyncRecordValuesAsync), cancellationToken);
		_recordRequests.Add(pointers.Select(pointer => pointer.Id).ToArray());
		return Task.FromResult(Answer(pointers));
	}

	/// <inheritdoc />
	public Task<V3.PageChunk> GetBlocksAsync(IEnumerable<string> blockIds, CancellationToken cancellationToken = default) {
		var ids = blockIds.ToArray();
		Enter(nameof(GetBlocksAsync), cancellationToken);
		_blockRequests.Add(ids);
		return Task.FromResult(Answer(ids.Select(id => new V3.RecordPointer(V3.RecordPointer.BlockTable, id))));
	}

	/// <inheritdoc />
	public Task<V3.PageChunk> GetCollectionViewsAsync(IEnumerable<string> collectionViewIds, CancellationToken cancellationToken = default) {
		var ids = collectionViewIds.ToArray();
		Enter(nameof(GetCollectionViewsAsync), cancellationToken);
		_viewRequests.Add(ids);
		return Task.FromResult(Answer(ids.Select(id => new V3.RecordPointer(V3.RecordPointer.CollectionViewTable, id))));
	}

	// Only the records that were asked for and are held come back.
	private V3.PageChunk Answer(IEnumerable<V3.RecordPointer> pointers) {
		var map = new V3.RecordMap();
		foreach (var pointer in pointers) {
			if (pointer.Table == V3.RecordPointer.BlockTable && Records.Blocks.TryGetValue(pointer.Id, out var block))
				map.Blocks[pointer.Id] = block;
			if (pointer.Table == V3.RecordPointer.CollectionTable && Records.Collections.TryGetValue(pointer.Id, out var collection))
				map.Collections[pointer.Id] = collection;
			if (pointer.Table == V3.RecordPointer.CollectionViewTable && Records.CollectionViews.TryGetValue(pointer.Id, out var view))
				map.CollectionViews[pointer.Id] = view;
		}
		return new V3.PageChunk { RecordMap = map };
	}

	/// <inheritdoc />
	public Task<V3.ExtendedRecordMap> GetPageAsync(string pageId, V3.GetPageOptions options = null, CancellationToken cancellationToken = default) {
		// The records of a page are those of its blocks, which the fixture does not tell apart from the others.
		Enter(nameof(GetPageAsync), cancellationToken);
		_pageRequests.Add(pageId);
		_pageOptions.Add(options);
		var map = new V3.ExtendedRecordMap();
		map.Merge(Records);
		return Task.FromResult(map);
	}

	/// <inheritdoc />
	public Task<V3.PageChunk> LoadPageChunkAsync(string pageId, int limit = 100, int chunkNumber = 0, CancellationToken cancellationToken = default)
		=> throw Unexpected(nameof(LoadPageChunkAsync));

	/// <inheritdoc />
	public Task<V3.RecordValues<V3.User>> GetUsersAsync(IEnumerable<string> userIds, CancellationToken cancellationToken = default)
		=> throw Unexpected(nameof(GetUsersAsync));

	/// <inheritdoc />
	public Task<V3.CollectionInstance> QueryCollectionAsync(
		string collectionId, string collectionViewId, V3.CollectionView collectionView = null, V3.QueryCollectionOptions options = null,
		CancellationToken cancellationToken = default
	) => throw Unexpected(nameof(QueryCollectionAsync));

	/// <inheritdoc />
	public Task<V3.SignedUrlResponse> GetSignedFileUrlsAsync(IEnumerable<V3.SignedUrlRequest> urls, CancellationToken cancellationToken = default)
		=> throw Unexpected(nameof(GetSignedFileUrlsAsync));

	/// <inheritdoc />
	public Task AddSignedUrlsAsync(V3.ExtendedRecordMap recordMap, IEnumerable<string> blockIds = null, CancellationToken cancellationToken = default)
		=> throw Unexpected(nameof(AddSignedUrlsAsync));

	/// <inheritdoc />
	public Task FetchRelationPagesAsync(V3.RecordMap recordMap, CancellationToken cancellationToken = default)
		=> throw Unexpected(nameof(FetchRelationPagesAsync));

	/// <inheritdoc />
	public Task<V3.SearchResults> SearchAsync(V3.SearchRequest request, CancellationToken cancellationToken = default)
		=> throw Unexpected(nameof(SearchAsync));

	/// <inheritdoc />
	public Task<T> GetAsync<T>(
		string uri, IEnumerable<KeyValuePair<string, string>> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default
	) => throw Unexpected("GET " + uri);

	/// <inheritdoc />
	public Task<T> PostAsync<T>(
		string uri, object body, IEnumerable<KeyValuePair<string, string>> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings responseSerializerSettings = null, CancellationToken cancellationToken = default
	) => throw Unexpected("POST " + uri);

	/// <inheritdoc />
	public Task<T> PatchAsync<T>(
		string uri, object body, IEnumerable<KeyValuePair<string, string>> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings responseSerializerSettings = null, CancellationToken cancellationToken = default
	) => throw Unexpected("PATCH " + uri);

	/// <inheritdoc />
	public Task DeleteAsync(
		string uri, IEnumerable<KeyValuePair<string, string>> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings responseSerializerSettings = null, CancellationToken cancellationToken = default
	) => throw Unexpected("DELETE " + uri);

	/// <inheritdoc />
	public Task<T> DeleteAsync<T>(
		string uri, IEnumerable<KeyValuePair<string, string>> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings responseSerializerSettings = null, CancellationToken cancellationToken = default
	) => throw Unexpected("DELETE " + uri);

	/// <inheritdoc />
	public void Dispose()
		=> Disposed = true;

	// Counts a call and fails it when the fixture is told to.
	private void Enter(string call, CancellationToken cancellationToken) {
		Calls++;
		Calling(call);
		cancellationToken.ThrowIfCancellationRequested();
		if (Failure != null)
			throw Failure;
	}

	private static Exception Unexpected(string call)
		=> new InvalidOperationException("A pull does not call " + call + ".");
}
