// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sphere10.Framework.Web.VisualRenderer;
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;

namespace LocalNotion.Core;

// The conventions by which authors write in Notion what the renderer has a block of its own for. The toggles of a header are the slides of
// its carousel, an image of a slide captioned {BACKGROUND} is the slide's picture, and a heading that an hN_typed theme draws is typed text
// whose phrases its author separated with |.
public sealed partial class CmsRenderModelBuilder {

	// The caption that makes an image of a header's toggle the picture that fills the slide.
	private const string BackgroundCaption = "{BACKGROUND}";

	// The character that separates the phrases of a typed heading in Notion.
	private const char PhraseSeparator = '|';

	// Applies the conventions to the blocks of a page and of its header, menu and footer, each under the themes in force where it is drawn.
	private static PageBase ApplyConventions(PageBase page) {
		var converted = page switch {
			VisualPage item => item with { Children = ApplyConventions(item.Children, item.Themes) },
			SectionedPage item => item with { Sections = item.Sections.Select(section => ApplyConventions(section, item.Themes)).ToArray() },
			LibraryPage { Article: not null } item => item with { Article = item.Article with { Children = ApplyConventions(item.Article.Children, item.Themes) } },
			_ => page
		};
		return converted with {
			Header = converted.Header == null ? null : ToCarousel(ApplyConventions(converted.Header, converted.Themes)),
			NavBar = converted.NavBar == null ? null : ApplyConventions(converted.NavBar, converted.Themes),
			Footer = converted.Footer == null ? null : ApplyConventions(converted.Footer, converted.Themes)
		};
	}

	// A part replaces the themes in force with its own when it names some.
	private static T ApplyConventions<T>(T part, string[] themes) where T : PagePart
		=> part with { Children = ApplyConventions(part.Children, part.Themes is { Length: > 0 } ? part.Themes : themes) };

	private static Block[] ApplyConventions(Block[] blocks, string[] themes) {
		Block[] converted = null;
		for (var index = 0; index < blocks.Length; index++) {
			var block = ApplyConventions(blocks[index], themes);
			if (ReferenceEquals(block, blocks[index]))
				continue;
			converted ??= (Block[])blocks.Clone();
			converted[index] = block;
		}
		return converted ?? blocks;
	}

	private static Block ApplyConventions(Block block, string[] themes) {
		switch (block) {
			// A heading that folds blocks stays a toggle, whatever theme draws its title.
			case Heading { Toggleable: false, Level: >= 1 and <= 3 } heading when themes.Contains("h" + heading.Level.ToString(CultureInfo.InvariantCulture) + "_typed", StringComparer.Ordinal):
				return ToTypedText(heading);
			case Container container: {
				// A block that names themes puts them in force for the blocks inside it, as the renderer does.
				var children = ApplyConventions(container.Children, container.Themes is { Length: > 0 } ? container.Themes : themes);
				return ReferenceEquals(children, container.Children) ? container : container with { Children = children };
			}
			case BulletedList list: {
				var items = ApplyConventions(list.Items, themes);
				return ReferenceEquals(items, list.Items) ? list : list with { Items = items };
			}
			case NumberedList list: {
				var items = ApplyConventions(list.Items, themes);
				return ReferenceEquals(items, list.Items) ? list : list with { Items = items };
			}
			default:
				return block;
		}
	}

	private static ListItem[] ApplyConventions(ListItem[] items, string[] themes) {
		var converted = ApplyConventions(items.Cast<Block>().ToArray(), themes);
		return converted.Zip(items).All(pair => ReferenceEquals(pair.First, pair.Second)) ? items : converted.Cast<ListItem>().ToArray();
	}

	// A typed heading, whose phrases are the pieces of its text between the separators. A piece without content is no phrase.
	private static TypedText ToTypedText(Heading heading)
		=> new() {
			Id = heading.Id,
			SourceId = heading.SourceId,
			SourceType = heading.SourceType,
			ObjectType = heading.ObjectType,
			PlainText = heading.PlainText,
			Level = heading.Level,
			Color = heading.Color,
			Phrases = SplitPhrases(heading.Content).Select(content => new Phrase { Content = content }).ToArray()
		};

	// Splits text at the separators. A separator inside a bold or a link ends that bold or link and starts it again in the next phrase, so each
	// phrase keeps the styles of its own text.
	private static object[][] SplitPhrases(object[] content) {
		var phrases = Split(content);
		return phrases.Where(phrase => phrase.Length > 0).ToArray();

		static List<object[]> Split(object[] items) {
			var phrases = new List<List<object>> { new() };
			foreach (var item in items ?? []) {
				switch (item) {
					case string text: {
						var pieces = text.Split(PhraseSeparator);
						for (var index = 0; index < pieces.Length; index++) {
							if (index > 0)
								phrases.Add([]);
							if (pieces[index].Length > 0)
								phrases[^1].Add(pieces[index]);
						}
						break;
					}
					case InlineContainer container: {
						var pieces = Split(container.Content);
						for (var index = 0; index < pieces.Count; index++) {
							if (index > 0)
								phrases.Add([]);
							if (pieces[index].Length > 0)
								phrases[^1].Add(container with { Content = pieces[index] });
						}
						break;
					}
					default:
						phrases[^1].Add(item);
						break;
				}
			}
			return phrases.Select(phrase => phrase.ToArray()).ToList();
		}
	}

	// A header's toggles are the slides of the carousel that the header is. Each run of toggles becomes one carousel, so the header's other
	// blocks keep their places. A toggleable heading is a toggle too.
	private static Header ToCarousel(Header header) {
		var children = new List<Block>();
		List<Slide> slides = null;
		foreach (var block in header.Children) {
			if (ToSlide(block) is { } slide) {
				if (slides == null) {
					slides = [];
					// The first carousel keeps the header's identity, so that what the header's templates name by it stays the same.
					children.Add(new Carousel {
						Id = children.OfType<Carousel>().Any() ? null : header.Id,
						SourceId = header.SourceId,
						SourceType = "carousel",
						ObjectType = header.ObjectType
					});
				}
				slides.Add(slide);
				children[^1] = ((Carousel)children[^1]) with { Slides = slides.ToArray() };
			} else {
				slides = null;
				children.Add(block);
			}
		}
		return children.Count == header.Children.Length && children.Zip(header.Children).All(pair => ReferenceEquals(pair.First, pair.Second))
			? header
			: header with { Children = children.ToArray() };
	}

	// The slide of a toggle, whose picture is the first image inside it captioned {BACKGROUND}. That image is taken out of its blocks.
	private static Slide ToSlide(Block block) {
		var (title, color, children) = block switch {
			Toggle toggle => (PlainText(toggle.Summary.Content), toggle.Color, toggle.Children),
			Heading { Toggleable: true } heading => (PlainText(heading.Content), heading.Color, heading.Children),
			_ => (null, Color.Default, null)
		};
		if (children == null)
			return null;
		var background = FindBackground(children);
		return new Slide {
			Id = block.Id,
			SourceId = block.SourceId,
			SourceType = block.SourceType,
			ObjectType = block.ObjectType,
			PlainText = block.PlainText,
			Title = title,
			Color = color,
			Background = background?.Url,
			Children = background == null ? children : Remove(children, background)
		};

		static Image FindBackground(IEnumerable<Block> blocks) {
			foreach (var child in blocks) {
				if (child is Image image && PlainText(image.Caption.Content).Trim() == BackgroundCaption)
					return image;
				if (child is Container container && FindBackground(container.Children) is { } found)
					return found;
			}
			return null;
		}

		static Block[] Remove(Block[] blocks, Image image)
			=> blocks
				.Where(child => !ReferenceEquals(child, image))
				.Select(child => child is Container container && container.Children.Length > 0
					? container with { Children = Remove(container.Children, image) }
					: child)
				.ToArray();
	}

	// The plain text of mixed text: its strings and the text of its inline elements.
	private static string PlainText(IEnumerable<object> content)
		=> string.Concat((content ?? []).Select(item => item switch {
			string text => text,
			InlineContainer container => PlainText(container.Content),
			Inline inline => inline.PlainText ?? string.Empty,
			_ => string.Empty
		}));
}
