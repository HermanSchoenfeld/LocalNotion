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
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class PageMetadataFreshnessTests {
	private readonly DateTime _edited = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private readonly string _databaseID = Guid.NewGuid().ToString();
	private readonly string _dataSourceID = Guid.NewGuid().ToString();
	private readonly string _parentID = Guid.NewGuid().ToString();
	private readonly string _pageID = Guid.NewGuid().ToString();
	private readonly string _fileID = Guid.NewGuid().ToString();
	private string _root;
	private CMSLocalNotionRepository _repository;
	private Page _cachedPage;

	/// <summary>Creates a repository with the database of a website and a published section that the page under test can be a child of.</summary>
	[SetUp]
	public async Task SetUp() {
		// The page under test is cached by each test, under the data source or under this section.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-page-metadata-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID);
		_repository.Resources.Create(new LocalNotionDatabase { ID = _databaseID, PrimaryDataSourceID = _dataSourceID, Name = "cms", Title = "CMS" });
		_repository.Resources.Create(new LocalNotionPage {
			ID = _parentID, ParentResourceID = _databaseID, Name = "ai", Title = "AI overview", Keywords = [],
			CMSProperties = new CMSProperties {
				PageType = CMSPageType.Section, Status = CMSPageStatus.Published, Root = "Services", CustomSlug = "services#ai",
				Tags = [Constants.TagHideEmbeddedPages], Themes = []
			}
		});
	}

	[TearDown]
	public void TearDown() {
		_repository?.Dispose();
		var path = Path.GetFullPath(_root);
		if (!path.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
			throw new InvalidOperationException("Fixture escaped its temporary directory.");
		Directory.Delete(path, true);
	}

	/// <summary>
	/// A page that moved under another page without a new edit time gets its parent and its properties refreshed from one read of the page, while its
	/// body, its graph, its file and its render stay as they were.
	/// </summary>
	[Test]
	public async Task SameTimestampMoveRefreshesMetadataWithoutDownloadingBody([Values(false, true)] bool suppliedTimestamp) {
		// The cached page belongs to the data source, and Notion now returns it under the section with the same edit time.
		var local = await AddCachedPage();
		var body = BodyFiles();
		var graph = GraphFiles();
		var filePath = Path.GetFullPath(_repository.Resources.GetFile(_fileID).GetRender(RenderType.File).LocalPath, _root);
		var media = File.ReadAllBytes(filePath);
		var oldRenderPath = local.GetRender(RenderType.HTML).LocalPath;
		var observations = new List<string>();
		_repository.Resources.Updating += resource => {
			if (resource.ID == _pageID)
				observations.Add(_repository.Resources.GetPage(resource.ID).ParentResourceID);
		};
		_repository.Resources.Updated += resource => {
			if (resource.ID == _pageID)
				observations.Add(resource.ParentResourceID);
		};
		var fresh = Page(new PageParent { PageId = _parentID });
		var transport = new PageOnlyTransport(fresh);

		// The page is pulled, with or without the edit time that the caller knows.
		var changed = await new StandardSyncOrchestrator(transport.CreateGateway(), _repository).DownloadPageAsync(
			_pageID, suppliedTimestamp ? _edited : null, new DownloadOptions { Render = false, FaultTolerant = false }
		);

		// One read of the page refreshed its parent and its properties, and its body, graph, file and render are untouched.
		var saved = _repository.Resources.GetPage(_pageID);
		Assert.That(transport.PageReads, Is.EqualTo(1));
		Assert.That(transport.OtherRequests, Is.Zero, "No block/body or file transport is needed for the unchanged body.");
		Assert.That(changed.OfType<LocalNotionPage>().Select(page => page.ID), Is.EqualTo(new[] { _pageID }));
		Assert.That(saved.ParentResourceID, Is.EqualTo(_parentID));
		Assert.That(saved.LastEditedOn, Is.EqualTo(_edited));
		Assert.That(saved.CMSProperties.CustomSlug, Is.EqualTo("services/ai-services"));
		Assert.That(saved.CMSProperties.Tags, Is.EqualTo(new[] { Constants.TagHideEmbeddedPages }));
		Assert.That(saved.CMSProperties.Themes, Is.Null);
		Assert.That(((Page)_repository.Objects.Get(_pageID)).Properties.Keys, Is.EqualTo(new[] { "title" }));
		Assert.That(observations, Is.EqualTo(new[] { _dataSourceID, _parentID }), "Before notification must still see the detached DTO's predecessor.");
		Assert.That(saved.GetRender(RenderType.HTML).LocalPath, Is.EqualTo(oldRenderPath));
		Assert.That(File.ReadAllBytes(filePath), Is.EqualTo(media));
		AssertFilesUnchanged(body, BodyFiles());
		AssertFilesUnchanged(graph, GraphFiles());
		Assert.That(_repository.GetCMSItem("services/ai-services").Parts, Is.EqualTo(new[] { _pageID }));
	}

	/// <summary>A page that Notion returns unchanged is read once and nothing of it is updated, whether or not its edit time is known beforehand.</summary>
	[Test]
	public async Task UnchangedPageKeepsTheBodyAndResourceFastPath([Values(false, true)] bool suppliedTimestamp) {
		// Notion returns the page exactly as the repository holds it.
		await AddCachedPage();
		var before = Tools.Json.WriteToString(_repository.Resources.GetPage(_pageID));
		var body = BodyFiles();
		var graph = GraphFiles();
		var notifications = 0;
		_repository.Resources.Updating += resource => {
			if (resource.ID == _pageID)
				notifications++;
		};
		var transport = new PageOnlyTransport(Clone(_cachedPage));

		// The page is pulled, with or without the edit time that the caller knows.
		var changed = await new StandardSyncOrchestrator(transport.CreateGateway(), _repository).DownloadPageAsync(
			_pageID, suppliedTimestamp ? _edited : null, new DownloadOptions { Render = false, FaultTolerant = false }
		);

		// The page was read once, no update was announced and nothing was rewritten.
		Assert.That(changed, Is.Empty);
		Assert.That(transport.PageReads, Is.EqualTo(1));
		Assert.That(transport.OtherRequests, Is.Zero);
		Assert.That(notifications, Is.Zero);
		Assert.That(Tools.Json.WriteToString(_repository.Resources.GetPage(_pageID)), Is.EqualTo(before));
		AssertFilesUnchanged(body, BodyFiles());
		AssertFilesUnchanged(graph, GraphFiles());
	}

	/// <summary>
	/// A cover and an icon that the repository stores under its own address of a downloaded file do not count as changed when Notion sends a newly signed
	/// address of the same file.
	/// </summary>
	[Test]
	public async Task EquivalentLocalizedFileMetadataDoesNotCauseARefresh() {
		// The stored page names its cover and icon by the repository's address of the file, and Notion sends a newly signed address of that file.
		await AddCachedPage();
		var localUrl = LocalNotionRenderLink.GenerateUrl(_fileID, RenderType.File);
		_cachedPage.Cover = new FilePageCover { File = new InternalFileInfo { Url = localUrl } };
		_cachedPage.Icon = new FilePageIcon { File = new InternalFileInfo { Url = localUrl } };
		_repository.Objects.Update(_cachedPage);
		var fresh = Clone(_cachedPage);
		var signedUrl = "https://prod-files-secure.s3.us-west-2.amazonaws.com/bucket/" + _fileID + "/illustration.svg?renewed=1";
		((FilePageCover)fresh.Cover).File.Url = signedUrl;
		((FilePageIcon)fresh.Icon).File.Url = signedUrl;
		var transport = new PageOnlyTransport(fresh);

		// The pull changes nothing, and the stored page keeps the repository's address.
		var changed = await new StandardSyncOrchestrator(transport.CreateGateway(), _repository).DownloadPageAsync(_pageID, options: new DownloadOptions { Render = false });
		Assert.That(changed, Is.Empty);
		Assert.That(transport.OtherRequests, Is.Zero);
		Assert.That(((FilePageCover)((Page)_repository.Objects.Get(_pageID)).Cover).File.Url, Is.EqualTo(localUrl));
	}

	/// <summary>
	/// A new icon on a page whose parent and edit time are the same refreshes the page itself, without another request and without touching its body.
	/// </summary>
	[Test]
	public async Task SameParentMetadataChangeRefreshesOnlyThePageHeader() {
		// Notion returns the cached page with a new icon, under the same parent and with the same edit time.
		await AddCachedPage(nativeChild: true);
		var body = BodyFiles();
		var fresh = Clone(_cachedPage);
		fresh.Icon = new EmojiPageIcon { Emoji = "🔧" };
		var transport = new PageOnlyTransport(fresh);

		// The page counts as changed and has the icon as its thumbnail, and the files of its body are as they were.
		var changed = await new StandardSyncOrchestrator(transport.CreateGateway(), _repository).DownloadPageAsync(_pageID, _edited, new DownloadOptions { Render = false });
		Assert.That(changed.OfType<LocalNotionPage>().Select(page => page.ID), Is.EqualTo(new[] { _pageID }));
		Assert.That(_repository.Resources.GetPage(_pageID).Thumbnail.Data, Is.EqualTo("🔧"));
		Assert.That(transport.OtherRequests, Is.Zero);
		AssertFilesUnchanged(body, BodyFiles());
	}

	/// <summary>
	/// A page whose properties alone changed keeps its width, text size and font and the positions of its cover. Only the private API tells
	/// them, and a pull asks it when it reads the body, which such a change does not fetch again. An ordinary pull and a fast pull of the page
	/// do the same.
	/// </summary>
	[Test]
	public async Task PropertyChangeKeepsHowNotionPresentsThePage([Values] bool fast) {
		// The repository holds the page as a pull with the private API left it. The official API returns it without one of its properties.
		await AddCachedPage();
		_cachedPage.SpaceId = "5b1d2c3e-0000-4000-8000-000000000001";
		_cachedPage.Format = new PageFormat { FullWidth = true, SmallText = true, Font = "serif", CoverPosition = 0.4, CardCoverPosition = 0.7 };
		_repository.Objects.Update(_cachedPage);
		var transport = new PageOnlyTransport(Page(new DatasourceParent { DataSourceId = _dataSourceID, DatabaseId = _databaseID }));

		// The page is pulled with the edit time that it had, and the repository is opened again.
		SyncOrchestratorBase orchestrator = fast
			? new FastSyncOrchestrator(transport.CreateGateway(), _repository)
			: new StandardSyncOrchestrator(transport.CreateGateway(), _repository);
		await orchestrator.DownloadPageAsync(_pageID, _edited, new DownloadOptions { Render = false, FaultTolerant = false });
		await _repository.SaveAsync();
		_repository.Dispose();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.Open(_root);

		// The property is gone and only the page itself was read. What the private API had told of the page is as it was.
		var stored = (Page)_repository.Objects.Get(_pageID);
		Assert.That(stored.Properties.Keys, Is.EqualTo(new[] { "title" }));
		Assert.That(transport.OtherRequests, Is.Zero);
		Assert.That(stored.SpaceId, Is.EqualTo(_cachedPage.SpaceId));
		Assert.That(JsonConvert.SerializeObject(stored.Format), Is.EqualTo(JsonConvert.SerializeObject(_cachedPage.Format)));
	}

	/// <summary>
	/// A page that its author left as Notion presents every page has a workspace and no format. A change of its properties alone keeps the
	/// workspace and gives it no format.
	/// </summary>
	[Test]
	public async Task PropertyChangeKeepsTheWorkspaceOfAPageWithoutAFormat([Values] bool fast) {
		// The repository holds the page with its workspace and without a format. The official API returns it without one of its properties.
		await AddCachedPage();
		_cachedPage.SpaceId = "5b1d2c3e-0000-4000-8000-000000000001";
		_cachedPage.Format = null;
		_repository.Objects.Update(_cachedPage);
		var transport = new PageOnlyTransport(Page(new DatasourceParent { DataSourceId = _dataSourceID, DatabaseId = _databaseID }));

		// The page is pulled with the edit time that it had, and the repository is opened again.
		SyncOrchestratorBase orchestrator = fast
			? new FastSyncOrchestrator(transport.CreateGateway(), _repository)
			: new StandardSyncOrchestrator(transport.CreateGateway(), _repository);
		await orchestrator.DownloadPageAsync(_pageID, _edited, new DownloadOptions { Render = false, FaultTolerant = false });
		await _repository.SaveAsync();
		_repository.Dispose();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.Open(_root);

		// The property is gone, the workspace is as it was and the page still has no format.
		var stored = (Page)_repository.Objects.Get(_pageID);
		Assert.That(stored.Properties.Keys, Is.EqualTo(new[] { "title" }));
		Assert.That(transport.OtherRequests, Is.Zero);
		Assert.That(stored.SpaceId, Is.EqualTo("5b1d2c3e-0000-4000-8000-000000000001"));
		Assert.That(stored.Format, Is.Null);
	}

	/// <summary>An update with a page that has no name is refused before any update is announced, and the stored page stays as it was.</summary>
	[Test]
	public async Task InvalidReplacementIsRejectedBeforeAnyUpdateNotification() {
		// A copy of the stored page with an empty name is offered as its replacement.
		var stored = await AddCachedPage();
		var incoming = Clone(stored);
		incoming.Name = "";
		var notifications = 0;
		_repository.Resources.Updating += _ => notifications++;
		Assert.That(() => _repository.Resources.Update(incoming), Throws.InvalidOperationException);
		Assert.That(notifications, Is.Zero);
		Assert.That(_repository.Resources.GetPage(_pageID).Name, Is.EqualTo(stored.Name));
	}

	/// <summary>
	/// An update of a page that gains, loses, changes or never had CMS properties retires the item of its old address, adds the item of its new address
	/// when it has one, and leaves an unrelated item of the website alone.
	/// </summary>
	[TestCase(false, false)]
	[TestCase(false, true)]
	[TestCase(true, false)]
	[TestCase(true, true)]
	public async Task ResourceUpdatesHandleEveryCmsMembershipTransition(bool hadCms, bool hasCms) {
		// The page is cached with or without CMS properties, beside an item of the website that it has no part in.
		var stored = await AddCachedPage(published: hadCms);
		var unrelated = "unrelated";
		_repository.AddOrUpdateCMSItem(new CMSItem { Slug = unrelated, Parts = [_parentID], ItemType = CMSItemType.Page, Dirty = false });

		// The page is updated with a copy that has CMS properties at another address, or none.
		var incoming = Clone(stored);
		incoming.CMSProperties = hasCms
			? new CMSProperties {
				PageType = CMSPageType.Page, Status = CMSPageStatus.Published, Root = "Services", CustomSlug = "services/refreshed", Tags = [], Themes = []
			}
			: null;
		_repository.Resources.Update(incoming);

		// The website has the new address exactly when the copy had CMS properties, the old address is gone and the unrelated item is untouched.
		Assert.That(_repository.ContainsCmsItem("services/refreshed"), Is.EqualTo(hasCms));
		Assert.That(_repository.ContainsCmsItem("services/ai-services"), Is.False, "Only the old membership is retired when it changes or disappears.");
		Assert.That(_repository.GetCMSItem(unrelated).Parts, Is.EqualTo(new[] { _parentID }));
		Assert.That(_repository.GetCMSItem(unrelated).Dirty, Is.False);
		if (hasCms)
			Assert.That(_repository.GetCMSItem("services/refreshed").Parts, Is.EqualTo(new[] { _pageID }));
	}

	/// <summary>
	/// The preview of a bookmark is fetched once within a pull and again by the next pull, is saved with the page, and is rendered from what was saved.
	/// </summary>
	[Test]
	public async Task BookmarksRefreshEachPullAndPersistWithoutChangingTheNotionBody() {
		// The cached page gets a bookmark block, and the orchestrator gets a builder that counts the previews it is asked for.
		await AddCachedPage();
		var block = new BookmarkBlock { Id = Guid.NewGuid().ToString(), Bookmark = new() { Url = "https://example.test/preview" } };
		_repository.Objects.Create(block);
		var graph = _repository.Graphs.Get(_pageID);
		graph.Children = graph.Children.Append(new NotionObjectGraph { ObjectID = block.Id }).ToArray();
		_repository.Graphs.Update(graph);
		var builder = new PreviewBuilder();
		var sync = new StandardSyncOrchestrator(new PageOnlyTransport(Clone(_cachedPage)).CreateGateway(), _repository, builder);
		var options = new DownloadOptions { Render = false, FaultTolerant = false };

		// Two downloads inside one pull ask for the preview once, and a download after that pull asks for it again.
		using (sync.BeginPull()) {
			await sync.DownloadPageAsync(_pageID, options: options);
			await sync.DownloadPageAsync(_pageID, options: options);
			Assert.That(builder.Calls, Is.EqualTo(1));
		}
		await sync.DownloadPageAsync(_pageID, options: options);
		Assert.That(builder.Calls, Is.EqualTo(2));
		Assert.That(_repository.Resources.GetPage(_pageID).Bookmarks.Single().Title, Is.EqualTo("Preview 2"));

		// The page keeps the second preview across a save and a reopen, and its model is built from it without asking again.
		await _repository.SaveAsync();
		_repository.Dispose();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.Open(_root);
		var page = _repository.Resources.GetPage(_pageID);
		Assert.That(page.Bookmarks.Single().Summary, Is.EqualTo("Stored description"));
		var model = new NotionRenderModelBuilder(_repository).Build(page, _repository.Graphs.Get(_pageID), _repository.Objects.Load(graph), _root);
		var bookmark = model.Children.OfType<Sphere10.Framework.Web.VisualRenderer.Bookmark>().Single();
		Assert.That(bookmark.Title, Is.EqualTo("Preview 2"));
		Assert.That(bookmark.Description, Is.EqualTo("Stored description"));
		Assert.That(builder.Calls, Is.EqualTo(2), "Projection reads persisted data without another fetch.");
	}

	/// <summary>
	/// Checks that the objects of a stored page are read when its graph names one of them twice, as the graph of a page with a synced block
	/// and a copy of it does. A pull reads them so before it pulls such a page again.
	/// </summary>
	[Test]
	public async Task AnObjectThatAGraphNamesTwiceIsReadOnce() {
		// The cached page gets two blocks that show the same paragraph beneath them.
		await AddCachedPage();
		var shared = new ParagraphBlock { Id = Guid.NewGuid().ToString(), Paragraph = new() { RichText = [Run("Shown twice.")] } };
		var holders = new[] { new ParagraphBlock { Id = Guid.NewGuid().ToString(), Paragraph = new() }, new ParagraphBlock { Id = Guid.NewGuid().ToString(), Paragraph = new() } };
		foreach (var block in holders.Append(shared))
			_repository.Objects.Create(block);
		var graph = _repository.Graphs.Get(_pageID);
		graph.Children = graph.Children
			.Concat(holders.Select(holder => new NotionObjectGraph { ObjectID = holder.Id, Children = [new NotionObjectGraph { ObjectID = shared.Id }] }))
			.ToArray();
		_repository.Graphs.Update(graph);

		// Every object is there once.
		var objects = _repository.Objects.Load(graph);
		Assert.That(objects.Keys, Is.Unique);
		Assert.That(objects.Keys, Is.SupersetOf(holders.Append(shared).Select(block => block.Id)));
	}

	/// <summary>Stores the page as an earlier pull left it, with a paragraph and an image as its body, the file of the image and an HTML render.</summary>
	/// <param name="nativeChild">True to cache the page under the section instead of the data source.</param>
	/// <param name="published">False to cache the page without CMS properties.</param>
	private async Task<LocalNotionPage> AddCachedPage(bool nativeChild = false, bool published = true) {
		// The Notion objects and their graph come first, then the resource with its file and its render.
		_cachedPage = Page(nativeChild ? new PageParent { PageId = _parentID } : new DatasourceParent { DataSourceId = _dataSourceID, DatabaseId = _databaseID });
		if (!nativeChild)
			_cachedPage.Properties["old datasource property"] = new RichTextPropertyValue { RichText = [Run("Old value")] };
		var paragraph = new ParagraphBlock {
			Id = Guid.NewGuid().ToString(), Parent = new PageParent { PageId = _pageID }, Paragraph = new() { RichText = [Run("Preserve technical body.")] }
		};
		var image = new ImageBlock {
			Id = Guid.NewGuid().ToString(), Parent = new PageParent { PageId = _pageID },
			Image = new UploadedFile { File = new() { Url = LocalNotionRenderLink.GenerateUrl(_fileID, RenderType.File) } }
		};
		_repository.Objects.Create(_cachedPage);
		_repository.Objects.Create(paragraph);
		_repository.Objects.Create(image);
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = _pageID, Children = [new() { ObjectID = paragraph.Id }, new() { ObjectID = image.Id }] });
		var local = LocalNotionHelper.ParsePage(_cachedPage);
		local.ParentResourceID = nativeChild ? _parentID : _dataSourceID;
		local.LastSyncedOn = _edited.AddMinutes(10);
		local.Keywords = ["technical", "body"];
		local.CMSProperties = !published ? null : new CMSProperties {
			PageType = CMSPageType.Page, Status = CMSPageStatus.Published, Root = "Services", CustomSlug = "services/ai-services",
			Tags = nativeChild ? [Constants.TagHideEmbeddedPages] : [Constants.TagHideHeader],
			Themes = nativeChild ? null : ["h3_typed", "h3_color_aux", "color_text_aux_primary", "cms_article_navigation"]
		};
		_repository.Resources.Create(local);
		_repository.Resources.Create(LocalNotionFile.Parse(_fileID, "illustration.svg", _pageID, "image/svg+xml"));
		var temporary = Path.Combine(_root, "fixture-body.tmp");
		await File.WriteAllTextAsync(temporary, "Preserve cached file bytes.");
		_repository.Resources.ImportRender(_fileID, RenderType.File, temporary);
		await File.WriteAllTextAsync(temporary, "<main>Preserve previous render until normal generation.</main>");
		_repository.Resources.ImportRender(_pageID, RenderType.HTML, temporary);
		await _repository.SaveAsync();
		return local;
	}

	private Page Page(IParentOfPage parent) => new() {
		Id = _pageID, Parent = parent, CreatedTime = _edited.AddDays(-1), LastEditedTime = _edited,
		Properties = new Dictionary<string, PropertyValue> { ["title"] = new TitlePropertyValue { Title = [Run("AI Services")] } }
	};

	private static RichTextText Run(string text) => new() { PlainText = text, Text = new() { Content = text } };

	private static T Clone<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));

	private Dictionary<string, byte[]> BodyFiles()
		=> Directory.EnumerateFiles(
			_repository.Paths.GetInternalResourceFolderPath(InternalResourceType.Objects, FileSystemPathType.Absolute), "*.json", SearchOption.AllDirectories
		)
		.Where(path => Tools.Json.ReadFromFile<IObject>(path).Id != _pageID)
		.ToDictionary(path => path, File.ReadAllBytes);

	private Dictionary<string, byte[]> GraphFiles()
		=> Directory.EnumerateFiles(
			_repository.Paths.GetInternalResourceFolderPath(InternalResourceType.Graphs, FileSystemPathType.Absolute), "*.json", SearchOption.AllDirectories
		)
		.ToDictionary(path => path, File.ReadAllBytes);

	private static void AssertFilesUnchanged(Dictionary<string, byte[]> before, Dictionary<string, byte[]> after) {
		Assert.That(after.Keys, Is.EquivalentTo(before.Keys));
		foreach (var pair in before)
			Assert.That(after[pair.Key], Is.EqualTo(pair.Value), "Unchanged cached payload: " + pair.Key);
	}

	#region Inner Types
	private sealed class PreviewBuilder : IBookmarkBuilder {
		public int Calls { get; private set; }
		public Task<LocalNotionBookmark> Build(string url, CancellationToken cancellationToken = default) {
			Calls++;
			return Task.FromResult(new LocalNotionBookmark { Url = url, Title = "Preview " + Calls, Summary = "Stored description" });
		}
	}

	private sealed class PageOnlyTransport : NotionFixtureTransport {
		private readonly Page _page;
		public PageOnlyTransport(Page page) => _page = page;
		public int PageReads { get; private set; }
		public int OtherRequests { get; private set; }

		protected override Task<object> AnswerGetAsync(string uri, CancellationToken cancellationToken) {
			cancellationToken.ThrowIfCancellationRequested();
			if (uri == "/v1/pages/" + _page.Id) {
				PageReads++;
				return Answer(Clone(_page));
			}
			OtherRequests++;
			throw new InvalidOperationException("Unchanged body must not require another request: " + uri);
		}
	}
	#endregion
}
