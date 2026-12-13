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
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework.Communications;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Local Notion's model of Notion's objects. Each page, database, data source, view and block of the model inherits the type that the
/// client of the official API reads and adds what only Notion's private API tells. The model reads JSON as its own types, writes what
/// it adds after the official members, and every object of it is an object of the client.
/// </summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.All)]
public class NotionModelTests {
	private const string BlockID = "0f5b2c3e-0000-4000-8000-00000000000a";

	/// <summary>Every kind of block that the client reads has a block of the model that inherits it, under the same type name.</summary>
	[Test]
	public void EveryBlockOfTheClientHasABlockOfTheModel() {
		var modelBlocks = SubTypes(typeof(IBlock));
		var clientBlocks = SubTypes(typeof(V1.IBlock));

		// A block that the client gains and the model lacks would be read as an unsupported block, so the two lists name the same kinds.
		Assert.That(clientBlocks, Is.Not.Empty);
		Assert.That(modelBlocks.Keys, Is.EquivalentTo(clientBlocks.Keys));
		Assert.Multiple(() => {
			foreach (var (kind, clientBlock) in clientBlocks) {
				Assert.That(modelBlocks[kind].BaseType, Is.EqualTo(clientBlock), kind);
				Assert.That(typeof(IBlock).IsAssignableFrom(modelBlocks[kind]), Is.True, kind);
			}
		});

		// A kind that neither knows is read as the unsupported block of the model.
		Assert.That(Fallback(typeof(IBlock)), Is.EqualTo(typeof(UnsupportedBlock)));
		Assert.That(Fallback(typeof(IBlock)).BaseType, Is.EqualTo(Fallback(typeof(V1.IBlock))));
	}

	/// <summary>The other objects of the model inherit the client's objects too.</summary>
	[Test]
	public void EveryObjectOfTheModelInheritsTheClientsObject() {
		Assert.That(typeof(Page).BaseType, Is.EqualTo(typeof(V1.Page)));
		Assert.That(typeof(Database).BaseType, Is.EqualTo(typeof(V1.Database)));
		Assert.That(typeof(DataSource).BaseType, Is.EqualTo(typeof(V1.DataSource)));
		Assert.That(typeof(View).BaseType, Is.EqualTo(typeof(V1.View)));
		Assert.That(typeof(UnknownObject).BaseType, Is.EqualTo(typeof(V1.UnknownObject)));
		Assert.That(typeof(V1.IObject).IsAssignableFrom(typeof(IObject)), Is.True);
		Assert.That(typeof(V1.IBlock).IsAssignableFrom(typeof(IBlock)), Is.True);
	}

	/// <summary>JSON that is read as an object of the model becomes the page, database or block of the model that it describes.</summary>
	[Test]
	public void AnObjectIsReadAsATypeOfTheModel() {
		var page = JsonConvert.DeserializeObject<IObject>("""{ "object": "page", "id": "p1", "version": 12, "space_id": "s1", "format": { "full_width": true } }""");
		var database = JsonConvert.DeserializeObject<IObject>("""
			{ "object": "database", "id": "d1", "version": 3, "views": [ { "object": "view", "id": "v1", "rows": ["r1"] } ] }
			""");
		var block = JsonConvert.DeserializeObject<IObject>(ParagraphJson);
		var user = JsonConvert.DeserializeObject<IObject>("""{ "object": "user", "id": "u1" }""");

		// The page and the database have what the private API adds.
		Assert.That(page, Is.TypeOf<Page>());
		Assert.That(((Page)page).Version, Is.EqualTo(12));
		Assert.That(((Page)page).SpaceId, Is.EqualTo("s1"));
		Assert.That(((Page)page).Format.FullWidth, Is.True);
		Assert.That(database, Is.TypeOf<Database>());
		Assert.That(((Database)database).Version, Is.EqualTo(3));
		Assert.That(((Database)database).Views.Single().Rows, Is.EqualTo(new[] { "r1" }));

		// The block is the paragraph of the model, and an object that Local Notion does not store is an unknown object.
		Assert.That(block, Is.TypeOf<ParagraphBlock>());
		Assert.That(user, Is.TypeOf<UnknownObject>());
	}

	/// <summary>JSON that is read as a block of the model becomes the block of its kind, and of an unknown kind the unsupported block.</summary>
	[Test]
	public void ABlockIsReadAsATypeOfTheModel() {
		var paragraph = JsonConvert.DeserializeObject<IBlock>(ParagraphJson);
		var unknown = JsonConvert.DeserializeObject<IBlock>("""{ "object": "block", "id": "b9", "type": "a_kind_of_tomorrow", "version": 2 }""");

		// The paragraph has its official members and what the private API adds.
		Assert.That(paragraph, Is.TypeOf<ParagraphBlock>());
		Assert.That(paragraph.Id, Is.EqualTo(BlockID));
		Assert.That(((ParagraphBlock)paragraph).Paragraph.RichText.Single().PlainText, Is.EqualTo("Hello"));
		Assert.That(paragraph.Version, Is.EqualTo(7));
		Assert.That(paragraph.SpaceId, Is.EqualTo("s1"));
		Assert.That(paragraph.Format.Width, Is.EqualTo(320));

		// The unknown kind keeps what the private API adds as well.
		Assert.That(unknown, Is.TypeOf<UnsupportedBlock>());
		Assert.That(unknown.Version, Is.EqualTo(2));
	}

	/// <summary>What the private API adds is written after the official members, so a stored object keeps its member order.</summary>
	[Test]
	public void WhatThePrivateApiAddsIsWrittenAfterTheOfficialMembers() {
		var paragraph = JsonConvert.DeserializeObject<IBlock>(ParagraphJson);
		var written = JObject.Parse(JsonConvert.SerializeObject(paragraph));
		var members = written.Properties().Select(member => member.Name).ToArray();

		// The three added members close the object in their fixed order, and nothing of the object is lost.
		Assert.That(members.TakeLast(3), Is.EqualTo(new[] { "version", "space_id", "format" }));
		Assert.That(members, Does.Contain("paragraph").And.Contain("id").And.Contain("type"));
		Assert.That(JsonConvert.DeserializeObject<IBlock>(written.ToString()).Version, Is.EqualTo(7));

		// A block that the private API was not read for writes none of them.
		var official = JObject.Parse(JsonConvert.SerializeObject(new ParagraphBlock { Id = BlockID, Paragraph = new() { RichText = [] } }));
		Assert.That(official.Properties().Select(member => member.Name), Has.None.AnyOf("version", "space_id", "format"));
	}

	/// <summary>A bookmark, a code block and a table read the content that the private API adds to, and write it once.</summary>
	[Test]
	public void ABlockWithAddedContentReadsAndWritesIt() {
		var bookmark = (BookmarkBlock)JsonConvert.DeserializeObject<IBlock>("""
			{ "object": "block", "id": "b1", "type": "bookmark",
			  "bookmark": { "url": "https://example.invalid/a", "caption": [], "title": "An article", "description": "About it", "icon_url": "i", "cover_url": "c" } }
			""");
		var code = (CodeBlock)JsonConvert.DeserializeObject<IBlock>("""
			{ "object": "block", "id": "b2", "type": "code", "code": { "rich_text": [], "caption": [], "language": "csharp", "wrap": true } }
			""");
		var table = (TableBlock)JsonConvert.DeserializeObject<IBlock>("""
			{ "object": "block", "id": "b3", "type": "table", "table": { "table_width": 2, "columns": [ { "width": 120 }, { "color": "blue" } ] } }
			""");

		// Each has the official content and the added one, and the client's member is the same object.
		Assert.That(bookmark.Bookmark.Url, Is.EqualTo("https://example.invalid/a"));
		Assert.That(bookmark.Bookmark.Title, Is.EqualTo("An article"));
		Assert.That(bookmark.Bookmark.Description, Is.EqualTo("About it"));
		Assert.That(bookmark.Bookmark.IconUrl, Is.EqualTo("i"));
		Assert.That(bookmark.Bookmark.CoverUrl, Is.EqualTo("c"));
		Assert.That(((V1.BookmarkBlock)bookmark).Bookmark, Is.SameAs(bookmark.Bookmark));
		Assert.That(code.Code.Language, Is.EqualTo("csharp"));
		Assert.That(code.Code.Wrap, Is.True);
		Assert.That(((V1.CodeBlock)code).Code, Is.SameAs(code.Code));
		Assert.That(table.Table.TableWidth, Is.EqualTo(2));
		Assert.That(table.Table.Columns.Select(column => column.Width), Is.EqualTo(new double?[] { 120, null }));
		Assert.That(table.Table.Columns[1].Color, Is.EqualTo("blue"));
		Assert.That(((V1.TableBlock)table).Table, Is.SameAs(table.Table));

		// Each content is written once, with the added members after the official ones.
		Assert.That(MembersOf(bookmark, "bookmark").TakeLast(4), Is.EqualTo(new[] { "title", "description", "icon_url", "cover_url" }));
		Assert.That(MembersOf(code, "code").Last(), Is.EqualTo("wrap"));
		Assert.That(MembersOf(table, "table").Last(), Is.EqualTo("columns"));
	}

	/// <summary>An object of the model serves wherever an object of the client is asked for, with blocks of either inside it.</summary>
	[Test]
	public void AnObjectOfTheModelIsAnObjectOfTheClient() {
		// A callout of the model that holds a paragraph of the model and one that the client made.
		var callout = new CalloutBlock {
			Id = BlockID,
			Callout = new() {
				RichText = [Text("Note")],
				Children = [
					new ParagraphBlock { Paragraph = new() { RichText = [Text("of the model")] } },
					new V1.ParagraphBlock { Paragraph = new() { RichText = [Text("of the client")] } }
				]
			}
		};
		V1.IBlock asClientBlock = callout;
		V1.IObject asClientObject = callout;

		// The text of all three is read through the client's contracts.
		Assert.That(asClientBlock.Type, Is.EqualTo(V1.BlockType.Callout));
		Assert.That(asClientObject.GetTextContents(), Is.EqualTo(new[] { "Note", "of the model", "of the client" }));
		Assert.That(callout.GetTextContents(), Is.EqualTo(new[] { "Note", "of the model", "of the client" }));
	}

	// A paragraph as Local Notion stores it after a pull that read the private API.
	private static string ParagraphJson
		=> """
			{ "object": "block", "id": "0f5b2c3e-0000-4000-8000-00000000000a", "type": "paragraph", "has_children": false,
			  "paragraph": { "rich_text": [ { "type": "text", "text": { "content": "Hello" }, "plain_text": "Hello" } ] },
			  "version": 7, "space_id": "s1", "format": { "width": 320 } }
			""";

	// The kinds that a root of a model reads, with the type each becomes.
	private static Dictionary<string, Type> SubTypes(Type root)
		=> root.GetCustomAttributes<JsonSubTypeAttribute>(false).ToDictionary(subType => Convert.ToString(subType.DiscriminatorValue), subType => subType.SubType);

	// The type that a root of a model reads a kind it does not know as.
	private static Type Fallback(Type root)
		=> root.GetCustomAttribute<JsonFallbackSubTypeAttribute>(false).SubType;

	// The names of the members that a block writes inside its content member, in the order written. Fails when the content is written twice.
	private static string[] MembersOf(IBlock block, string content) {
		var json = JsonConvert.SerializeObject(block);
		Assert.That(json.Split("\"" + content + "\":").Length, Is.EqualTo(2), "The content is written once");
		return ((JObject)JObject.Parse(json)[content]).Properties().Select(member => member.Name).ToArray();
	}

	private static V1.RichTextText Text(string text)
		=> new() { PlainText = text, Text = new V1.Text { Content = text } };
}
