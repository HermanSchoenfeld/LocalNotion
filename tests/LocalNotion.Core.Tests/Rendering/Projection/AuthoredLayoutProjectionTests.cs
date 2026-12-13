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
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

/// <summary>
/// What an author sized and placed in Notion, and the blocks that had no node before, as the renderer's model holds them. The sizes come from Notion's
/// own application, since the official API returns none of them, so a page pulled without them keeps the sizes the theme gives.
/// </summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.Children)]
public class AuthoredLayoutProjectionTests {

	/// <summary>An image keeps the width, the proportions, the alignment and the span its author gave it.</summary>
	[Test]
	public void MediaKeepsItsAuthoredSize() {
		// One image sized and centred, one that spans the window and one that was never sized.
		var sized = Image(new BlockFormat { Width = 336.4, AspectRatio = 0.5625, Alignment = "center" });
		var wide = Image(new BlockFormat { FullWidth = true, Height = 480 });
		var plain = Image(null);
		var media = Project(sized, wide, plain).Children.Cast<MediaBlock>().ToArray();
		Assert.That(media[0].Width, Is.EqualTo(336));
		Assert.That(media[0].AspectRatio, Is.EqualTo(0.5625));
		Assert.That(media[0].Alignment, Is.EqualTo(MediaAlignment.Center));
		Assert.That(media[0].Span, Is.EqualTo(MediaSpan.Natural));
		Assert.That(media[1].Span, Is.EqualTo(MediaSpan.FullWidth));
		Assert.That(media[1].Height, Is.EqualTo(480));
		Assert.That(media[2].Width, Is.Null);
		Assert.That(media[2].Height, Is.Null);
		Assert.That(media[2].AspectRatio, Is.Null);
		Assert.That(media[2].Alignment, Is.EqualTo(MediaAlignment.Default));
	}

	/// <summary>The cover of a page keeps the part of the image its author moved into view. Notion counts it from the bottom and the renderer from the top.</summary>
	[TestCase(1.0, 0.0)]
	[TestCase(0.25, 0.75)]
	[TestCase(0.0, 1.0)]
	public void TheCoverKeepsItsPosition(double notion, double expected) {
		var resource = Resource();
		var page = new Page { Id = resource.ID, Format = new PageFormat { CoverPosition = notion } };
		var document = new NotionRenderModelBuilder(Repository(resource)).Build(resource, Graph(page.Id), Objects(page), Path.GetTempPath());
		Assert.That(document.CoverPosition, Is.EqualTo(expected).Within(1e-9));
	}

	/// <summary>A page without a recorded cover position leaves it to the theme.</summary>
	[Test]
	public void ACoverWithoutAPositionIsLeftToTheTheme() {
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		Assert.That(new NotionRenderModelBuilder(Repository(resource)).Build(resource, Graph(page.Id), Objects(page), Path.GetTempPath()).CoverPosition, Is.Null);
	}

	/// <summary>A page keeps the width, the text size and the font its author gave the whole of it.</summary>
	/// <param name="fullWidth">Whether Notion shows the page as wide as the window, or null when its record says nothing.</param>
	/// <param name="smallText">Whether Notion shows the page in small text, or null when its record says nothing.</param>
	/// <param name="font">The font Notion names for the page, or null for its default.</param>
	/// <param name="expectedFont">The font the renderer's page has.</param>
	[TestCase(true, true, "serif", PageFont.Serif)]
	[TestCase(true, false, "mono", PageFont.Mono)]
	[TestCase(false, true, null, PageFont.Default)]
	[TestCase(null, null, " Serif ", PageFont.Serif)]
	[TestCase(null, null, "a_font_of_tomorrow", PageFont.Default)]
	public void ThePageKeepsItsFormat(bool? fullWidth, bool? smallText, string font, PageFont expectedFont) {
		// A page that the private API was read for, which its workspace shows.
		var resource = Resource();
		var page = new Page { Id = resource.ID, SpaceId = "a-workspace", Format = new PageFormat { FullWidth = fullWidth, SmallText = smallText, Font = font } };
		var document = new NotionRenderModelBuilder(Repository(resource)).Build(resource, Graph(page.Id), Objects(page), Path.GetTempPath());

		// Notion records the width only of a page that is full width, so a page whose record says nothing has the normal width.
		Assert.That(document.FullWidth, Is.EqualTo(fullWidth == true));
		Assert.That(document.SmallText, Is.EqualTo(smallText == true));
		Assert.That(document.Font, Is.EqualTo(expectedFont));
	}

	/// <summary>A page that was pulled without the private API has no format, and renders in the width, text size and font of its theme.</summary>
	[Test]
	public void APageWithoutAFormatIsLeftToTheTheme() {
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		var document = new NotionRenderModelBuilder(Repository(resource)).Build(resource, Graph(page.Id), Objects(page), Path.GetTempPath());
		Assert.That(document.FullWidth, Is.Null);
		Assert.That(document.SmallText, Is.False);
		Assert.That(document.Font, Is.EqualTo(PageFont.Default));

		// The same page read through the private API, whose record holds no format, is known to have the normal width.
		page.SpaceId = "a-workspace";
		document = new NotionRenderModelBuilder(Repository(resource)).Build(resource, Graph(page.Id), Objects(page), Path.GetTempPath());
		Assert.That(document.FullWidth, Is.False);
	}

	/// <summary>Columns keep the share of the width their author gave each, and a column without one shares what is left.</summary>
	[Test]
	public void ColumnsKeepTheirShares() {
		// Two columns, of which the first was dragged to five eighths.
		var list = new ColumnListBlock { Id = ID(), HasChildren = true };
		var first = new LocalNotion.Core.ColumnBlock { Id = ID(), Column = new() { WidthRatio = 0.625 } };
		var second = new LocalNotion.Core.ColumnBlock { Id = ID(), Column = new() };
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		var document = new NotionRenderModelBuilder(Repository(resource)).Build(
			resource, Graph(page.Id, Graph(list.Id, Graph(first.Id), Graph(second.Id))), Objects(page, list, first, second), Path.GetTempPath()
		);
		var columns = ((Sphere10.Framework.Web.VisualRenderer.ColumnListBlock)document.Children.Single()).Columns;
		Assert.That(columns.Select(column => column.Width), Is.EqualTo(new double?[] { 0.625, null }));
	}

	/// <summary>
	/// A table keeps the width its author gave each column. A column its author did not resize, including one past the formats Notion
	/// stored, is as wide as Notion draws it (120 pixels), so it does not shrink beside the authored ones.
	/// </summary>
	[Test]
	public void ATableKeepsItsColumnWidths() {
		var row = new TableRowBlock { Id = ID(), TableRow = new() { Cells = [[Run("Name")], [Run("Value")], [Run("Note")]] } };
		var table = new LocalNotion.Core.TableBlock {
			Id = ID(), HasChildren = true,
			Table = new() { TableWidth = 3, HasColumnHeader = true, Columns = [new TableColumnFormat(), new TableColumnFormat { Width = 240.4 }] }
		};
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		var document = new NotionRenderModelBuilder(Repository(resource)).Build(
			resource, Graph(page.Id, Graph(table.Id, Graph(row.Id))), Objects(page, table, row), Path.GetTempPath()
		);
		var projected = (Sphere10.Framework.Web.VisualRenderer.TableBlock)document.Children.Single();
		Assert.That(projected.ColumnWidths, Is.EqualTo(new int?[] { 120, 240, 120 }));
		Assert.That(new HtmlRenderer().Render(document with { RenderFrame = false, ShowPageHeader = false }).Html, Does.Contain("240"));
	}

	/// <summary>A table pulled without widths has none, and is drawn as before.</summary>
	[Test]
	public void ATableWithoutWidthsHasNone() {
		var row = new TableRowBlock { Id = ID(), TableRow = new() { Cells = [[Run("Name")], [Run("Value")]] } };
		var table = new LocalNotion.Core.TableBlock { Id = ID(), HasChildren = true, Table = new() { TableWidth = 2 } };
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		var document = new NotionRenderModelBuilder(Repository(resource)).Build(
			resource, Graph(page.Id, Graph(table.Id, Graph(row.Id))), Objects(page, table, row), Path.GetTempPath()
		);
		Assert.That(((Sphere10.Framework.Web.VisualRenderer.TableBlock)document.Children.Single()).ColumnWidths, Is.Empty);
	}

	/// <summary>A fourth-level heading is a heading of level four.</summary>
	[Test]
	public void AFourthLevelHeadingIsAHeading() {
		var heading = new HeadingFourBlock { Id = ID(), Heading_4 = new() { RichText = [Run("Details")] } };
		var projected = (HeadingBlock)Project(heading).Children.Single();
		Assert.That(projected.Level, Is.EqualTo(4));
		Assert.That(((TextInline)projected.Text.Single()).Text, Is.EqualTo("Details"));
	}

	/// <summary>Synced content shows its blocks, a template button what it would add, and meeting notes their parts under the title of the meeting.</summary>
	[Test]
	public void ContainersOfOtherBlocksShowTheirContent() {
		// Each container holds one paragraph.
		var synced = new SyncedBlockBlock { Id = ID(), HasChildren = true, SyncedBlock = new() };
		var template = new LocalNotion.Core.TemplateBlock { Id = ID(), HasChildren = true, Template = new() { RichText = [Run("Add a task")] } };
		var meeting = new MeetingNotesBlock { Id = ID(), HasChildren = true, MeetingNotes = new() { Title = [Run("Weekly sync")] } };
		var untitled = new MeetingNotesBlock { Id = ID(), HasChildren = true, MeetingNotes = new() };
		var paragraphs = Enumerable.Range(0, 4)
			.Select(index => new LocalNotion.Core.ParagraphBlock { Id = ID(), Paragraph = new() { RichText = [Run("Content " + index)] } }).ToArray();
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		var document = new NotionRenderModelBuilder(Repository(resource)).Build(
			resource,
			Graph(page.Id, Graph(synced.Id, Graph(paragraphs[0].Id)), Graph(template.Id, Graph(paragraphs[1].Id)), Graph(meeting.Id, Graph(paragraphs[2].Id)),
				Graph(untitled.Id, Graph(paragraphs[3].Id))),
			Objects([page, synced, template, meeting, untitled, .. paragraphs]),
			Path.GetTempPath()
		);
		Assert.That(document.Children[0], Is.TypeOf<GroupBlock>());
		Assert.That(((ContainerVisual)document.Children[0]).Children, Has.Length.EqualTo(1));
		var toggles = document.Children.Skip(1).Cast<Sphere10.Framework.Web.VisualRenderer.ToggleBlock>().ToArray();
		Assert.That(toggles.Select(toggle => ((TextInline)toggle.Text.Single()).Text), Is.EqualTo(new[] { "Add a task", "Weekly sync", "Meeting notes" }));
		Assert.That(toggles.Select(toggle => toggle.Children.Length), Is.All.EqualTo(1));
		var html = new HtmlRenderer().Render(document with { RenderFrame = false, ShowPageHeader = false }).Html;
		Assert.That(html, Does.Contain("Content 0").And.Contain("Content 1").And.Contain("Content 2").And.Contain("Content 3").And.Contain("Weekly sync"));
		Assert.That(document.Children.OfType<Sphere10.Framework.Web.VisualRenderer.UnsupportedBlock>(), Is.Empty);
	}

	/// <summary>A link preview is a bookmark of its address, and an embed of an address the renderer has no player for is a frame of that address.</summary>
	[Test]
	public void LinkPreviewsAndOtherEmbedsShowTheirAddress() {
		// The embed has a size, and the address Notion shows differs from the one that was pasted.
		var preview = new LinkPreviewBlock { Id = ID(), LinkPreview = new() { Url = "https://github.com/example/repository/pull/1" } };
		var embed = new EmbedBlock {
			Id = ID(), Embed = new() { Url = "https://maps.example.com/place", Caption = [Run("Where we are")] },
			Format = new BlockFormat { Width = 600, Height = 400, DisplaySource = "https://maps.example.com/embed/place" }
		};
		var plain = new EmbedBlock { Id = ID(), Embed = new() { Url = "https://forms.example.com/1" } };
		var document = Project(preview, embed, plain);
		Assert.That(((Sphere10.Framework.Web.VisualRenderer.BookmarkBlock)document.Children[0]).Url, Is.EqualTo("https://github.com/example/repository/pull/1"));
		var frame = (MediaBlock)document.Children[1];
		Assert.That(frame.Type, Is.EqualTo(MediaType.Embed));
		Assert.That(frame.Provider, Is.EqualTo(EmbedProvider.None));
		Assert.That(frame.Url, Is.EqualTo("https://maps.example.com/embed/place"));
		Assert.That(frame.Width, Is.EqualTo(600));
		Assert.That(frame.Height, Is.EqualTo(400));
		Assert.That(((TextInline)frame.Caption.Single()).Text, Is.EqualTo("Where we are"));
		Assert.That(((MediaBlock)document.Children[2]).Url, Is.EqualTo("https://forms.example.com/1"));
		var html = new HtmlRenderer().Render(document with { RenderFrame = false, ShowPageHeader = false }).Html;
		Assert.That(html, Does.Contain("https://maps.example.com/embed/place").And.Contain("https://forms.example.com/1")
			.And.Contain("https://github.com/example/repository/pull/1"));
	}

	/// <summary>A database a page shows that the repository does not hold is named by its title.</summary>
	[Test]
	public void ADatabaseThatWasNotPulledIsNamed() {
		var database = new ChildDatabaseBlock { Id = ID(), ChildDatabase = new() { Title = "Roadmap" } };
		var projected = (Sphere10.Framework.Web.VisualRenderer.ParagraphBlock)Project(database).Children.Single();
		Assert.That(((TextInline)projected.Text.Single()).Text, Is.EqualTo("Roadmap"));
	}

	/// <summary>The values that had no cell before are shown: an ID with its prefix, a verification by its state, and a button as nothing.</summary>
	[Test]
	public void OtherValuesAreShown() {
		// A database with one row that has each of the values.
		var repository = new FixtureRepository(new PathResolver(Path.GetTempPath(), new LocalNotionPathProfile()));
		var resource = new LocalNotionDatabase { ID = Guid.NewGuid().ToString(), Title = "Values", Name = "values" };
		var database = new Database { Id = resource.ID };
		var row = new Page {
			Id = Guid.NewGuid().ToString(),
			Properties = new Dictionary<string, PropertyValue> {
				["Name"] = new TitlePropertyValue { Title = [Run("Row")] },
				["Ticket"] = new UniqueIdPropertyValue { UniqueId = new UniqueIdValue { Prefix = "TASK", Number = 42 } },
				["Run"] = new ButtonPropertyValue { Button = new() }
			}
		};
		var graph = new NotionObjectGraph { ObjectID = database.Id, Children = [new() { ObjectID = row.Id }] };
		repository.ResourceMap[resource.ID] = resource;
		repository.GraphMap[resource.ID] = graph;
		repository.ObjectMap[database.Id] = database;
		repository.ObjectMap[row.Id] = row;
		var projected = (DatabaseBlock)new NotionRenderModelBuilder(repository).Build(resource, graph, repository.ObjectMap, Path.GetTempPath()).Children.Single();
		Assert.That(projected.Rows.Single().Cells[1], Is.Not.TypeOf<UnsupportedValue>().And.Not.TypeOf<EmptyValue>());
		Assert.That(projected.Rows.Single().Cells[2], Is.TypeOf<EmptyValue>());
		Assert.That(new HtmlRenderer().Render(new DocumentBlock { Children = [projected], RenderFrame = false, ShowPageHeader = false }).Html, Does.Contain("TASK-42"));
	}

	private static ImageBlock Image(BlockFormat format)
		=> new() { Id = ID(), Format = format, Image = new ExternalFile { External = new() { Url = "https://example.com/picture.png" } } };

	// The page that holds the given blocks, in their order, as the renderer's model.
	private static DocumentBlock Project(params IBlock[] blocks) {
		var resource = Resource();
		var page = new Page { Id = resource.ID };
		return new NotionRenderModelBuilder(Repository(resource)).Build(
			resource, Graph(page.Id, blocks.Select(block => Graph(block.Id)).ToArray()), Objects([page, .. blocks]), Path.GetTempPath()
		);
	}

	private static FixtureRepository Repository(LocalNotionPage resource) {
		var repository = new FixtureRepository(new PathResolver(Path.GetTempPath(), new LocalNotionPathProfile()));
		repository.ResourceMap[resource.ID] = resource;
		return repository;
	}

	private static LocalNotionPage Resource()
		=> new() { ID = ID(), Title = "Page", Name = "page", CreatedOn = new DateTime(2020, 1, 1), LastEditedOn = new DateTime(2020, 1, 2) };

	private static string ID() => Guid.NewGuid().ToString("N");

	private static NotionObjectGraph Graph(string id, params NotionObjectGraph[] children) => new() { ObjectID = id, Children = children };

	private static RichTextText Run(string text) => new() { PlainText = text, Text = new() { Content = text } };

	private static Dictionary<string, IObject> Objects(params IObject[] objects) => objects.ToDictionary(item => item.Id);
}
