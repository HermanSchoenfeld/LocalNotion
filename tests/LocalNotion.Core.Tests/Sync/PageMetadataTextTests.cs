// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using LocalNotion.Core;
using Newtonsoft.Json;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Pins the text that <see cref="SyncOrchestratorBase.PageMetadata" /> gives for a page. A pull compares this text of the stored
/// page with that of the page Notion returns, so a different name, order or null would make unchanged pages look changed.
/// </summary>
/// <remarks>
/// The expected texts were written on 1 December 2026 by the implementation that serialised an anonymous type, before its members
/// were named one by one for native builds.
/// </remarks>
[TestFixture]
[Parallelizable(ParallelScope.All)]
public class PageMetadataTextTests {
	// The page of both tests.
	private const string PageID = "59833787-2cf9-4fdf-8782-e53db20768a5";

	/// <summary>A page with a parent, properties, a signed icon, a stored cover and the trash flag keeps the text of the anonymous type.</summary>
	[Test]
	public void FullPageKeepsTheTextOfTheAnonymousType() {
		// A page with every compared member. Its icon is a signed upload with an expiry time and its cover a file the repository stores.
		var page = new Page {
			Id = PageID,
			Parent = new DatasourceParent { DataSourceId = "d9824bdc-8445-4327-be8b-5b47500af6ce", DatabaseId = "c2c3fd36-bc08-4355-a0db-fb746b88d4a1" },
			CreatedTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			LastEditedTime = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc),
			Properties = new Dictionary<string, PropertyValue> {
				["title"] = new TitlePropertyValue { Title = [Run("AI Services")] },
				["Published"] = new CheckboxPropertyValue { Checkbox = true }
			},
			Icon = new FilePageIcon {
				File = new InternalFileInfo {
					Url = "https://prod-files-secure.s3.us-west-2.amazonaws.com/bucket/0b6f9f2e-8a52-4f0e-9d0c-3a8f1d2c4b5a/icon.svg?renewed=1",
					ExpiryTime = new DateTime(2026, 1, 2, 1, 0, 0, DateTimeKind.Utc)
				}
			},
			Cover = new FilePageCover {
				File = new InternalFileInfo { Url = LocalNotionRenderLink.GenerateUrl("7c1e2d3f-4a5b-4c6d-8e7f-9a0b1c2d3e4f", RenderType.File) }
			},
			InTrash = true
		};

		// The text the anonymous type gave for this page. It has five members in this order, each file address is reduced to its file
		// and no expiry time remains.
		const string expected = """
			{
			  "Parent": {
			    "type": "data_source_id",
			    "data_source_id": "d9824bdc-8445-4327-be8b-5b47500af6ce",
			    "database_id": "c2c3fd36-bc08-4355-a0db-fb746b88d4a1"
			  },
			  "Properties": {
			    "title": {
			      "type": "title",
			      "title": [
			        {
			          "type": "text",
			          "text": {
			            "content": "AI Services",
			            "link": null
			          },
			          "plain_text": "AI Services",
			          "href": null,
			          "annotations": null
			        }
			      ],
			      "id": null
			    },
			    "Published": {
			      "type": "checkbox",
			      "checkbox": true,
			      "id": null
			    }
			  },
			  "Icon": {
			    "type": "file",
			    "file": {
			      "url": "notion-file:0b6f9f2e-8a52-4f0e-9d0c-3a8f1d2c4b5a"
			    }
			  },
			  "Cover": {
			    "type": "file",
			    "file": {
			      "url": "notion-file:7c1e2d3f-4a5b-4c6d-8e7f-9a0b1c2d3e4f"
			    }
			  },
			  "InTrash": true
			}
			""";
		Assert.That(Text(page), Is.EqualTo(expected.Replace("\r\n", "\n")));
	}

	/// <summary>A page without a parent, properties, icon and cover keeps each of them in the text as null.</summary>
	[Test]
	public void MissingMembersStayInTheTextAsNull() {
		// The text the anonymous type gave for a page that carries only its ID.
		const string expected = """
			{
			  "Parent": null,
			  "Properties": null,
			  "Icon": null,
			  "Cover": null,
			  "InTrash": false
			}
			""";
		Assert.That(Text(new Page { Id = PageID }), Is.EqualTo(expected.Replace("\r\n", "\n")));
	}

	// The compared text of a page, indented, with the line ends of the expected texts.
	private static string Text(Page page) => SyncOrchestratorBase.PageMetadata(page).ToString(Formatting.Indented).Replace("\r\n", "\n");

	// A plain run of rich text.
	private static RichTextText Run(string text) => new() { PlainText = text, Text = new() { Content = text } };
}
