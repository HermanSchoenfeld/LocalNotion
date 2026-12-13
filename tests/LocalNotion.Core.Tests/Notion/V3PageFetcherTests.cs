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
using System.Threading.Tasks;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// The content of a page as a gateway with a client of Notion's private API reads it. The official API reads the page and its blocks, and
/// the records of the private API add what only they tell: the version and workspace of each block, how Notion presents the page and its
/// blocks, the preview of a bookmark, the wrapping of a code block and the columns of a table.
/// </summary>
[TestFixture]
[Category("Unit")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.All)]
public class V3PageFetcherTests {
	private const string Space = "5b1d2c3e-0000-4000-8000-000000000001";
	private static readonly DateTime Edited = new(2026, 12, 8, 9, 15, 0, DateTimeKind.Utc);
	private readonly NotionWorkspaceFixture _workspace = new();
	private readonly PrivateNotionFixture _records = new();
	private readonly List<string> _warnings = new();
	private readonly string _page = Id();
	private readonly string _paragraph = Id();
	private readonly string _image = Id();
	private readonly string _bookmark = Id();
	private readonly string _code = Id();
	private readonly string _table = Id();
	private readonly string _toggle = Id();
	private readonly string _nested = Id();

	[SetUp]
	public void SetUp() {
		// A page with one block of each kind that the private API adds to, and a paragraph inside a toggle.
		_workspace.AddPage(_page, Edited);
		_workspace.SetBody(
			_page,
			new ParagraphBlock { Id = _paragraph, Paragraph = new() { RichText = [] } },
			new ImageBlock { Id = _image, Image = new ExternalFile { External = new() { Url = "https://example.invalid/diagram.png" } } },
			new BookmarkBlock { Id = _bookmark, Bookmark = new() { Url = "https://example.invalid/article", Caption = [] } },
			new CodeBlock { Id = _code, Code = new() { RichText = [], Language = "csharp" } },
			new TableBlock { Id = _table, Table = new() { TableWidth = 2 } },
			new ToggleBlock { Id = _toggle, HasChildren = true, Toggle = new() { RichText = [] } }
		);
		_workspace.SetBody(_toggle, new ParagraphBlock { Id = _nested, Paragraph = new() { RichText = [] } });
	}

	/// <summary>A page takes its workspace and how Notion presents it from its record.</summary>
	[Test]
	public async Task APageTellsHowNotionPresentsIt() {
		// The page is full width with small text in a serif font, and its cover is moved down.
		_records.SetBlock(_page, 12, Edited, json: Record("""{ "page_full_width": true, "page_small_text": true, "page_font": "serif", "page_cover_position": 0.4, "card_cover_position": 0.7 }"""));
		var content = await FetchContent();

		// The page says so. Its version is not taken from here, because the page was read before its record.
		Assert.That(content.Page.SpaceId, Is.EqualTo(Space));
		Assert.That(content.Page.Format.FullWidth, Is.True);
		Assert.That(content.Page.Format.SmallText, Is.True);
		Assert.That(content.Page.Format.Font, Is.EqualTo("serif"));
		Assert.That(content.Page.Format.CoverPosition, Is.EqualTo(0.4));
		Assert.That(content.Page.Format.CardCoverPosition, Is.EqualTo(0.7));
		Assert.That(content.Page.Version, Is.Null);
	}

	/// <summary>A block takes its version, its workspace and its size and alignment from its record, at any depth of the page.</summary>
	[Test]
	public async Task ABlockTellsItsVersionAndHowNotionPresentsIt() {
		// An image that Notion shows 320 wide and centred, and a paragraph inside the toggle.
		_records.SetBlock(_image, 31, Edited, json: Record("""
			{ "block_width": 320, "block_height": 180, "block_aspect_ratio": 0.5625, "block_full_width": false, "block_page_width": true,
			  "block_preserve_scale": true, "block_alignment": "center", "display_source": "https://example.invalid/diagram.png" }
			"""));
		_records.SetBlock(_nested, 8, Edited, json: Record("{}"));
		var content = await FetchContent();

		// The image has every member of its format.
		var image = (ImageBlock)content.Objects[_image];
		Assert.That(image.Version, Is.EqualTo(31));
		Assert.That(image.SpaceId, Is.EqualTo(Space));
		Assert.That(image.Format.Width, Is.EqualTo(320));
		Assert.That(image.Format.Height, Is.EqualTo(180));
		Assert.That(image.Format.AspectRatio, Is.EqualTo(0.5625));
		Assert.That(image.Format.FullWidth, Is.False);
		Assert.That(image.Format.PageWidth, Is.True);
		Assert.That(image.Format.PreserveScale, Is.True);
		Assert.That(image.Format.Alignment, Is.EqualTo("center"));
		Assert.That(image.Format.DisplaySource, Is.EqualTo("https://example.invalid/diagram.png"));

		// The nested paragraph has its version, and no format because its record tells none.
		var nested = (ParagraphBlock)content.Objects[_nested];
		Assert.That(nested.Version, Is.EqualTo(8));
		Assert.That(nested.Format, Is.Null);
	}

	/// <summary>A bookmark takes the title, description, icon and cover of the page it links to, which the official API leaves out.</summary>
	[Test]
	public async Task ABookmarkTellsThePreviewThatNotionShows() {
		// The record holds the preview that Notion fetched when the bookmark was made.
		_records.SetBlock(_bookmark, 4, Edited, json: """
			{ "space_id": "5b1d2c3e-0000-4000-8000-000000000001",
			  "properties": { "title": [["An article"]], "description": [["What it is "], ["about", [["b"]]]], "link": [["https://example.invalid/article"]] },
			  "format": { "bookmark_icon": "https://example.invalid/favicon.ico", "bookmark_cover": "https://example.invalid/cover.png" } }
			""");
		var content = await FetchContent();

		// The bookmark keeps its address and gains the preview.
		var bookmark = ((BookmarkBlock)content.Objects[_bookmark]).Bookmark;
		Assert.That(bookmark.Url, Is.EqualTo("https://example.invalid/article"));
		Assert.That(bookmark.Title, Is.EqualTo("An article"));
		Assert.That(bookmark.Description, Is.EqualTo("What it is about"));
		Assert.That(bookmark.IconUrl, Is.EqualTo("https://example.invalid/favicon.ico"));
		Assert.That(bookmark.CoverUrl, Is.EqualTo("https://example.invalid/cover.png"));
	}

	/// <summary>A code block tells whether Notion wraps its lines.</summary>
	[TestCase(true)]
	[TestCase(false)]
	public async Task ACodeBlockTellsWhetherItWraps(bool wraps) {
		_records.SetBlock(_code, 4, Edited, json: Record(wraps ? """{ "code_wrap": true }""" : """{ "code_wrap": false }"""));
		var content = await FetchContent();
		Assert.That(((CodeBlock)content.Objects[_code]).Code.Wrap, Is.EqualTo(wraps));
	}

	/// <summary>A table tells the width and colour of its columns, in their order. A column that Notion gives no format has neither.</summary>
	[Test]
	public async Task ATableTellsItsColumns() {
		// Two columns, of which only the second has a format.
		_records.SetBlock(_table, 4, Edited, json: Record("""
			{ "table_block_column_order": ["aaaa", "bbbb"], "table_block_column_format": { "bbbb": { "width": 240, "color": "blue_background" } } }
			"""));
		var content = await FetchContent();

		// Both columns are there, in order.
		var columns = ((TableBlock)content.Objects[_table]).Table.Columns;
		Assert.That(columns, Has.Length.EqualTo(2));
		Assert.That(columns[0].Width, Is.Null);
		Assert.That(columns[0].Color, Is.Null);
		Assert.That(columns[1].Width, Is.EqualTo(240));
		Assert.That(columns[1].Color, Is.EqualTo("blue_background"));
	}

	/// <summary>A block without a record is as the official API returned it.</summary>
	[Test]
	public async Task ABlockWithoutARecordIsLeftAsItIs() {
		// Only the image has a record.
		_records.SetBlock(_image, 31, Edited, json: Record("""{ "block_width": 320 }"""));
		var content = await FetchContent();

		// Every block is there, and the others carry nothing of the private API.
		Assert.That(content.Objects.Keys, Is.EquivalentTo(new[] { _page, _paragraph, _image, _bookmark, _code, _table, _toggle, _nested }));
		var paragraph = (ParagraphBlock)content.Objects[_paragraph];
		Assert.That(paragraph.Version, Is.Null);
		Assert.That(paragraph.SpaceId, Is.Null);
		Assert.That(paragraph.Format, Is.Null);
		Assert.That(((BookmarkBlock)content.Objects[_bookmark]).Bookmark.Title, Is.Null);
		Assert.That(((TableBlock)content.Objects[_table]).Table.Columns, Is.Null);
	}

	/// <summary>
	/// The records are read before the content and in one call that asks for nothing but the records: no rows of databases, no signed
	/// addresses of files and no related pages.
	/// </summary>
	[Test]
	public async Task TheRecordsOfThePageAreReadAloneAndBeforeItsContent() {
		// Every call and request is noted in the order it arrives.
		var order = new List<string>();
		_records.Calling = order.Add;
		_workspace.Requesting = order.Add;
		await FetchContent();

		// The private API is asked once, first, and for the records only. The page itself was read before either.
		Assert.That(order.Skip(1).First(), Is.EqualTo(nameof(PrivateNotionFixture.GetPageAsync)));
		Assert.That(order.Count(entry => entry == nameof(PrivateNotionFixture.GetPageAsync)), Is.EqualTo(1));
		Assert.That(_records.PageRequests, Is.EqualTo(new[] { _page }));
		var options = _records.PageOptions.Single();
		Assert.That(options.FetchCollections, Is.False);
		Assert.That(options.SignFileUrls, Is.False);
		Assert.That(options.FetchRelationPages, Is.False);
	}

	/// <summary>A private API that fails is reported, and the page is read as the official API returns it.</summary>
	[Test]
	public async Task AFailingPrivateApiStillReadsThePage() {
		// The token of the private API has expired.
		_records.SetBlock(_image, 31, Edited, json: Record("""{ "block_width": 320 }"""));
		_records.Failure = new InvalidOperationException("The token has expired.");
		var content = await FetchContent();

		// The content is whole and undecorated, and the failure is a warning that names the page.
		Assert.That(content.Objects, Has.Count.EqualTo(8));
		Assert.That(((ImageBlock)content.Objects[_image]).Format, Is.Null);
		Assert.That(_warnings, Has.Count.EqualTo(1));
		Assert.That(_warnings[0], Does.Contain(_page).And.Contain("The token has expired."));
	}

	/// <summary>A gateway without a client of the private API says so, and reads the page through the official API alone.</summary>
	[Test]
	public async Task WithoutAPrivateClientThePageIsReadThroughTheOfficialApiAlone() {
		var gateway = _workspace.CreateGateway();
		var content = await gateway.Pages.FetchContentAsync(await gateway.Pages.FetchPageAsync(_page));
		Assert.That(gateway.UsesPrivateApi, Is.False);
		Assert.That(content.Objects, Has.Count.EqualTo(8));
		Assert.That(_records.Calls, Is.Zero);
	}

	// Reads the page and then its content, as a pull does.
	private async Task<NotionPageContent> FetchContent() {
		var gateway = new NotionGateway(_workspace.CreateClient(), _records, new ActionLogger(_ => { }, _ => { }, _warnings.Add, _ => { }));
		Assert.That(gateway.UsesPrivateApi, Is.True);
		return await gateway.Pages.FetchContentAsync(await gateway.Pages.FetchPageAsync(_page));
	}

	// The members of a record of this workspace with a format, as Notion writes them.
	private static string Record(string format)
		=> "{ \"space_id\": \"" + Space + "\", \"format\": " + format + " }";

	private static string Id()
		=> Guid.NewGuid().ToString();
}
