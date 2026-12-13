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
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Sphere10.Framework.Web.Notion.V1;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>
/// A Notion workspace in memory, as the official API shows it: pages, databases with their data source, and the blocks below a page or
/// block. It answers the requests of a pull and records them, and answers "not found" for what it does not hold, as Notion does.
/// </summary>
public sealed class NotionWorkspaceFixture : NotionFixtureTransport {
	private readonly Dictionary<string, Page> _pages = new();
	private readonly Dictionary<string, Database> _databases = new();
	private readonly Dictionary<string, DataSource> _dataSources = new();
	private readonly Dictionary<string, List<IBlock>> _bodies = new();
	private readonly Dictionary<string, List<View>> _views = new();
	private readonly Dictionary<string, string[]> _viewRows = new();
	private readonly List<string> _requests = new();

	/// <summary>The requests received, each as its method and address.</summary>
	public string[] Requests => _requests.ToArray();

	/// <summary>The pages that were read, in the order of the requests.</summary>
	public string[] PageReads => _requests.Where(request => request.StartsWith("GET /v1/pages/")).Select(request => request["GET /v1/pages/".Length..]).ToArray();

	/// <summary>The pages and blocks whose children were read, in the order of the requests.</summary>
	public string[] BodyReads => _requests
		.Where(request => request.StartsWith("GET /v1/blocks/") && request.EndsWith("/children"))
		.Select(request => request["GET /v1/blocks/".Length..^"/children".Length])
		.ToArray();

	/// <summary>The data sources whose rows were listed, in the order of the requests.</summary>
	public string[] Queries => _requests
		.Where(request => request.StartsWith("POST /v1/data_sources/"))
		.Select(request => request["POST /v1/data_sources/".Length..^"/query".Length])
		.ToArray();

	/// <summary>How many searches were made.</summary>
	public int Searches => _requests.Count(request => request == "POST /v1/search");

	/// <summary>The requests that concern views, in the order received.</summary>
	public string[] ViewRequests => _requests.Where(request => request.Contains(" /v1/views")).ToArray();

	/// <summary>How many pages a part of a view query holds at most, whatever the request asks for.</summary>
	public int ViewQueryPartSize { get; set; } = 100;

	/// <summary>Called before a request is answered, with its method and address.</summary>
	public Action<string> Requesting { get; set; } = _ => { };

	/// <summary>Whether a search finds what the workspace holds. Notion's search index lags behind an edit, which a test imitates by turning this off.</summary>
	public bool SearchFindsEdits { get; set; } = true;

	/// <summary>Adds a page, or replaces the one of the same ID.</summary>
	/// <param name="page">The page, as Notion returns it.</param>
	public void AddPage(Page page)
		=> _pages[page.Id] = page;

	/// <summary>Adds a page without properties.</summary>
	/// <param name="id">The ID, with dashes.</param>
	/// <param name="edited">When it was created and last edited.</param>
	/// <param name="parent">What holds it, or null for the workspace.</param>
	public Page AddPage(string id, DateTime edited, IParentOfPage parent = null) {
		var page = new Page {
			Id = id, Parent = parent ?? new WorkspaceParent(), CreatedTime = edited, LastEditedTime = edited, Properties = new Dictionary<string, PropertyValue>()
		};
		AddPage(page);
		return page;
	}

	/// <summary>Adds a database and the data source that holds its rows.</summary>
	/// <param name="database">The database, as Notion returns it.</param>
	/// <param name="sourceID">The ID of its data source, which is as old as the database.</param>
	public void AddDatabase(Database database, string sourceID) {
		_databases[database.Id] = database;
		_dataSources[sourceID] = new DataSource {
			Id = sourceID, Parent = new DatabaseParent { DatabaseId = database.Id }, Title = database.Title ?? [], Description = [],
			Properties = new Dictionary<string, DataSourcePropertyConfig>(), CreatedTime = database.CreatedTime, LastEditedTime = database.CreatedTime
		};
	}

	/// <summary>
	/// Adds a linked database: a database of its own that shows a data source which was made in another database. Its
	/// <see cref="Database.DataSources" /> name that data source, as Notion returns it.
	/// </summary>
	/// <param name="database">The linked database, as Notion returns it.</param>
	public void AddLinkedDatabase(Database database)
		=> _databases[database.Id] = database;

	/// <summary>
	/// Puts a database in the trash, as Notion does it: the database and the data source that was made in it are still returned by their
	/// IDs, with the trash flag and their old edit times, and the rows of that data source can no longer be listed.
	/// </summary>
	/// <param name="databaseID">The ID of the database.</param>
	public void TrashDatabase(string databaseID) {
		_databases[databaseID].InTrash = true;
		foreach (var dataSource in _dataSources.Values.Where(dataSource => dataSource.Parent is DatabaseParent parent && parent.DatabaseId == databaseID))
			dataSource.InTrash = true;
	}

	/// <summary>
	/// Adds a view to a database, after the views it has. As in Notion, the list of the database's views leaves out a view that a
	/// dashboard places, which is read by its ID alone.
	/// </summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="view">The view, as Notion returns it.</param>
	/// <param name="rows">The IDs of the pages the view shows, in its order, or null for a view whose pages Notion does not tell.</param>
	public void AddView(string databaseID, View view, string[] rows) {
		if (!_views.TryGetValue(databaseID, out var views))
			_views[databaseID] = views = new List<View>();
		views.Add(view);
		SetViewRows(view.Id, rows);
	}

	/// <summary>Removes a view from its database, as when its author deletes its tab.</summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="viewID">The ID of the view.</param>
	public void RemoveView(string databaseID, string viewID) {
		_views[databaseID].RemoveAll(view => view.Id == viewID);
		SetViewRows(viewID, null);
	}

	/// <summary>Sets the pages a view shows.</summary>
	/// <param name="viewID">The ID of the view.</param>
	/// <param name="rows">The IDs of the pages, in the view's order, or null for a view whose pages Notion does not tell.</param>
	public void SetViewRows(string viewID, string[] rows) {
		if (rows == null)
			_viewRows.Remove(viewID);
		else
			_viewRows[viewID] = rows;
	}

	/// <summary>Sets the blocks directly below a page or block.</summary>
	/// <param name="ownerID">The ID of the page or block.</param>
	/// <param name="blocks">Its children, in order.</param>
	public void SetBody(string ownerID, params IBlock[] blocks)
		=> _bodies[ownerID] = blocks.ToList();

	/// <summary>Stamps a page as edited.</summary>
	/// <param name="pageID">The ID of the page.</param>
	/// <param name="edited">When it was edited.</param>
	public void Edit(string pageID, DateTime edited)
		=> _pages[pageID].LastEditedTime = edited;

	/// <summary>Stamps a database as edited, which leaves its data source as it was.</summary>
	/// <param name="databaseID">The ID of the database.</param>
	/// <param name="edited">When it was edited.</param>
	public void EditDatabase(string databaseID, DateTime edited)
		=> _databases[databaseID].LastEditedTime = edited;

	/// <summary>Stamps a data source as edited, which leaves its database as it was.</summary>
	/// <param name="dataSourceID">The ID of the data source.</param>
	/// <param name="edited">When it was edited.</param>
	public void EditDataSource(string dataSourceID, DateTime edited)
		=> _dataSources[dataSourceID].LastEditedTime = edited;

	/// <summary>Moves a page below another parent.</summary>
	/// <param name="pageID">The ID of the page.</param>
	/// <param name="parent">Its new parent.</param>
	/// <param name="edited">When the move was stamped, or null for a move that Notion did not stamp.</param>
	public void Move(string pageID, IParentOfPage parent, DateTime? edited) {
		_pages[pageID].Parent = parent;
		if (edited.HasValue)
			_pages[pageID].LastEditedTime = edited.Value;
	}

	/// <summary>Puts a page in the trash. Notion still returns it by its ID, and no longer lists or finds it.</summary>
	/// <param name="pageID">The ID of the page.</param>
	public void Trash(string pageID)
		=> _pages[pageID].InTrash = true;

	/// <summary>Removes a page for good, so that Notion no longer returns it.</summary>
	/// <param name="pageID">The ID of the page.</param>
	public void Remove(string pageID)
		=> _pages.Remove(pageID);

	/// <summary>Forgets the requests received so far.</summary>
	public void ClearRequests()
		=> _requests.Clear();

	/// <inheritdoc />
	protected override Task<object> AnswerGetAsync(string uri, IReadOnlyDictionary<string, string> query, CancellationToken cancellationToken) {
		// The views of a database are listed as references, which hold the ID alone. A database without views lists none.
		var parts = uri.Split('/');
		if (uri == "/v1/views") {
			Enter("GET " + uri, cancellationToken);
			var views = query.TryGetValue("database_id", out var databaseID) && _views.TryGetValue(databaseID, out var held) ? held : [];
			return Answer(new JObject {
				["object"] = "list", ["type"] = "view", ["has_more"] = false, ["next_cursor"] = null,
				["results"] = new JArray(
					views.Where(view => string.IsNullOrWhiteSpace(view.DashboardViewId)).Select(view => new JObject { ["object"] = "view", ["id"] = view.Id })
				)
			});
		}

		// A further part of a view query starts at the cursor, which is the index of its first page.
		if (parts.Length == 6 && parts[2] == "views" && parts[4] == "queries" && _viewRows.TryGetValue(parts[3], out var rows)) {
			Enter("GET " + uri, cancellationToken);
			var part = QueryPart(rows, int.Parse(query["start_cursor"]));
			part.Remove("id");
			return Answer(part);
		}
		return AnswerGetAsync(uri, cancellationToken);
	}

	/// <inheritdoc />
	protected override Task<object> AnswerDeleteAsync(string uri, CancellationToken cancellationToken) {
		// Only a view query is deleted.
		Enter("DELETE " + uri, cancellationToken);
		var parts = uri.Split('/');
		if (parts.Length == 6 && parts[2] == "views" && parts[4] == "queries" && _viewRows.ContainsKey(parts[3]))
			return Answer(new JObject { ["object"] = "view_query", ["id"] = parts[5], ["deleted"] = true });
		throw NotFound(uri);
	}

	/// <inheritdoc />
	protected override Task<object> AnswerGetAsync(string uri, CancellationToken cancellationToken) {
		// The address names the kind of object, its ID and, for the children of a block, that they are asked for.
		Enter("GET " + uri, cancellationToken);
		var parts = uri.Split('/');
		var id = parts[3];
		switch (parts[2]) {
			case "views" when _views.Values.SelectMany(views => views).FirstOrDefault(candidate => candidate.Id == id) is { } view:
				return Answer(view);
			case "pages" when _pages.TryGetValue(id, out var page):
				return Answer(page);
			case "databases" when _databases.TryGetValue(id, out var database):
				return Answer(database);
			case "data_sources" when _dataSources.TryGetValue(id, out var dataSource):
				return Answer(dataSource);
			case "blocks" when parts.Length == 5:
				return Answer(new PaginatedList<IBlock> { Results = _bodies.TryGetValue(id, out var body) ? body.ToList() : [], HasMore = false });
			case "blocks" when FindBlock(id) is { } block:
				return Answer(block);
		}
		throw NotFound(uri);
	}

	/// <inheritdoc />
	protected override Task<object> AnswerPostAsync(string uri, JObject body, CancellationToken cancellationToken) {
		// A search returns the pages and data sources outside the trash, most recently edited first.
		Enter("POST " + uri, cancellationToken);
		if (uri == "/v1/search") {
			var found = SearchFindsEdits
				? Listed().Cast<ISearchResponseObject>().Concat(_dataSources.Values.Where(dataSource => !dataSource.InTrash))
					.OrderByDescending(item => item.GetLastEditedDate()).ToList()
				: [];
			return Answer(new PaginatedList<ISearchResponseObject> { Results = found, HasMore = false });
		}

		// A view query returns the first part of the pages the view shows, under the ID of the query.
		var parts = uri.Split('/');
		if (parts.Length == 5 && parts[2] == "views" && parts[4] == "queries" && _viewRows.TryGetValue(parts[3], out var viewRows)) {
			var query = QueryPart(viewRows, 0);
			query["view_id"] = parts[3];
			query["total_count"] = viewRows.Length;
			query["expires_at"] = "2027-01-01T00:00:00.000Z";
			return Answer(query);
		}

		// A query returns the rows of a data source, which are pages.
		if (parts.Length == 5 && parts[2] == "data_sources" && parts[4] == "query" && _dataSources.TryGetValue(parts[3], out var queried) && !queried.InTrash) {
			var rows = Listed().Where(page => page.Parent is DatasourceParent parent && parent.DataSourceId == parts[3]);
			return Answer(new PaginatedList<IQueryDataSourceResponseObject> { Results = rows.Cast<IQueryDataSourceResponseObject>().ToList(), HasMore = false });
		}
		throw NotFound(uri);
	}

	// One part of the pages of a view query, with the cursor of the next part when pages remain.
	private JObject QueryPart(string[] rows, int start) {
		var end = Math.Min(rows.Length, start + ViewQueryPartSize);
		return new JObject {
			["object"] = "view_query", ["id"] = "query-1", ["has_more"] = end < rows.Length, ["next_cursor"] = end < rows.Length ? end.ToString() : null,
			["results"] = new JArray(rows[start..end].Select(row => new JObject { ["object"] = "page", ["id"] = row }))
		};
	}

	// The pages outside the trash.
	private IEnumerable<Page> Listed()
		=> _pages.Values.Where(page => !page.InTrash);

	// A block of a body as it stands there. A page or database that no body shows is a block as well, by which Notion tells what an ID names.
	private IBlock FindBlock(string id) {
		var block = _bodies.Values.SelectMany(blocks => blocks).FirstOrDefault(candidate => candidate.Id == id);
		if (block != null)
			return block;
		if (_pages.TryGetValue(id, out var page))
			return new ChildPageBlock { Id = id, CreatedTime = page.CreatedTime, LastEditedTime = page.LastEditedTime, InTrash = page.InTrash,
				ChildPage = new() { Title = "Page" } };
		if (_databases.TryGetValue(id, out var database))
			return new ChildDatabaseBlock {
				Id = id, CreatedTime = database.CreatedTime, LastEditedTime = database.LastEditedTime, InTrash = database.InTrash,
					ChildDatabase = new() { Title = "Database" }
			};
		return null;
	}

	// Records a request, after whoever watches the order of the requests was told of it.
	private void Enter(string request, CancellationToken cancellationToken) {
		Requesting(request);
		cancellationToken.ThrowIfCancellationRequested();
		_requests.Add(request);
	}

	private static Exception NotFound(string uri)
		=> new V1.NotionApiException(HttpStatusCode.NotFound, V1.NotionAPIErrorCode.ObjectNotFound, "Could not find " + uri);
}
