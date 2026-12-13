// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;


namespace LocalNotion.Core;

public static class IObjectExtensions {

	public static string GetTitle(this V1.IObject obj) 
		=> obj switch {
			V1.Page page => page.GetTextTitle(),
			V1.Database database => database.GetTextTitle(),
			V1.DataSource dataSource => dataSource.GetTextTitle(),
			Block block => block.GetTextTitle(),
			User user => user.Name,
			Comment comment => comment.GetTextTitle(),
			FileUpload fileUpload => fileUpload.GetTextTitle(),
			_ => throw new NotSupportedException($"{obj.GetType()}")
		};

	public static DateTime? GetLastEditedDate(this V1.IObject obj) 
		=> obj switch {
			V1.Page page => page.LastEditedTime,
			V1.Database database => database.LastEditedTime,
			V1.DataSource dataSource => dataSource.LastEditedTime,
			Block block => block.LastEditedTime,
			User user => null,
			Comment comment => comment.LastEditedTime,
			FileUpload fileUpload => fileUpload.LastEditedTime,
			_ => default
		};

	public static IEnumerable<string> GetTextContents(this V1.IObject obj)
		=> obj switch {
			Comment comment => comment.RichText.Select(x => x.PlainText ?? string.Empty),
			V1.BookmarkBlock bookmarkBlock => bookmarkBlock.Bookmark.Caption.Select(x => x.PlainText ?? string.Empty),
			V1.BreadcrumbBlock breadcrumbBlock => Enumerable.Empty<string>(),
			V1.BulletedListItemBlock bulletedListItemBlock => bulletedListItemBlock.BulletedListItem.RichText.Select(x => x.PlainText ?? string.Empty),
			V1.CalloutBlock calloutBlock => calloutBlock.Callout.RichText.Select(x => x.PlainText ?? string.Empty).Concat(calloutBlock.Callout.Children.ToEmptyIfNull().SelectMany(x => x.GetTextContents())),
			V1.ChildDatabaseBlock childDatabaseBlock => new[] { childDatabaseBlock.ChildDatabase.Title },
			V1.ChildPageBlock childPageBlock => new [] { childPageBlock.ChildPage.Title },
			V1.CodeBlock codeBlock => codeBlock.Code.Caption.Select(x => x.PlainText ?? string.Empty).Concat(codeBlock.Code.RichText.Select(x => x.PlainText ?? string.Empty)).Concat(codeBlock.Code.Language),
			V1.ColumnBlock columnBlock => columnBlock.Column.Children.ToEmptyIfNull().SelectMany(x => x.GetTextContents()),
			V1.ColumnListBlock columnListBlock => columnListBlock.ColumnList.Children.ToEmptyIfNull().SelectMany(x => x?.GetTextContents()),
			V1.AudioBlock audioBlock => audioBlock.Audio.Caption.Select(x => x.PlainText ?? string.Empty),
			V1.DividerBlock dividerBlock => Enumerable.Empty<string>(),
			V1.EmbedBlock embedBlock => embedBlock.Embed.Caption.Select(x => x.PlainText ?? string.Empty).Concat(embedBlock.Embed.Url),
			V1.EquationBlock equationBlock => new [] { equationBlock.Equation.Expression },
			V1.FileBlock fileBlock => fileBlock.File.Caption.Select(x => x.PlainText ?? string.Empty),
			V1.HeadingOneBlock headingOneBlock => headingOneBlock.Heading_1.RichText.Select(x => x.PlainText ?? string.Empty),
			V1.HeadingThreeBlock headingThreeeBlock => headingThreeeBlock.Heading_3.RichText.Select(x => x.PlainText ?? string.Empty),
			V1.HeadingTwoBlock headingTwoBlock => headingTwoBlock.Heading_2.RichText.Select(x => x.PlainText ?? string.Empty),
			V1.ImageBlock imageBlock => imageBlock.Image.Caption.Select(x => x.PlainText ?? string.Empty),
			V1.LinkPreviewBlock linkPreviewBlock => Enumerable.Empty<string>(),
			V1.LinkToPageBlock linkToPageBlock => Enumerable.Empty<string>(),
			V1.NumberedListItemBlock numberedListItemBlock => numberedListItemBlock.NumberedListItem.RichText.Select(x => x.PlainText ?? string.Empty).Concat(numberedListItemBlock.NumberedListItem.Children.ToEmptyIfNull().SelectMany(x => x.GetTextContents())),
			V1.ParagraphBlock paragraphBlock => paragraphBlock.Paragraph.RichText.Select(x => x.PlainText ?? string.Empty),
			V1.PDFBlock pdfBlock => pdfBlock.PDF.Caption.Select(x => x.PlainText ?? string.Empty),
			V1.QuoteBlock quoteBlock => quoteBlock.Quote.RichText.Select(x => x.PlainText ?? string.Empty).Concat(quoteBlock.Quote.Children.ToEmptyIfNull().SelectMany(x => x.GetTextContents())),
			V1.SyncedBlockBlock syncedBlockBlock => Enumerable.Empty<string>(),
			V1.TableBlock tableBlock => tableBlock.Table.Children.SelectMany(GetTextContents),
			V1.TableOfContentsBlock tableOfContentsBlock => Enumerable.Empty<string>(),
			V1.TableRowBlock tableRowBlock => tableRowBlock.TableRow.Cells.SelectMany(x => x).Select(x => x.PlainText),
			V1.TemplateBlock templateBlock => templateBlock.Template.RichText.Select(x => x.PlainText ?? string.Empty),
			V1.ToDoBlock toDoBlock => toDoBlock.ToDo.RichText.Select(x => x.PlainText ?? string.Empty).Concat(toDoBlock.ToDo.Children.ToEmptyIfNull().SelectMany(x => x.GetTextContents())),
			V1.ToggleBlock toggleBlock => toggleBlock.Toggle.RichText.Select(x => x.PlainText ?? string.Empty).Concat(toggleBlock.Toggle.Children.ToEmptyIfNull().SelectMany(x => x.GetTextContents())),
			V1.UnsupportedBlock unsupportedBlock => Enumerable.Empty<string>(),
			V1.VideoBlock videoBlock => videoBlock.Video.Caption.Select(x => x.PlainText ?? string.Empty),
			V1.Database database => database.Title.Select(x => x.PlainText ?? string.Empty).Concat(database.Description.Select(x => x.PlainText ?? string.Empty)),
			V1.Page page => page.Properties.Values.Select(x => x.ToPlainText()),
			PartialUser partialUser => Enumerable.Empty<string>(),
			User user => new [] { user.Name },
			_ => Enumerable.Empty<string>(),
		};

	public static bool HasFileAttachment(this V1.IObject block)
		=> block switch {
			V1.AudioBlock audioBlock => true,
			V1.FileBlock fileBlock => true,
			V1.ImageBlock imageBlock => true,
			V1.VideoBlock videoBlock => true,
			V1.PDFBlock pdfBlock => true,
			V1.CalloutBlock { Callout.Icon: CustomEmojiPageIcon or FilePageIcon or ExternalPageIcon { External.Url: not null } or IconPageIcon } => true,
			V1.ParagraphBlock { Paragraph.Icon: CustomEmojiPageIcon or FilePageIcon or ExternalPageIcon { External.Url: not null } or IconPageIcon } => true,
			_ => false
		};

	public static WrappedNotionFile GetFileAttachment(this V1.IObject @object) 
		=> @object.GetFileAttachmentOrDefault() ?? throw new InvalidOperationException("Object type does not have file attachment property");

	public static WrappedNotionFile GetFileAttachmentOrDefault(this V1.IObject block)
		=> block switch {
			V1.AudioBlock audioBlock => new WrappedNotionFile(audioBlock.Audio),
			V1.FileBlock fileBlock => new WrappedNotionFile(fileBlock.File),
			V1.ImageBlock imageBlock => new WrappedNotionFile(imageBlock.Image),
			V1.VideoBlock videoBlock => new WrappedNotionFile(videoBlock.Video),
			V1.PDFBlock pdfBlock => new WrappedNotionFile(pdfBlock.PDF),
			V1.CalloutBlock { Callout.Icon: CustomEmojiPageIcon or FilePageIcon or ExternalPageIcon { External.Url: not null } or IconPageIcon } calloutBlock
				=> new WrappedNotionFile(calloutBlock.Callout.Icon),
			V1.ParagraphBlock { Paragraph.Icon: CustomEmojiPageIcon or FilePageIcon or ExternalPageIcon { External.Url: not null } or IconPageIcon } paragraphBlock
				=> new WrappedNotionFile(paragraphBlock.Paragraph.Icon),
			_ => default
		};

	public static ParentObject GetParent(this V1.IObject obj) 
		=> TryGetParent(obj, out var parent) ? parent : throw new InvalidOperationException($"{nameof(IObject)} of type {obj.GetType().Name} does not have a parent");

	public static bool TryGetParent(this V1.IObject obj, out ParentObject parent) {
		switch (obj) {
			case Comment comment:
				parent = new(comment.Parent);
				return true;

			case V1.Database database:
				parent = new(database.Parent);
				return true;

			case V1.DataSource datasource:
				parent = new(datasource.Parent);
				return true;

			case V1.IBlock block:
				parent = new(block.Parent);
				return true;

			case V1.Page page:
				parent = new(page.Parent);
				return true;

			case PartialUser partialUser:
			case User user:
			default:
				parent = null;
				break;
		}
		return false;
	}


}

