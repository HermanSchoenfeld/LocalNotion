// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LocalNotion.Core;
using Newtonsoft.Json;
using Notion.Client;
using NUnit.Framework;

namespace LocalNotion.Core.Tests;

[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class DatabaseRowCleanupTests {

	private record CachedRow(LocalNotionPage Resource, Page Native, string RenderPath);

	private readonly DateTime _edited = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private readonly string _databaseID = Guid.NewGuid().ToString();
	private readonly string _primarySourceID = Guid.NewGuid().ToString();
	private readonly string _secondarySourceID = Guid.NewGuid().ToString();
	private readonly Dictionary<string, string> _bodyIDs = new();
	private string _root;
	private CMSLocalNotionRepository _repository;
	private Database _database;

	/// <summary>Creates a repository whose CMS database lists a primary and a secondary data source.</summary>
	[SetUp]
	public async Task SetUp() {
		// Every case uses a private repository and an in-memory transport, without credentials.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-row-cleanup-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID);
		_database = new Database {
			Id = _databaseID, Parent = new WorkspaceParent(), Title = [Text("CMS")], Description = [],
			CreatedTime = _edited.AddDays(-1), LastEditedTime = _edited,
			DataSources = [new DataSourceReferenceResponse { DataSourceId = _primarySourceID }, new DataSourceReferenceResponse { DataSourceId = _secondarySourceID }]
		};
		_repository.Objects.Create(_database);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = _databaseID });
		_repository.Resources.Create(new LocalNotionDatabase {
			ID = _databaseID, PrimaryDataSourceID = _primarySourceID, Name = "cms", Title = "CMS", Keywords = [],
			LastEditedOn = _edited, LastSyncedOn = _edited.AddMinutes(10)
		});
	}

	[TearDown]
	public void TearDown() {
		_repository?.Dispose();
		if (!Directory.Exists(_root))
			return;
		var path = Path.GetFullPath(_root);
		Assert.That(Path.GetDirectoryName(path), Is.EqualTo(Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)));
		Assert.That(Path.GetFileName(path), Does.StartWith("localnotion-row-cleanup-"));
		Directory.Delete(path, recursive: true);
	}

	/// <summary>
	/// A cached row of the primary data source that the query no longer returns is removed with its rendered file and its CMS route, while a row that is
	/// still returned keeps everything it had.
	/// </summary>
	[Test]
	public async Task DeletedPrimaryRowRemovesRawAndCmsRouteWithoutChangingRetainedAuthentication([Values(false, true)] bool suppliedTimestamp) {
		// A modern primary-source row disappears, and a second authenticated row remains.
		var removed = await AddCachedRow(PrimaryParent(), _primarySourceID);
		var kept = await AddCachedRow(PrimaryParent(), _primarySourceID);
		var before = CaptureRow(kept.Resource);
		var transport = Transport(kept.Native);
		await Download(transport, suppliedTimestamp);

		// The missing row is gone with its route and its file, the returned row is unchanged, and no page but the returned one was read.
		Assert.That(_repository.Resources.Contains(removed.Resource.ID), Is.False);
		Assert.That(_repository.ContainsCmsItem(removed.Resource.CMSProperties.CustomSlug), Is.False);
		Assert.That(File.Exists(removed.RenderPath), Is.False);
		Assert.That(CaptureRow(kept.Resource), Is.EqualTo(before), "Retained body, parent, raw output, CMS authentication and metadata stay unchanged.");
		Assert.That(_repository.Resources.GetPage(kept.Resource.ID).ParentResourceID, Is.EqualTo(_primarySourceID));
		Assert.That(transport.QueriedSources, Is.EqualTo(new[] { _primarySourceID }));
		Assert.That(transport.PageReads, Is.EqualTo(new[] { kept.Resource.ID }), "No extra per-row requests are added for deleted cached rows.");
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	/// <summary>A cached row that the query returns again stays the same resource, with its body, its rendered file and its CMS authentication.</summary>
	[Test]
	public async Task ReturnedPrimaryRowsKeepTheirNativeParentBodyAndAuthentication() {
		// One cached row of the primary source, which the query returns unchanged.
		var kept = await AddCachedRow(PrimaryParent(), _primarySourceID);
		var before = CaptureRow(kept.Resource);
		var transport = Transport(kept.Native);
		await Download(transport);

		// The row is the same object and nothing that the repository holds for it changed.
		Assert.That(_repository.Resources.GetPage(kept.Resource.ID), Is.SameAs(kept.Resource));
		Assert.That(CaptureRow(kept.Resource), Is.EqualTo(before));
		Assert.That(_repository.GetCMSItem(kept.Resource.CMSProperties.CustomSlug).Auth, Is.EqualTo("fixture-user:fixture-password"));
		Assert.That(transport.QueriedSources, Is.EqualTo(new[] { _primarySourceID }));
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	/// <summary>A cached row whose parent is the database, not a data source, is kept when the query returns it and removed when it does not.</summary>
	[Test]
	public async Task LegacyDatabaseParentRowsAreStillReconciled([Values(false, true)] bool returnedByQuery) {
		// One cached row with the database as its parent, which the query returns or leaves out.
		var row = await AddCachedRow(new DatabaseParent { DatabaseId = _databaseID }, _databaseID);
		var before = CaptureRow(row.Resource);
		var transport = returnedByQuery ? Transport(row.Native) : Transport();
		await Download(transport);

		// The row, its route and its file exist exactly when the query returned the row.
		Assert.That(_repository.Resources.Contains(row.Resource.ID), Is.EqualTo(returnedByQuery));
		Assert.That(_repository.ContainsCmsItem(row.Resource.CMSProperties.CustomSlug), Is.EqualTo(returnedByQuery));
		Assert.That(File.Exists(row.RenderPath), Is.EqualTo(returnedByQuery));
		if (returnedByQuery)
			Assert.That(CaptureRow(row.Resource), Is.EqualTo(before));
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	/// <summary>A cached row of the secondary data source is left alone, since the query of the primary data source says nothing about it.</summary>
	[Test]
	public async Task SecondarySourceRowsAreNotPrunedByThePrimarySourceQuery() {
		// A database header advertises two sources, but this operation queries only its primary.
		var keptPrimary = await AddCachedRow(PrimaryParent(), _primarySourceID);
		var secondary = await AddCachedRow(new DatasourceParent { DatabaseId = _databaseID, DataSourceId = _secondarySourceID }, _secondarySourceID, cms: false);
		var before = CaptureRow(secondary.Resource);
		var transport = Transport(keptPrimary.Native);
		await Download(transport, suppliedTimestamp: false);

		// The secondary row is unchanged under its own source, and the primary source alone was queried.
		Assert.That(CaptureRow(secondary.Resource), Is.EqualTo(before));
		Assert.That(_repository.Resources.GetPage(secondary.Resource.ID).ParentResourceID, Is.EqualTo(_secondarySourceID));
		Assert.That(transport.QueriedSources, Is.EqualTo(new[] { _primarySourceID }));
		Assert.That(transport.PageReads, Is.EqualTo(new[] { keptPrimary.Resource.ID }));
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	/// <summary>
	/// A row cached for another database stays as it is while this database's missing row is removed, whether its parent is that database or its data
	/// source.
	/// </summary>
	[Test]
	public async Task RowsOfAnotherDatabaseRemainUnchanged([Values(false, true)] bool modernParent) {
		// Another database has one cached row, and this database has a cached row that the query no longer returns.
		var otherDatabaseID = Guid.NewGuid().ToString();
		var otherSourceID = Guid.NewGuid().ToString();
		_repository.Resources.Create(
			new LocalNotionDatabase { ID = otherDatabaseID, PrimaryDataSourceID = otherSourceID, Name = "other", Title = "Other", Keywords = [] }
		);
		var parent = modernParent
			? (IParentOfPage)new DatasourceParent { DatabaseId = otherDatabaseID, DataSourceId = otherSourceID }
			: new DatabaseParent { DatabaseId = otherDatabaseID };
		var other = await AddCachedRow(parent, modernParent ? otherSourceID : otherDatabaseID, cms: false);
		var removed = await AddCachedRow(PrimaryParent(), _primarySourceID);
		var before = CaptureRow(other.Resource);
		var transport = Transport();
		await Download(transport);

		// The row of this database is removed and the row of the other database is unchanged.
		Assert.That(_repository.Resources.Contains(removed.Resource.ID), Is.False);
		Assert.That(CaptureRow(other.Resource), Is.EqualTo(before));
		Assert.That(transport.QueriedSources, Is.EqualTo(new[] { _primarySourceID }));
		Assert.That(transport.PageReads, Is.Empty);
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	/// <summary>A file whose parent is the database or its primary data source is not a row, so removing missing rows keeps it and its content.</summary>
	[Test]
	public async Task NonPageResourcesAreNotDatabaseRows([Values(false, true)] bool sourceParent) {
		// A stored file under the database or its primary source, beside a cached row that the query no longer returns.
		var fileID = Guid.NewGuid().ToString();
		var file = LocalNotionFile.Parse(fileID, "keep.bin", sourceParent ? _primarySourceID : _databaseID, "application/octet-stream");
		_repository.Resources.Create(file);
		var temporary = Path.Combine(_root, "file.tmp");
		await File.WriteAllTextAsync(temporary, "Keep this unrelated resource.");
		_repository.Resources.ImportRender(fileID, RenderType.File, temporary);
		var filePath = Path.GetFullPath(file.GetRender(RenderType.File).LocalPath, _root);
		var before = File.ReadAllBytes(filePath);
		var removed = await AddCachedRow(PrimaryParent(), _primarySourceID);
		var transport = Transport();
		await Download(transport);

		// The row is removed, and the file is the same resource with the same bytes.
		Assert.That(_repository.Resources.Contains(removed.Resource.ID), Is.False);
		Assert.That(_repository.Resources.GetFile(fileID), Is.SameAs(file));
		Assert.That(File.ReadAllBytes(filePath), Is.EqualTo(before));
		Assert.That(transport.QueriedSources, Is.EqualTo(new[] { _primarySourceID }));
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	[Test]
	public async Task MissingDataSourceDoesNotEstablishThatCachedRowsWereDeleted() {
		// A cached row, and a database header that was edited a day later and lists no data source.
		var kept = await AddCachedRow(new DatabaseParent { DatabaseId = _databaseID }, _databaseID);
		var before = CaptureRow(kept.Resource);
		_database.DataSources = [];
		_database.LastEditedTime = _edited.AddDays(1);
		var transport = Transport();
		await Download(transport, suppliedTimestamp: false);

		// The row is unchanged, and no source was queried and no page read.
		Assert.That(CaptureRow(kept.Resource), Is.EqualTo(before));
		Assert.That(transport.QueriedSources, Is.Empty);
		Assert.That(transport.PageReads, Is.Empty);
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	[Test]
	public async Task FailedSourceQueryCannotPruneCachedRows() {
		// A cached row, and a download whose query of the data source fails.
		var kept = await AddCachedRow(PrimaryParent(), _primarySourceID);
		var before = CaptureRow(kept.Resource);
		var transport = Transport();
		transport.FailQuery = true;
		await Assert.ThatAsync(async () => await Download(transport), Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo("Fixture query failed."));

		// The row is unchanged after the query that failed, and no page was read.
		Assert.That(CaptureRow(kept.Resource), Is.EqualTo(before));
		Assert.That(transport.QueriedSources, Is.EqualTo(new[] { _primarySourceID }));
		Assert.That(transport.PageReads, Is.Empty);
		Assert.That(transport.OtherRequests, Is.Empty);
	}

	private Task<LocalNotionResource[]> Download(DatabaseTransport transport, bool suppliedTimestamp = true)
		=> new StandardSyncOrchestrator(transport.CreateClient(), _repository).DownloadDatabaseAsync(
			_databaseID, suppliedTimestamp ? _edited : null, new DownloadOptions { Render = false, FaultTolerant = false }
		);

	private DatabaseTransport Transport(params Page[] returnedRows) => new(Clone(_database), _primarySourceID, returnedRows);

	private DatasourceParent PrimaryParent() => new() { DatabaseId = _databaseID, DataSourceId = _primarySourceID };

	/// <summary>Stores a row the way an earlier pull left it, with its page object, body, resource, optional CMS properties and rendered file.</summary>
	private async Task<CachedRow> AddCachedRow(IParentOfPage parent, string localParentID, bool cms = true) {
		// Seed a realistic unchanged Page, body graph and prior raw export for the real sync path.
		var id = Guid.NewGuid().ToString();
		var native = new Page {
			Id = id, Parent = parent, CreatedTime = _edited.AddDays(-1), LastEditedTime = _edited,
			Properties = new Dictionary<string, PropertyValue> { ["title"] = new TitlePropertyValue { Title = [Text("Row " + id)] } }
		};
		var paragraph = new ParagraphBlock {
			Id = Guid.NewGuid().ToString(), Parent = new PageParent { PageId = id },
			Paragraph = new() { RichText = [Text("Keep this technical content.")] }
		};
		_bodyIDs[id] = paragraph.Id;
		_repository.Objects.Create(native);
		_repository.Objects.Create(paragraph);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = id, Children = [new() { ObjectID = paragraph.Id }] });
		var local = LocalNotionHelper.ParsePage(native);
		local.ParentResourceID = localParentID;
		local.LastSyncedOn = _edited.AddMinutes(10);
		local.Keywords = ["technical", "content"];
		local.CMSProperties = !cms ? null : new CMSProperties {
			PageType = CMSPageType.Page, Status = CMSPageStatus.Published, Root = "services", CustomSlug = "services/row-" + id,
			Authentication = "fixture-user:fixture-password", Tags = [], Themes = []
		};
		_repository.Resources.Create(local);
		var temporary = Path.Combine(_root, "row.tmp");
		await File.WriteAllTextAsync(temporary, "<main>Prior authored output " + id + "</main>");
		_repository.Resources.ImportRender(id, RenderType.HTML, temporary);
		await _repository.SaveAsync();
		return new CachedRow(local, native, Path.GetFullPath(local.GetRender(RenderType.HTML).LocalPath, _root));
	}

	/// <summary>Serializes everything the repository holds for a row, so that a capture taken before a download can be compared with one taken after.</summary>
	private string CaptureRow(LocalNotionPage row) => JsonConvert.SerializeObject(new {
		Resource = _repository.Resources.GetPage(row.ID), Root = _repository.Objects.Get(row.ID),
		Body = _repository.Objects.Get(_bodyIDs[row.ID]), Graph = _repository.Graphs.Get(row.ID),
		Html = File.ReadAllText(Path.GetFullPath(row.GetRender(RenderType.HTML).LocalPath, _root)),
		Auth = row.CMSProperties != null ? _repository.GetCMSItem(row.CMSProperties.CustomSlug).Auth : null
	});

	private static RichTextText Text(string value) => new() { PlainText = value, Text = new() { Content = value } };

	private static T Clone<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));

	private sealed class DatabaseTransport : Notion.Client.IRestClient {
		private readonly Database _database;
		private readonly string _sourceID;
		private readonly Page[] _rows;
		private readonly List<string> _queriedSources = new();
		private readonly List<string> _pageReads = new();
		private readonly List<string> _otherRequests = new();

		public DatabaseTransport(Database database, string sourceID, Page[] rows) {
			_database = database;
			_sourceID = sourceID;
			_rows = rows;
		}

		public bool FailQuery { get; set; }
		public string[] QueriedSources => _queriedSources.ToArray();
		public string[] PageReads => _pageReads.ToArray();
		public string[] OtherRequests => _otherRequests.ToArray();

		public INotionClient CreateClient()
			=> new NotionClient(
				this, null, new DatabasesClient(this), new PagesClient(this), null, null, new BlocksClient(this), null, null, new DataSourcesClient(this), null, null
			);

		public Task<T> GetAsync<T>(
			string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default
		) {
			cancellationToken.ThrowIfCancellationRequested();
			if (uri == "/v1/databases/" + _database.Id)
				return Task.FromResult((T)(object)Clone(_database));
			if (uri == "/v1/data_sources/" + _sourceID)
				return Task.FromResult((T)(object)new DataSource {
					Id = _sourceID, Parent = new DatabaseParent { DatabaseId = _database.Id }, Title = [], Description = [],
					Properties = new Dictionary<string, DataSourcePropertyConfig>()
				});
			var row = _rows.FirstOrDefault(page => uri == "/v1/pages/" + page.Id);
			if (row != null) {
				_pageReads.Add(row.Id);
				return Task.FromResult((T)(object)Clone(row));
			}
			_otherRequests.Add("GET " + uri);
			throw new InvalidOperationException("Unexpected fixture request: " + uri);
		}

		public Task<T> PostAsync<T>(
			string uri, object body, IEnumerable<KeyValuePair<string, string>> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, IBasicAuthenticationParameters basicAuthenticationParameters = null,
			CancellationToken cancellationToken = default
		) {
			cancellationToken.ThrowIfCancellationRequested();
			if (uri == "/v1/data_sources/" + _sourceID + "/query") {
				_queriedSources.Add(_sourceID);
				if (FailQuery)
					throw new InvalidOperationException("Fixture query failed.");
				return Task.FromResult((T)(object)new QueryDataSourceResponse {
					Results = _rows.Select(page => (IQueryDataSourceResponseObject)Clone(page)).ToList(),
					HasMore = false
				});
			}
			_otherRequests.Add("POST " + uri);
			throw new InvalidOperationException("Unexpected fixture request: " + uri);
		}

		public Task<T> PostAsync<T>(
			string uri, ISendFileUploadFormDataParameters formData, IEnumerable<KeyValuePair<string, string>> queryParams = null,
			IDictionary<string, string> headers = null, JsonSerializerSettings serializerSettings = null,
			IBasicAuthenticationParameters basicAuthenticationParameters = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No upload expected.");

		public Task<T> PatchAsync<T>(
			string uri, object body, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No PATCH expected.");

		public Task<T> DeleteAsync<T>(
			string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
			JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No DELETE expected.");

		public Task DeleteAsync(
			string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null, CancellationToken cancellationToken = default
		) => throw new InvalidOperationException("No DELETE expected.");
	}
}
