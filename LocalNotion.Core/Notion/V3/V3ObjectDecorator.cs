// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json.Linq;
using V3 = Sphere10.Framework.Web.Notion.V3;

namespace LocalNotion.Core;

/// <summary>
/// Adds to the objects of Local Notion's model what the records of the private API tell of them: the workspace and version of each
/// block, how Notion presents a page and its blocks, the preview of a bookmark, the wrapping of a code block, the columns of a table
/// and how the author of a view arranged it.
/// </summary>
internal static class V3ObjectDecorator {

	/// <summary>Decorates each object whose record the map holds. An object without a record is left as it is.</summary>
	/// <param name="objects">The objects, as the official API returned them.</param>
	/// <param name="records">The records of the private API.</param>
	public static void Decorate(IEnumerable<IObject> objects, V3.RecordMap records) {
		foreach (var obj in objects) {
			var record = records.GetBlock(obj.Id);
			if (record != null)
				Decorate(obj, record);
		}
	}

	/// <summary>Decorates one object from its record.</summary>
	/// <param name="obj">A page or a block, as the official API returned it.</param>
	/// <param name="record">The block record of the same ID.</param>
	public static void Decorate(IObject obj, V3.Block record) {
		// A page was read before its record, so only the caller that read a version first may give the page one. A block is read after it.
		var format = record.Format;
		switch (obj) {
			case Page page:
				page.SpaceId = record.SpaceId;
				var pageFormat = new PageFormat {
					FullWidth = format?.PageFullWidth,
					SmallText = format?.PageSmallText,
					Font = format?.PageFont,
					CoverPosition = format?.PageCoverPosition,
					CardCoverPosition = format?.CardCoverPosition
				};
				page.Format = pageFormat.IsEmpty ? null : pageFormat;
				break;
			case IBlock block:
				block.SpaceId = record.SpaceId;
				block.Version = record.Version;
				var blockFormat = new BlockFormat {
					Width = format?.BlockWidth,
					Height = format?.BlockHeight,
					AspectRatio = format?.BlockAspectRatio,
					FullWidth = format?.BlockFullWidth,
					PageWidth = format?.BlockPageWidth,
					PreserveScale = format?.BlockPreserveScale,
					Alignment = format?.BlockAlignment,
					DisplaySource = format?.DisplaySource
				};
				block.Format = blockFormat.IsEmpty ? null : blockFormat;
				DecorateContent(block, record);
				break;
		}
	}

	/// <summary>Decorates a view from its record.</summary>
	/// <param name="view">A view, as the official API returned it after the record was read.</param>
	/// <param name="record">The collection view record of the same ID.</param>
	public static void Decorate(View view, V3.CollectionView record) {
		// The record was read before the view, so the view may take its version.
		view.SpaceId = record.SpaceId;
		view.Version = record.Version;

		// A group of one value, or of no value, is kept. A group of a range is drawn from the grouping of the view itself.
		var format = new ViewFormat {
			Groups = record.GetGroups()
				.Where(group => group.Value?.Value is null or JValue)
				.Select(group => new ViewGroupFormat { Type = group.Value?.Type, Value = group.Value?.Text, Hidden = group.Hidden })
				.ToArray(),
			ManualOrder = record.PageSort
		};
		view.Format = format.IsEmpty ? null : format;
	}

	// Adds what belongs to one type of block.
	private static void DecorateContent(IBlock block, V3.Block record) {
		var format = record.Format;
		switch (block) {
			case BookmarkBlock { Bookmark: not null } bookmark:
				bookmark.Bookmark.Title = record.Properties?.GetText(V3.PropertyMap.Title);
				bookmark.Bookmark.Description = record.Properties?.GetText("description");
				bookmark.Bookmark.IconUrl = format?.BookmarkIcon;
				bookmark.Bookmark.CoverUrl = format?.BookmarkCover;
				break;
			case CodeBlock { Code: not null } code:
				code.Code.Wrap = format?.CodeWrap;
				break;
			case ColumnBlock { Column: { WidthRatio: null } } column:
				// The official API tells the share of a column only for columns sized by hand, and the record always holds it.
				column.Column.WidthRatio = format?.ColumnRatio;
				break;
			case TableBlock { Table: not null } table when format?.TableBlockColumnOrder != null:
				table.Table.Columns = format.TableBlockColumnOrder.Select(columnID => ToColumn(format, columnID)).ToArray();
				break;
		}
	}

	// A column without a format of its own has the default width and no colour.
	private static TableColumnFormat ToColumn(V3.BlockFormat format, string columnID)
		=> format.TableBlockColumnFormat != null && format.TableBlockColumnFormat.TryGetValue(columnID, out var column)
			? new TableColumnFormat { Width = column.Width, Color = column.Color }
			: new TableColumnFormat();
}
