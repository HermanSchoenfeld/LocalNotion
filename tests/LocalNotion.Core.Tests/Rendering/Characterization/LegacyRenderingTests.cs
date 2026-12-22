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
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// The Notion client and the renderer both name these types, and System.IO names a File, so the ones meant here are named.
using Block = Sphere10.Framework.Web.Notion.V1.Block;
using File = System.IO.File;
using Link = Sphere10.Framework.Web.Notion.V1.Link;
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;

[TestFixture]
[Category("Characterization")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class LegacyRenderingTests {
	private string _fixtureRoot = null;
	private LocalNotionRepository _repository;
	private VisualPage _htmlModel = null;
	private VisualPage _textModel = null;

	/// <summary>
	/// Creates a repository with one page that holds a block of every kind in the characterization, and projects the page for HTML and for plain text.
	/// </summary>
	[SetUp]
	public async Task SetUp() {
		// The repository gets the page, the objects of its blocks and the graph that orders them.
		_fixtureRoot = Path.Combine(Path.GetTempPath(), "renderer-characterization-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_fixtureRoot);
		var profile = LocalNotionPathProfile.Default;
		_repository = await LocalNotionRepository.CreateNew(_fixtureRoot, pathProfile: profile, logger: new NoOpLogger());
		var resource = new LocalNotionPage {
			ID = ObjectId(1),
			Title = "Characterization page",
			Name = "characterization-page",
			Keywords = ["fixture"],
			CreatedOn = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			LastEditedOn = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc)
		};
		_repository.Resources.Create(resource);
		var objects = new Dictionary<string, IObject>();
		var pageValue = new Page { Id = resource.ID, CreatedTime = resource.CreatedOn, LastEditedTime = resource.LastEditedOn };
		objects.Add(pageValue.Id, pageValue);
		var paragraph = Paragraph(2, "Paragraph with & and a line\nbreak");
		paragraph.Paragraph.RichText = [
			RichText("Bold text", bold: true), RichText(" plain "), RichText("Linked", url: "https://example.test/path#anchor")
		];
		var root = new NotionObjectGraph {
			ObjectID = pageValue.Id,
			Children = [
				Graph(paragraph, Graph(Paragraph(3, "Nested paragraph"))),
				Graph(
					new HeadingOneBlock {
						Id = ObjectId(4),
						HasChildren = true,
						Heading_1 = new() { RichText = [RichText("Heading one")], Color = Sphere10.Framework.Web.Notion.V1.Color.Blue, IsToggleable = true }
					},
					Graph(Paragraph(5, "Toggle heading child"))
				),
				Graph(new HeadingTwoBlock {
					Id = ObjectId(6),
					Heading_2 = new() { RichText = [RichText("Heading two")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
				}),
				Graph(new HeadingThreeBlock {
					Id = ObjectId(7),
					Heading_3 = new() { RichText = [RichText("Heading three")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
				}),
				Graph(
					new BulletedListItemBlock {
						Id = ObjectId(8),
						HasChildren = true,
						BulletedListItem = new() { RichText = [RichText("Bullet one")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
					},
					Graph(new NumberedListItemBlock {
						Id = ObjectId(9),
						NumberedListItem = new() { RichText = [RichText("Nested number")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
					})
				),
				Graph(new BulletedListItemBlock {
					Id = ObjectId(10),
					BulletedListItem = new() { RichText = [RichText("Bullet two")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
				}),
				Graph(Paragraph(11, "List separator")),
				Graph(new NumberedListItemBlock {
					Id = ObjectId(12),
					NumberedListItem = new() { RichText = [RichText("Number one")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
				}),
				Graph(new NumberedListItemBlock {
					Id = ObjectId(13),
					NumberedListItem = new() { RichText = [RichText("Number two")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
				}),
				Graph(
					new LocalNotion.Core.QuoteBlock {
						Id = ObjectId(14),
						HasChildren = true,
						Quote = new() { RichText = [RichText("A quote")], Color = Sphere10.Framework.Web.Notion.V1.Color.Gray }
					},
					Graph(Paragraph(15, "Quote child"))
				),
				Graph(
					new LocalNotion.Core.CalloutBlock {
						Id = ObjectId(16),
						HasChildren = true,
						Callout = new() { RichText = [RichText("Callout text")], Color = Sphere10.Framework.Web.Notion.V1.Color.YellowBackground, Icon = new EmojiPageIcon { Emoji = "⭐" } }
					},
					Graph(Paragraph(17, "Callout child"))
				),
				Graph(new LocalNotion.Core.CodeBlock {
					Id = ObjectId(18),
					Code = new() { RichText = [RichText("var x = \"literal\";\nConsole.WriteLine(x);")], Language = "c#", Caption = [] }
				}),
				Graph(new LocalNotion.Core.ToDoBlock {
					Id = ObjectId(19),
					ToDo = new() { RichText = [RichText("Todo item")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default, IsChecked = true }
				}),
				Graph(
					new LocalNotion.Core.ToggleBlock {
						Id = ObjectId(20),
						HasChildren = true,
						Toggle = new() { RichText = [RichText("Toggle item")], Color = Sphere10.Framework.Web.Notion.V1.Color.Default }
					},
					Graph(Paragraph(21, "Toggle child"))
				),
				Graph(
					new LocalNotion.Core.TableBlock { Id = ObjectId(22), HasChildren = true, Table = new() { TableWidth = 2, HasColumnHeader = true, HasRowHeader = true } },
					Graph(new LocalNotion.Core.TableRowBlock { Id = ObjectId(23), TableRow = new() { Cells = [[RichText("Header A")], [RichText("Header B")]] } }),
					Graph(new LocalNotion.Core.TableRowBlock { Id = ObjectId(24), TableRow = new() { Cells = [[RichText("Row header")], [RichText("Cell data")]] } })
				),
				Graph(
					new LocalNotion.Core.ColumnListBlock { Id = ObjectId(25), HasChildren = true, ColumnList = new() },
					Graph(new LocalNotion.Core.ColumnBlock { Id = ObjectId(26), HasChildren = true, Column = new() }, Graph(Paragraph(27, "Column A"))),
					Graph(new LocalNotion.Core.ColumnBlock { Id = ObjectId(28), HasChildren = true, Column = new() }, Graph(Paragraph(29, "Column B")))
				),
				Graph(new LocalNotion.Core.DividerBlock { Id = ObjectId(30) }),
				Graph(new LocalNotion.Core.EquationBlock { Id = ObjectId(31), Equation = new() { Expression = "x^{2}" } })
			]
		};
		foreach (var sourceObject in objects.Values)
			_repository.Objects.Create(sourceObject);
		_repository.Graphs.Create(root);
		_repository.Resources.ImportBlankRender(resource.ID, RenderType.HTML);

		// The same page is projected once for HTML and once for plain text.
		var builder = new NotionRenderModelBuilder(_repository, new NoOpLogger());
		_htmlModel = builder.Build(resource, root, objects, _fixtureRoot);
		_textModel = builder.Build(resource, root, objects, purpose: ProjectionPurpose.Text);

		// Adds an object to the objects of the page and gives its node of the graph. A block is marked as having children only when it is given some.
		NotionObjectGraph Graph(IObject sourceObject, params NotionObjectGraph[] children) {
			objects.Add(sourceObject.Id, sourceObject);
			if (sourceObject is Block blockValue)
				blockValue.HasChildren = children.Length > 0;
			return new NotionObjectGraph { ObjectID = sourceObject.Id, Children = children };
		}
	}

	[TearDown]
	public void TearDown() {
		try {
			_repository?.Dispose();
		} finally {
			if (_fixtureRoot is not null) {
				var fullPath = Path.GetFullPath(_fixtureRoot);
				if (!fullPath.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
					throw new InvalidOperationException("Fixture path escaped its temporary parent.");
				if (Directory.Exists(fullPath))
					Directory.Delete(fullPath, true);
			}
		}
	}

	/// <summary>The main element of the rendered page has the structure that was recorded from the legacy renderer.</summary>
	[Test]
	public void HtmlMainMatchesLegacyDom() {
		// The rendered element is compared in the canonical form that the recorded file is written in.
		var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Rendering", "Characterization", "legacy-main.txt")).Replace("\r\n", "\n");
		var html = new HtmlRenderer().Render(_htmlModel, new RenderOptions()).Html;
		var main = new HtmlParser().ParseDocument(html).QuerySelector("main");
		Assert.That(main, Is.Not.Null);
		Assert.That(Canonical(main), Is.EqualTo(expected), "Main DOM differs from the characterized legacy-main.txt fixture.");
	}

	/// <summary>The plain text of the page is the text that was recorded from the legacy renderer.</summary>
	[Test]
	public void PlainTextMatchesLegacyText() {
		// Line endings are not part of the comparison.
		var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Rendering", "Characterization", "legacy-text.txt"));
		var text = new TextRenderer().Render(_textModel);
		Assert.That(text.Replace("\r\n", "\n"), Is.EqualTo(expected.Replace("\r\n", "\n")),
			"Plain text differs from the characterized legacy-text.txt fixture.");
	}

	private static string ObjectId(int number) => number.ToString("x32");

	/// <summary>A paragraph block with one run of text, identified by a number.</summary>
	private static LocalNotion.Core.ParagraphBlock Paragraph(int number, string textValue)
		=> new() { Id = ObjectId(number), Paragraph = new() { RichText = [RichText(textValue)], Color = Sphere10.Framework.Web.Notion.V1.Color.Default } };

	/// <summary>A run of text, which is bold or linked to an address when asked.</summary>
	private static RichTextText RichText(string textValue, bool bold = false, string url = null) => new() {
		PlainText = textValue,
		Annotations = new Annotations { Color = Sphere10.Framework.Web.Notion.V1.Color.Default, IsBold = bold },
		Text = new Text { Content = textValue, Link = url is null ? null : new Link { Url = url } }
	};

	private static string Canonical(INode node) {
		if (node is IText textValue) {
			var value = textValue.ParentElement?.Closest("pre,code") is null ? Regex.Replace(textValue.Data, @"\s+", " ").Trim() : textValue.Data.Replace("\r\n", "\n");
			return value.Length == 0 ? "" : "[" + value + "]";
		}
		if (node is not IElement element)
			return "";
		var attributes = element.Attributes.Where(attribute =>
			!(attribute.Name == "id" && (attribute.Value.Length == 0 || element.LocalName is "ol" or "ul" || Regex.IsMatch(attribute.Value, @"^visual_\d+$"))) &&
			!(attribute.Name == "start" && attribute.Value is "1" or "{start}"))
			.OrderBy(attribute => attribute.Name, StringComparer.Ordinal)
			.Select(attribute => attribute.Name + "=" + attribute.Value.Replace("ln-color-{color}", "ln-color-default", StringComparison.Ordinal));
		return "<" + element.LocalName + " " + string.Join(" ", attributes) + ">" + string.Concat(element.ChildNodes.Select(Canonical)) + "</" + element.LocalName + ">";
	}
}
