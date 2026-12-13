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
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework;

namespace LocalNotion.Core;

public sealed partial class NotionRenderModelBuilder {

	// The icon of a page or database, which is its emoji or its thumbnail image.
	private Icon MapThumbnail(LocalNotionEditableResource owner, LocalNotionThumbnail thumbnail, string outputDirectory) => thumbnail?.Type switch {
		ThumbnailType.Emoji => new Icon { Emoji = thumbnail.Data, AltText = owner.Title ?? string.Empty },
		ThumbnailType.Image => new Icon { Url = ResolveUrl(owner, thumbnail.Data, outputDirectory), AltText = owner.Title ?? string.Empty },
		_ => null
	};

	// The icon that a block or a page carries, which is an emoji or an image that is addressed from the page.
	private Icon MapIcon(ProjectionContext context, IPageIcon icon) {
		// Plain text shows an emoji and no image.
		if (icon is null)
			return null;
		if (icon is EmojiPageIcon emoji)
			return new Icon { Emoji = emoji.Emoji };
		if (context.Purpose == ProjectionPurpose.Text)
			return null;
		var rawUrl = icon switch {
			FilePageIcon file => file.File?.Url,
			ExternalPageIcon external => external.External?.Url,
			CustomEmojiPageIcon custom => custom.CustomEmoji?.Url,
			IconPageIcon builtIn => builtIn.GetIconUrl(),
			FileObject file => file switch { ExternalFile external => external.External?.Url, UploadedFile uploaded => uploaded.File?.Url, _ => null },
			_ => null
		};
		return string.IsNullOrWhiteSpace(rawUrl) ? null : new Icon { Url = ResolveUrl(context.Resource, rawUrl, context.OutputDirectory) };
	}

	// The size and place its author gave a block, which Notion's own application tells and the official API does not. A block
	// without them is left to the page.
	private static MediaBlock Sized(MediaBlock media, BlockFormat format)
		=> format is null
			? media
			: media with {
				Width = format.Width is > 0 ? (int)Math.Round(format.Width.Value) : null,
				Height = format.Height is > 0 ? (int)Math.Round(format.Height.Value) : null,
				AspectRatio = format.AspectRatio is > 0 ? format.AspectRatio : null,
				Alignment = format.Alignment switch {
					"left" => MediaAlignment.Left,
					"center" => MediaAlignment.Center,
					"right" => MediaAlignment.Right,
					_ => MediaAlignment.Default
				},
				Span = format.FullWidth == true ? MediaSpan.FullWidth : format.PageWidth == true ? MediaSpan.PageWidth : MediaSpan.Natural
			};

	// The media node of a file, with its address from the page, its file name, its caption and the size its author gave it.
	private MediaBlock MapMedia(ProjectionContext context, FileObject file, MediaType type, BlockFormat format = null) {
		// The file name is the last part of the address, without its query and fragment.
		var rawUrl = FileUrl(file);
		var urlValue = context.Purpose == ProjectionPurpose.Text ? rawUrl : ResolveMediaUrl(context.Resource, file, context.OutputDirectory);
		var displayUrl = urlValue ?? string.Empty;
		var pathValue = Uri.TryCreate(displayUrl, UriKind.Absolute, out var uriValue) && uriValue.Scheme is "http" or "https"
			? uriValue.AbsolutePath
			: displayUrl.Split('?', '#')[0];
		return Sized(new MediaBlock {
			Type = type,
			Url = urlValue ?? string.Empty,
			FileName = Uri.UnescapeDataString(Path.GetFileName(pathValue) ?? string.Empty),
			Caption = MapRichText(context, file?.Caption),
			AltText = Plain(file?.Caption)
		}, format);
	}

	// The node of a video, which is the player of its platform when the address belongs to a video sharing site.
	private VisualNode MapVideo(ProjectionContext context, VideoBlock block) {
		// A video without an address cannot be shown.
		var rawUrl = FileUrl(block.Video);
		if (string.IsNullOrWhiteSpace(rawUrl))
			return Unsupported(block) with { PlainTextOverride = string.Empty };
		MediaBlock media = MapMedia(context, block.Video, MediaType.Video, block.Format);
		if (block.Video is ExternalFile && Tools.Url.IsVideoSharingUrl(rawUrl, out var platform, out var videoID)
			&& Enum.TryParse<EmbedProvider>(platform.ToString(), out var provider))
			return media with {
				Provider = provider,
				ProviderId = videoID,
				PlainTextOverride = $"[{platform}]({videoID}) {block.Video.Caption} " + Environment.NewLine
			};
		return media with { PlainTextOverride = $"[Video]({rawUrl}) {block.Video.Caption} " + Environment.NewLine };
	}

	// The node of an embed, which is a tweet, the player of a video sharing site or, for any other address, a frame that shows it.
	private VisualNode MapEmbed(ProjectionContext context, EmbedBlock block) {
		// An embed without an address cannot be shown.
		var rawUrl = block.Embed?.Url;
		if (string.IsNullOrWhiteSpace(rawUrl))
			return Unsupported(block) with { PlainTextOverride = string.Empty };
		if (rawUrl.Contains("twitter", StringComparison.OrdinalIgnoreCase) || rawUrl.Contains("x.com", StringComparison.OrdinalIgnoreCase))
			return Sized(new MediaBlock {
				Type = MediaType.Embed,
				Provider = EmbedProvider.Twitter,
				Caption = MapRichText(context, block.Embed.Caption),
				Url = context.Purpose == ProjectionPurpose.Text
					? rawUrl
					: ResolveUrl(context.Resource, rawUrl.Replace("https://x.com", "https://twitter.com"), context.OutputDirectory),
				PlainTextOverride = rawUrl + Environment.NewLine
			}, block.Format);
		if (Tools.Url.IsVideoSharingUrl(rawUrl, out var platform, out var videoID)
			&& Enum.TryParse<EmbedProvider>(platform.ToString(), out var provider))
			return Sized(new MediaBlock {
				Type = MediaType.Embed,
				Provider = provider,
				ProviderId = videoID,
				Url = context.Purpose == ProjectionPurpose.Text ? rawUrl : ResolveUrl(context.Resource, rawUrl, context.OutputDirectory),
				Caption = MapRichText(context, block.Embed.Caption),
				PlainTextOverride = Environment.NewLine
			}, block.Format);

		// Any other address is shown in a frame, at the address Notion itself shows when that differs from the one pasted.
		var frameUrl = block.Format?.DisplaySource.ToNullWhenWhitespace() ?? rawUrl;
		return Sized(new MediaBlock {
			Type = MediaType.Embed,
			Url = frameUrl,
			Caption = MapRichText(context, block.Embed.Caption),
			AltText = Plain(block.Embed.Caption),
			PlainTextOverride = rawUrl + Environment.NewLine
		}, block.Format);
	}

	private static string FileUrl(FileObject file) => file switch {
		ExternalFile external => external.External?.Url ?? string.Empty,
		UploadedFile uploaded => uploaded.File?.Url ?? string.Empty,
		_ => string.Empty
	};

	// The breadcrumb of the resource that is being projected.
	private Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock MapBreadcrumb(ProjectionContext context) {
		// Plain text has no breadcrumb.
		if (context.Purpose == ProjectionPurpose.Text)
			return new Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock { PlainTextOverride = string.Empty };
		var ancestry = GetAncestry(context.Resource);
		var last = ancestry.LastOrDefault();
		// The legacy generator walks repository ancestry without a cycle guard.
		if (ancestry.Length >= MaximumDepth || last?.ParentResourceID is not null && ancestry.Any(item => NormalizeID(item.ID) == NormalizeID(last.ParentResourceID)))
			return Fallback();
		try {
			var breadcrumb = new BreadCrumbGenerator(_repository, Links).CalculateBreadcrumb(context.Resource);
			return new Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock {
				Items = breadcrumb.Trail.Select(item => {
					var thumbnailOwner = ancestry.OfType<LocalNotionEditableResource>().FirstOrDefault(ancestor => ancestor.Thumbnail?.Data == item.Data)
						?? context.Resource;
					Icon icon = item.Traits.HasFlag(BreadCrumbItemTraits.HasEmojiIcon)
						? new Icon { Emoji = item.Data }
						: item.Traits.HasFlag(BreadCrumbItemTraits.HasImageIcon)
							? new Icon { Url = ResolveUrl(thumbnailOwner, item.Data, context.OutputDirectory) }
							: null;
					return new BreadcrumbItem {
						IsCurrent = item.Traits.HasFlag(BreadCrumbItemTraits.IsCurrentPage),
						Reference = new Sphere10.Framework.Web.VisualRenderer.Reference {
							Label = item.Text ?? string.Empty,
							Url = _repository.Paths.Mode == LocalNotionMode.Offline
								? RebaseRelativeUrl(context.Resource, item.Url, context.OutputDirectory, true)
								: ResolveUrl(context.Resource, item.Url, context.OutputDirectory),
							Icon = icon,
							IsAvailable = item.Traits.HasFlag(BreadCrumbItemTraits.HasUrl)
						}
					};
				}).ToArray(),
				PlainTextOverride = string.Empty
			};
		} catch (Exception error) when (error is not OperationCanceledException) {
			_logger?.Warning($"Unable to project complete breadcrumbs for '{context.Resource.Title}': {error.Message}");
			return Fallback();
		}

		// The trail of the resource's ancestors, for when the complete breadcrumb cannot be made.
		Sphere10.Framework.Web.VisualRenderer.BreadcrumbBlock Fallback() => new() {
			Items = ancestry.Reverse().Select(item => new BreadcrumbItem {
				IsCurrent = item.ID == context.Resource.ID,
				Reference = ResolveReference(context.Resource, item.ID, context.OutputDirectory, omitIndicator: true)
			}).ToArray(),
			PlainTextOverride = string.Empty
		};
	}
}
