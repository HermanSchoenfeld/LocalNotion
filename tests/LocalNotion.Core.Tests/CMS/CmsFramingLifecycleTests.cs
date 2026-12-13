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
using System.Threading.Tasks;
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

[TestFixture]
[Category("Integration")]
[Parallelizable(ParallelScope.Children)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class CmsFramingLifecycleTests {
	private string _fixtureRoot;
	private CMSLocalNotionRepository _repository;

	/// <summary>Creates a repository that publishes a website whose CMS database has no page yet.</summary>
	[SetUp]
	public async Task SetUp() {
		// The repository holds the database of its website as a pull stores it, in a folder of its own.
		_fixtureRoot = Path.Combine(Path.GetTempPath(), "localnotion-cms-framing-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_fixtureRoot);
		var databaseId = Guid.NewGuid().ToString();
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_fixtureRoot, cmsDatabaseID: databaseId);
		_repository.Objects.Create(new Database { Id = databaseId, Title = [Text("CMS")], Description = [], Parent = new WorkspaceParent() });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = databaseId });
		_repository.Resources.Create(
			new LocalNotionDatabase { ID = databaseId, PrimaryDataSourceID = Guid.NewGuid().ToString(), Name = "cms", Title = "CMS", Keywords = [] }
		);
	}

	[TearDown]
	public void TearDown() {
		_repository?.Dispose();
		if (!Directory.Exists(_fixtureRoot))
			return;
		var expectedParent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
		Assert.That(Path.GetDirectoryName(Path.GetFullPath(_fixtureRoot)), Is.EqualTo(expectedParent));
		Assert.That(Path.GetFileName(_fixtureRoot), Does.StartWith("localnotion-cms-framing-"));
		Directory.Delete(_fixtureRoot, recursive: true);
	}

	[Test]
	public void GalleryInternalTagsRestoreParentHeaderRegardlessOfDownloadOrder([Values] bool internalFirst) {
		// A header at the root, and a gallery of two cards whose internal page asks for the header of its parent and arrives before or after the cards.
		var header = AddPage(CMSPageType.Header, "");
		if (internalFirst)
			AddPage(CMSPageType.Internal, "catalogue", tags: [Constants.TagUseParentHeader]);
		var firstCard = AddPage(CMSPageType.Gallery, "catalogue/first");
		AddPage(CMSPageType.Gallery, "catalogue/second");
		if (!internalFirst)
			AddPage(CMSPageType.Internal, "catalogue", tags: [Constants.TagUseParentHeader]);

		// The gallery has the header in either order, and its tag gives the header to none of its cards.
		var gallery = _repository.CMSDatabase.GetContent("catalogue");
		Assert.That(gallery.Type, Is.EqualTo(CMSContentType.Gallery));
		Assert.That(gallery.Header, Is.SameAs(header));
		Assert.That(_repository.GetCMSItem("catalogue").HeaderID, Is.EqualTo(header.ID));
		Assert.That(
			_repository.GetCMSItem(firstCard.CMSProperties.CustomSlug).HeaderID, Is.Null,
			"A container's own control tag must not change an untagged card's framing."
		);
	}

	/// <summary>
	/// Removing a framing page clears it from every item that names it and marks those items dirty. That includes an item whose content the website no
	/// longer has, which keeps its part and its rendered file.
	/// </summary>
	[Test]
	public void RemovingFramingClearsReferencesWhenCmsContentIsMissing(
		[Values(CMSPageType.Header, CMSPageType.NavBar, CMSPageType.Footer, CMSPageType.Internal)] CMSPageType framingType,
		[Values] bool hiddenContent
	) {
		// An article with a framing page at its address, an unrelated article, and an item that names the framing page although the website has no
		// content for it.
		var article = AddPage(CMSPageType.Page, "docs/article");
		AddPage(CMSPageType.Page, "other/article");
		var framing = AddPage(framingType, "docs/article");
		var staleItem = AddStaleItem(framingType, framing.ID, hiddenContent);
		var articleItem = _repository.GetCMSItem(article.CMSProperties.CustomSlug);
		var unrelatedItem = _repository.GetCMSItem("other/article");
		articleItem.Dirty = false;
		unrelatedItem.Dirty = false;
		Assert.That(articleItem.ReferencesResource(framing.ID), Is.True);
		Assert.That(_repository.CMSDatabase.GetContent(staleItem.Slug), Is.Null);

		// The framing page is removed.
		Assert.That(() => _repository.Resources.Delete(framing.ID, false), Throws.Nothing);

		// Both items that named it are cleared and dirty, the item without content keeps its part and its file, and the unrelated item stays clean.
		Assert.That(_repository.Resources.Contains(framing.ID), Is.False);
		Assert.That(articleItem.ReferencesResource(framing.ID), Is.False);
		Assert.That(articleItem.Dirty, Is.True);
		Assert.That(staleItem.ReferencesResource(framing.ID), Is.False, "A missing content node must not retain a removed framing resource.");
		Assert.That(staleItem.Dirty, Is.True);
		Assert.That(_repository.GetCMSItem(staleItem.Slug), Is.SameAs(staleItem), "Framing maintenance must preserve content until its normal lifecycle handles it.");
		Assert.That(staleItem.Parts, Has.Length.EqualTo(1));
		Assert.That(File.ReadAllText(Path.Combine(_fixtureRoot, staleItem.RenderPath)), Is.EqualTo("existing published content"));
		Assert.That(unrelatedItem.Dirty, Is.False, "Changing framing at another slug must not dirty unrelated content.");
	}

	[Test]
	public void AddingFramingUpdatesValidContentWhenAnotherCmsItemIsMissing(
		[Values(CMSPageType.Header, CMSPageType.NavBar, CMSPageType.Footer, CMSPageType.Internal)] CMSPageType framingType,
		[Values] bool hiddenContent
	) {
		// An article, an unrelated article, and an item without content that names a framing page which the repository does not hold.
		var article = AddPage(CMSPageType.Page, "docs/article");
		AddPage(CMSPageType.Page, "other/article");
		var staleReference = Guid.NewGuid().ToString();
		var staleItem = AddStaleItem(framingType, staleReference, hiddenContent);
		var articleItem = _repository.GetCMSItem(article.CMSProperties.CustomSlug);
		var unrelatedItem = _repository.GetCMSItem("other/article");
		articleItem.Dirty = false;
		unrelatedItem.Dirty = false;
		LocalNotionPage framing = null;

		// A framing page is added at the address of the article.
		Assert.That(() => framing = AddPage(framingType, "docs/article"), Throws.Nothing);

		// The article names the new page and is dirty, the item without content lost its reference and kept its file, and the unrelated item stays clean.
		Assert.That(articleItem.ReferencesResource(framing.ID), Is.True);
		Assert.That(articleItem.Dirty, Is.True);
		Assert.That(staleItem.ReferencesResource(staleReference), Is.False);
		Assert.That(staleItem.Dirty, Is.True);
		Assert.That(_repository.GetCMSItem(staleItem.Slug), Is.SameAs(staleItem));
		Assert.That(File.ReadAllText(Path.Combine(_fixtureRoot, staleItem.RenderPath)), Is.EqualTo("existing published content"));
		Assert.That(unrelatedItem.Dirty, Is.False);
	}

	/// <summary>
	/// A page under a framing page keeps its item of the website and its rendered file while the framing page is removed and added again, and names the
	/// framing page again afterwards.
	/// </summary>
	[Test]
	public void RefreshingFramingPreservesDescendantCmsItemWhileItsAncestryIsTemporarilyMissing(
		[Values(CMSPageType.Header, CMSPageType.NavBar, CMSPageType.Footer, CMSPageType.Internal)] CMSPageType framingType
	) {
		// A framing page with a page under it, whose item has a rendered file and names the framing page.
		var framing = AddPage(framingType, "home");
		var child = AddPage(CMSPageType.Page, "home/website-terms-of-use", parentId: framing.ID, tags: [Constants.TagUseParentHeader]);
		var item = _repository.GetCMSItem(child.CMSProperties.CustomSlug);
		item.RenderPath = "cms/child.html";
		Directory.CreateDirectory(Path.Combine(_fixtureRoot, "cms"));
		File.WriteAllText(Path.Combine(_fixtureRoot, item.RenderPath), "existing child output");
		Assert.That(item.ReferencesResource(framing.ID), Is.True);

		// The framing page is removed.
		Assert.That(() => _repository.Resources.Delete(framing.ID, false), Throws.Nothing);

		// The page under it keeps its item, its part and its file, although the website has no content for it and it no longer names the framing page.
		Assert.That(_repository.Resources.Contains(child.ID), Is.True);
		Assert.That(_repository.CMSDatabase.GetContent(item.Slug), Is.Null, "Removing the parent temporarily detaches its descendant from the CMS database.");
		Assert.That(_repository.GetCMSItem(item.Slug), Is.SameAs(item));
		Assert.That(item.Parts, Is.EqualTo(new[] { child.ID }));
		Assert.That(item.ReferencesResource(framing.ID), Is.False);
		Assert.That(File.ReadAllText(Path.Combine(_fixtureRoot, item.RenderPath)), Is.EqualTo("existing child output"));
		item.Dirty = false;

		// The framing page is added again.
		Assert.That(() => _repository.Resources.Create(framing), Throws.Nothing);

		// The website has the content again, and the same item names the framing page, is dirty and still has its file.
		Assert.That(_repository.CMSDatabase.GetContent(item.Slug), Is.Not.Null);
		Assert.That(_repository.GetCMSItem(item.Slug), Is.SameAs(item));
		Assert.That(item.ReferencesResource(framing.ID), Is.True, "Refreshing the parent must restore framing before its descendant is rendered.");
		Assert.That(item.Dirty, Is.True);
		Assert.That(File.ReadAllText(Path.Combine(_fixtureRoot, item.RenderPath)), Is.EqualTo("existing child output"));
	}

	/// <summary>A header, menu, footer or Internal page that is not Published frames no page, as a page that is not Published is not on the website.</summary>
	[Test]
	public void UnpublishedFramingFramesNoPage(
		[Values(CMSPageType.Header, CMSPageType.NavBar, CMSPageType.Footer, CMSPageType.Internal)] CMSPageType framingType,
		[Values(CMSPageStatus.Draft, CMSPageStatus.QA, CMSPageStatus.Hidden)] CMSPageStatus status
	) {
		// An article listing with a framing page at its address that is not published.
		AddPage(CMSPageType.Page, "articles");
		var framing = AddPage(framingType, "articles", status);

		// The listing names no framing page.
		var item = _repository.GetCMSItem("articles");
		Assert.That(item.ReferencesResource(framing.ID), Is.False);
		Assert.That(new[] { item.HeaderID, item.MenuID, item.FooterID, item.InternalID }, Is.All.Null);
	}

	/// <summary>Hiding a framing page takes it off the pages that it framed, and publishing it again puts it back. Both mark those pages dirty.</summary>
	[Test]
	public void HidingFramingTakesItOffItsPages([Values(CMSPageType.Header, CMSPageType.NavBar, CMSPageType.Footer, CMSPageType.Internal)] CMSPageType framingType) {
		// An article listing framed by a published page.
		AddPage(CMSPageType.Page, "articles");
		var framing = AddPage(framingType, "articles");
		var item = _repository.GetCMSItem("articles");
		Assert.That(item.ReferencesResource(framing.ID), Is.True);
		item.Dirty = false;

		// The framing page is hidden.
		SetStatus(framing, CMSPageStatus.Hidden);

		// The listing no longer names it, and is dirty.
		Assert.That(item.ReferencesResource(framing.ID), Is.False);
		Assert.That(item.Dirty, Is.True);
		item.Dirty = false;

		// The framing page is published again, and the listing names it again.
		SetStatus(framing, CMSPageStatus.Published);
		Assert.That(item.ReferencesResource(framing.ID), Is.True);
		Assert.That(item.Dirty, Is.True);
	}

	/// <summary>
	/// A repository whose page still names a framing page that was hidden earlier, as one that an earlier build pulled does, takes it off that page when
	/// it is opened, and marks the page dirty so that the next pull or render renders it again.
	/// </summary>
	[Test]
	public async Task OpeningARepositoryTakesHiddenFramingOffItsPages([Values(CMSPageType.Header, CMSPageType.NavBar, CMSPageType.Footer)] CMSPageType framingType) {
		// An article listing that names a hidden framing page, saved as an earlier build left it.
		AddPage(CMSPageType.Page, "articles");
		var framing = AddPage(framingType, "articles", CMSPageStatus.Hidden);
		var item = _repository.GetCMSItem("articles");
		item.HeaderID = framingType == CMSPageType.Header ? framing.ID : null;
		item.MenuID = framingType == CMSPageType.NavBar ? framing.ID : null;
		item.FooterID = framingType == CMSPageType.Footer ? framing.ID : null;
		item.Dirty = false;
		_repository.UpdateCMSItem(item);
		await _repository.SaveAsync();
		_repository.Dispose();
		_repository = null;

		// The repository is opened again.
		await using var reopened = (CMSLocalNotionRepository)await LocalNotionRepository.Open(_fixtureRoot);

		// The listing no longer names the framing page and is dirty.
		var reopenedItem = reopened.GetCMSItem("articles");
		Assert.That(reopenedItem.ReferencesResource(framing.ID), Is.False);
		Assert.That(reopenedItem.Dirty, Is.True);
		Assert.That(reopened.RequiresSave, Is.True);
	}

	// Gives the page another status, as a pull that downloads its changed properties does.
	private void SetStatus(LocalNotionPage page, CMSPageStatus status) {
		var updated = Tools.Object.Clone(page);
		updated.CMSProperties.Status = status;
		_repository.Resources.Update(updated);
	}

	/// <summary>Adds a page of the website with its Notion object, under the database or under another page.</summary>
	private LocalNotionPage AddPage(CMSPageType pageType, string slug, CMSPageStatus status = CMSPageStatus.Published, string parentId = null, string[] tags = null) {
		// The Notion object and its graph are stored before the resource, as a pull stores them.
		parentId ??= _repository.CMSDatabaseID;
		var pageId = Guid.NewGuid().ToString();
		_repository.Objects.Create(new Page {
			Id = pageId,
			Parent = new PageParent { PageId = parentId },
			Properties = new Dictionary<string, PropertyValue> { ["Name"] = new TitlePropertyValue { Id = "title", Title = [Text("Home")] } }
		});
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = pageId });
		var page = new LocalNotionPage {
			ID = pageId,
			Name = "page-" + pageId,
			Title = "Home",
			ParentResourceID = parentId,
			Keywords = [],
			CMSProperties = new CMSProperties { PageType = pageType, Status = status, CustomSlug = slug, Themes = [], Tags = tags ?? [] }
		};
		_repository.Resources.Create(page);
		return page;
	}

	private CMSItem AddStaleItem(CMSPageType framingType, string framingId, bool hiddenContent) {
		var partId = hiddenContent ? AddPage(CMSPageType.Page, "stale/article", CMSPageStatus.Hidden).ID : Guid.NewGuid().ToString();
		var item = new CMSItem {
			ItemType = CMSItemType.Page,
			Slug = "stale/article",
			Title = "Stale article",
			Parts = [partId],
			HeaderID = framingType == CMSPageType.Header ? framingId : null,
			MenuID = framingType == CMSPageType.NavBar ? framingId : null,
			FooterID = framingType == CMSPageType.Footer ? framingId : null,
			InternalID = framingType == CMSPageType.Internal ? framingId : null,
			RenderPath = "cms/stale.html"
		};
		Directory.CreateDirectory(Path.Combine(_fixtureRoot, "cms"));
		File.WriteAllText(Path.Combine(_fixtureRoot, item.RenderPath), "existing published content");
		_repository.AddOrUpdateCMSItem(item);
		return item;
	}

	private static RichTextText Text(string text) => new() { PlainText = text, Text = new Text { Content = text } };
}
