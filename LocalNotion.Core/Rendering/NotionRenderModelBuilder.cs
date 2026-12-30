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
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework;
using Block = Sphere10.Framework.Web.VisualRenderer.Block;

namespace LocalNotion.Core;

/// <summary>Materializes source data and links into an independent, finite visual tree.</summary>
public sealed partial class NotionRenderModelBuilder {

	private readonly ILocalNotionRepository _repository;

	private ILinkGenerator _linkGenerator;

	private readonly ILogger _logger;

	private HostedResourceVisibility _visibility;

	// The targets that a warning already names, so that a page that links one several times is reported once.
	private readonly HashSet<string> _withheldLinks = new(StringComparer.OrdinalIgnoreCase);

	// Leave room for list/container wrappers within the renderer traversal limit.
	private const int MaximumDepth = 96;

	// How many blocks of a page are looked at for the image that a card shows as its cover.
	private const int MaximumContentImageSearch = 500;

	public NotionRenderModelBuilder(ILocalNotionRepository repository = null, ILogger logger = null) {
		_repository = repository;
		_logger = logger;
	}

	private ILinkGenerator Links => _linkGenerator ??= _repository is null ? null : LinkGeneratorFactory.Create(_repository);

	/// <summary>Builds the document of a page or database that the repository holds, with the addresses that a page in the given folder uses.</summary>
	public Sphere10.Framework.Web.VisualRenderer.Page Build(string resourceID, string outputDirectory) {
		// The stored graph of the resource says which objects it is made of.
		if (_repository is null)
			throw new InvalidOperationException("A repository is required when projecting a stored resource.");
		var resource = (TryGetResource(resourceID, out var stored) ? stored : null) as LocalNotionEditableResource
			?? throw new InvalidOperationException($"Resource '{resourceID}' is not renderable.");
		var graph = _repository.Graphs.Get(resource.ID);
		return Build(resource, graph, LoadProjectionObjects(graph), outputDirectory);
	}

	/// <summary>
	/// Builds the document of a resource from its graph and the Notion objects that the graph names. A document for HTML resolves its links and files
	/// through the repository, and one for plain text needs no repository.
	/// </summary>
	public Sphere10.Framework.Web.VisualRenderer.Page Build(
		LocalNotionEditableResource resource, NotionObjectGraph graph, IDictionary<string, IObject> objects, string outputDirectory = null,
		ProjectionPurpose purpose = ProjectionPurpose.Html
	) {
		// The root of the graph is the page or the database itself, and a database is drawn as one node.
		ArgumentNullException.ThrowIfNull(resource);
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(objects);
		if (purpose == ProjectionPurpose.Html && _repository is null)
			throw new InvalidOperationException("HTML source projection requires a repository; use the visual model directly for independent rendering.");
		var context = new ProjectionContext(resource, objects, outputDirectory, purpose);
		var root = FindObject(context, graph.ObjectID);
		var metadata = Metadata(context, root, graph.ObjectID);
		context.Active.Add(NormalizeID(graph.ObjectID));
		var children = root is Database databaseValue
			? new Block[] { MapDatabase(context, databaseValue, graph, false) }
			: MapChildren(context, graph, 0);
		var ancestors = purpose == ProjectionPurpose.Html ? GetAncestry(resource) : Array.Empty<LocalNotionResource>();
		var tags = resource.CMSProperties?.Tags ?? [];
		var isSubPage = ancestors.Skip(1).FirstOrDefault()?.Type == LocalNotionResourceType.Page;
		// How the author formatted the whole page, which only the private API tells. A theme decides what it shows of it. A page that
		// the private API was read for and that is not full width has Notion's normal width, and any other page the width of its theme.
		var fullWidth = root is Page formatted ? formatted.Format?.FullWidth ?? (formatted.SpaceId != null ? false : (bool?)null) : null;
		return new Sphere10.Framework.Web.VisualRenderer.Page {
			Id = metadata.Id,
			SourceId = metadata.SourceId,
			SourceType = metadata.SourceType,
			ObjectType = metadata.ObjectType,
			Title = resource.Title ?? string.Empty,
			Name = resource.Name ?? string.Empty,
			Description = root is Database descriptionDatabase ? Plain(descriptionDatabase.Description) : resource.CMSProperties?.Summary ?? string.Empty,
			Subtitle = new RichText { Content = root is Database subtitleDatabase ? MapRichText(context, subtitleDatabase.Description) : [] },
			Keywords = resource.Keywords?.ToArray() ?? [],
			Author = "Local Notion",
			Created = Timestamp(root is Page pageValue && pageValue.CreatedTime != default ? pageValue.CreatedTime : resource.CreatedOn),
			Updated = Timestamp(root is Page updatedPage && updatedPage.LastEditedTime != default ? updatedPage.LastEditedTime : resource.LastEditedOn),
			Icon = purpose == ProjectionPurpose.Html ? MapThumbnail(resource, resource.Thumbnail, outputDirectory) : null,
			Cover = purpose == ProjectionPurpose.Html ? ResolveUrl(resource, resource.Cover, outputDirectory) : null,
			// Notion counts the position of a cover from the bottom of the image and the renderer from its top.
			CoverPosition = root is Page { Format.CoverPosition: { } coverPosition } ? (1 - coverPosition).ClipTo(0, 1) : double.NaN,
			Width = fullWidth switch { true => PageWidth.Full, false => PageWidth.Normal, null => PageWidth.Default },
			SmallText = root is Page { Format.SmallText: true },
			Font = root is Page { Format.Font: { } font } ? MapPageFont(font) : PageFont.Default,
			TitleOnCover = tags.Contains(Constants.TagShowTitleOnBanner) || isSubPage && tags.Contains(Constants.TagShowChildPageTitleOnBanner),
			HideEmbeddedPages = tags.Contains(Constants.TagHideEmbeddedPages),
			Themes = purpose == ProjectionPurpose.Html ? _repository.DefaultThemes?.ToArray() ?? ["default"] : [],
			Children = children,
			PlainText = root is Database ? string.Empty : null
		};
	}

	// The font of a page as the renderer names it. Notion writes "serif" or "mono", and nothing for its default font.
	private static PageFont MapPageFont(string font)
		=> font.Trim().ToLowerInvariant() switch {
			"serif" => PageFont.Serif,
			"mono" => PageFont.Mono,
			_ => PageFont.Default
		};

	/// <summary>The reference that a page shows for another page or database, with the address from the given folder and the icon of the target.</summary>
	public Sphere10.Framework.Web.VisualRenderer.Reference ResolveReference(
		LocalNotionEditableResource source, string objectID, string outputDirectory, bool inline = false, bool omitIndicator = false
	) {
		// A target that cannot be linked is shown as unavailable. One that the website does not serve keeps its name.
		if (!TryResolveResourceUrl(source, objectID, RenderType.HTML, outputDirectory, out var url, out var target, out var withheld))
			return new Sphere10.Framework.Web.VisualRenderer.Reference {
				Label = withheld ? WithheldLabel(source, objectID, target) : $"Unresolved child resource {objectID}",
				Available = false,
				PlainText = Environment.NewLine
			};
		var icon = target is LocalNotionEditableResource editable ? MapThumbnail(editable, editable.Thumbnail, outputDirectory) : null;
		return new Sphere10.Framework.Web.VisualRenderer.Reference {
			Url = url,
			Label = target.Title ?? string.Empty,
			Icon = icon,
			Indicator = !omitIndicator && icon is not null,
			PlainText = Environment.NewLine
		};
	}

	// The name that stands for a page the website does not serve. A row that the repository holds only as an object goes by its own title, and
	// not by the name of the database that holds it.
	private string WithheldLabel(LocalNotionEditableResource source, string objectID, LocalNotionResource target) {
		var storedID = FindStoredObjectID(source, objectID);
		return NormalizeID(storedID) != NormalizeID(target.ID) && _repository.Objects.TryGet(storedID, out var held) && held is Page row
			? row.GetTextTitle() ?? string.Empty
			: target.Title ?? string.Empty;
	}

	/// <summary>Builds the breadcrumb that leads to a page or database of the repository, with the addresses that a page in the given folder uses.</summary>
	internal Breadcrumb BuildBreadcrumb(string resourceID, string outputDirectory) {
		// The trail is made from the resource alone, so no objects of the page are loaded.
		var resource = (TryGetResource(resourceID, out var stored) ? stored : null) as LocalNotionEditableResource
			?? throw new InvalidOperationException($"Resource '{resourceID}' is not renderable.");
		return MapBreadcrumb(new ProjectionContext(resource, new Dictionary<string, IObject>(), outputDirectory, ProjectionPurpose.Html));
	}

	// The Notion objects that the graph of a resource names, read from the repository as far down as the mapper renders.
	private IDictionary<string, IObject> LoadProjectionObjects(NotionObjectGraph graph) {
		// The graph is walked breadth first, and an object is read once however often the graph names it.
		var objects = new Dictionary<string, IObject>();
		var visited = new HashSet<NotionObjectGraph>(ReferenceEqualityComparer.Instance);
		var attemptedIDs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var pending = new Queue<(NotionObjectGraph Node, int Depth)>();
		pending.Enqueue((graph, 0));
		while (pending.TryDequeue(out var entry)) {
			if (entry.Node is null || !visited.Add(entry.Node))
				continue;
			if (attemptedIDs.Add(NormalizeID(entry.Node.ObjectID)))
				foreach (var candidate in IDCandidates(entry.Node.ObjectID))
					if (_repository.Objects.TryGet(candidate, out var source) && source is not null) {
						objects[candidate] = source;
						break;
					}
			// Do not traverse beyond what the mapper can render. Breadth-first order
			// preserves the shallowest route when a graph instance appears repeatedly.
			if (entry.Depth >= MaximumDepth)
				continue;
			foreach (var child in entry.Node.Children ?? [])
				pending.Enqueue((child, entry.Depth + 1));
		}
		return objects;
	}

	// The nodes of the children of a graph node.
	private Block[] MapChildren(ProjectionContext context, NotionObjectGraph parent, int depth) {
		// A run of numbered items or of bulleted items becomes one list, and every other child is mapped on its own.
		var children = parent.Children ?? [];
		var result = new List<Block>();
		for (var index = 0; index < children.Length;) {
			var sourceObject = FindObject(context, children[index]?.ObjectID);
			var numbered = sourceObject is NumberedListItemBlock;
			if (numbered || sourceObject is BulletedListItemBlock) {
				var items = new List<ListItem>();
				do {
					var mapped = MapNode(context, children[index++], depth + 1);
					items.Add(mapped as ListItem ?? new ListItem { Children = [mapped] });
					sourceObject = index < children.Length ? FindObject(context, children[index]?.ObjectID) : null;
				} while (numbered ? sourceObject is NumberedListItemBlock : sourceObject is BulletedListItemBlock);
				result.Add(numbered ? new NumberedList { Items = items.ToArray() } : new BulletedList { Items = items.ToArray() });
			} else
				result.Add(MapNode(context, children[index++], depth + 1));
		}
		return result.ToArray();
	}

	// The node that the renderer draws for one object of the graph, with everything beneath it.
	private Block MapNode(ProjectionContext context, NotionObjectGraph graph, int depth) {
		// A missing node, a cycle and content that lies too deep are shown as unsupported blocks, so they do not fail the page.
		if (graph is null)
			return new Sphere10.Framework.Web.VisualRenderer.Unsupported {
				Kind = "missing",
				Diagnostic = "Missing graph node.",
				PlainText = Environment.NewLine
			};
		var source = FindObject(context, graph.ObjectID);
		var metadata = Metadata(context, source, graph.ObjectID);
		if (depth > MaximumDepth || !context.Active.Add(NormalizeID(graph.ObjectID)))
			return WithMetadata(new Sphere10.Framework.Web.VisualRenderer.Unsupported {
				Kind = "cyclic-reference",
				Diagnostic = "Source content exceeds the traversal depth or contains a cycle.",
				PlainText = Environment.NewLine
			}, metadata);
		try {
			Block[] Children() => MapChildren(context, graph, depth);
			Block[] OwnedChildren() => source is Sphere10.Framework.Web.Notion.V1.Block { HasChildren: true } ? Children() : [];
			Block node = source switch {
				LocalNotion.Core.ParagraphBlock item => new Paragraph {
					Content = MapRichText(context, item.Paragraph?.RichText),
					Color = MapColor(item.Paragraph?.Color),
					Children = OwnedChildren()
				},
				HeadingOneBlock item => new Heading {
					Level = 1,
					Content = MapRichText(context, item.Heading_1?.RichText),
					Color = MapColor(item.Heading_1?.Color),
					Toggleable = item.Heading_1?.IsToggleable ?? false,
					Children = OwnedChildren()
				},
				HeadingTwoBlock item => new Heading {
					Level = 2,
					Content = MapRichText(context, item.Heading_2?.RichText),
					Color = MapColor(item.Heading_2?.Color),
					Toggleable = item.Heading_2?.IsToggleable ?? false,
					Children = OwnedChildren()
				},
				HeadingThreeBlock item => new Heading {
					Level = 3,
					Content = MapRichText(context, item.Heading_3?.RichText),
					Color = MapColor(item.Heading_3?.Color),
					Toggleable = item.Heading_3?.IsToggleable ?? false,
					Children = OwnedChildren()
				},
				HeadingFourBlock item => new Heading {
					Level = 4,
					Content = MapRichText(context, item.Heading_4?.RichText),
					Color = MapColor(item.Heading_4?.Color),
					Toggleable = item.Heading_4?.IsToggleable ?? false,
					Children = OwnedChildren()
				},
				LocalNotion.Core.QuoteBlock item => new Quote {
					Content = MapRichText(context, item.Quote?.RichText),
					Color = MapColor(item.Quote?.Color),
					Children = OwnedChildren(),
					PlainText = "\"" + PlainText(item.Quote?.RichText) + "\"" + Environment.NewLine
				},
				LocalNotion.Core.CalloutBlock item => new Callout {
					Content = MapRichText(context, item.Callout?.RichText),
					Color = MapColor(item.Callout?.Color),
					Icon = MapIcon(context, item.Callout?.Icon),
					Children = OwnedChildren()
				},
				LocalNotion.Core.ToDoBlock item => new ToDo {
					Content = MapRichText(context, item.ToDo?.RichText),
					Color = MapColor(item.ToDo?.Color),
					Checked = item.ToDo?.IsChecked ?? false,
					Children = OwnedChildren()
				},
				LocalNotion.Core.ToggleBlock item => new Toggle {
					Summary = new RichText { Content = MapRichText(context, item.Toggle?.RichText) },
					Color = MapColor(item.Toggle?.Color),
					Children = OwnedChildren()
				},
				BulletedListItemBlock item => new ListItem {
					Content = MapRichText(context, item.BulletedListItem?.RichText),
					Color = MapColor(item.BulletedListItem?.Color),
					Children = OwnedChildren()
				},
				NumberedListItemBlock item => new ListItem {
					Content = MapRichText(context, item.NumberedListItem?.RichText),
					Color = MapColor(item.NumberedListItem?.Color),
					Children = OwnedChildren()
				},
				LocalNotion.Core.TabBlock => MapTabs(context, graph, depth),
				LocalNotion.Core.ColumnBlock item => new Column {
					Width = item.Column?.WidthRatio ?? 0,
					Children = OwnedChildren()
				},
				LocalNotion.Core.ColumnListBlock => MapColumns(context, graph, depth),
				LocalNotion.Core.TableBlock item => MapTable(context, graph, item, depth),
				LocalNotion.Core.TableRowBlock item => new TableRow {
					Cells = (item.TableRow?.Cells ?? []).Select(cell => new TableCell { Content = MapRichText(context, cell) }).ToArray()
				},
				LocalNotion.Core.CodeBlock item => MapCode(context, item),
				LocalNotion.Core.EquationBlock item => new Sphere10.Framework.Web.VisualRenderer.EquationBlock {
					Expression = item.Equation?.Expression ?? string.Empty
				},
				LocalNotion.Core.DividerBlock => new Divider(),
				Page item => MapReferenceBlock(Reference(context, item.Id, true), true),
				ChildPageBlock item => MapReferenceBlock(Reference(context, item.Id, true), true),
				LinkToPageBlock item => MapReferenceBlock(Reference(context, item.LinkToPage?.GetId(), false), false),
				// A database that went to the trash is not drawn, although the stored blocks of its page may still name it.
				Database { InTrash: true } => new Group { Children = [] },
				Database item => MapDatabase(context, item, graph, true),
				ChildDatabaseBlock item => MapChildDatabase(context, item),

				// Synced content is the content itself, wherever it was first written.
				SyncedBlockBlock => new Group { Children = OwnedChildren() },

				// A template button, which Notion no longer creates, is drawn as a toggle that holds what the button would add.
				LocalNotion.Core.TemplateBlock item => new Toggle {
					Summary = new RichText { Content = MapRichText(context, item.Template?.RichText) },
					Children = OwnedChildren()
				},
				LinkPreviewBlock item => new Bookmark {
					Url = item.LinkPreview?.Url ?? string.Empty,
					Title = item.LinkPreview?.Url ?? string.Empty,
					PlainText = (item.LinkPreview?.Url ?? string.Empty) + Environment.NewLine
				},
				MeetingNotesBlock item => MapMeetingNotes(context, item.MeetingNotes?.Title, OwnedChildren()),
#pragma warning disable CS0618 // The type Notion used for meeting notes before it renamed the block is still read from older repositories.
				TranscriptionBlock item => MapMeetingNotes(context, item.Transcription?.Title, OwnedChildren()),
#pragma warning restore CS0618
				LocalNotion.Core.BreadcrumbBlock => MapBreadcrumb(context),
				LocalNotion.Core.TableOfContentsBlock item => new TableOfContents {
					Color = MapColor(item.TableOfContents?.Color),
					PlainText = "Table of Contents" + Environment.NewLine
				},
				AudioBlock item => MapMedia<Audio>(context, item.Audio, item.Format) with {
					PlainText = $"Audio ({item.Audio})" + Environment.NewLine
				},
				ImageBlock item => MapMedia<Image>(context, item.Image, item.Format) with {
					PlainText = $"Image ({item.Image}) {item.Image?.Caption}" + Environment.NewLine
				},
				FileBlock item => MapMedia<Sphere10.Framework.Web.VisualRenderer.File>(context, item.File, item.Format) with {
					PlainText = PlainText(item.File?.Caption) + Environment.NewLine
				},
				PDFBlock item => MapMedia<Pdf>(context, item.PDF, item.Format) with {
					PlainText = PlainText(item.PDF?.Caption) + $"PDF: {item.PDF}"
				},
				VideoBlock item => MapVideo(context, item),
				EmbedBlock item => MapEmbed(context, item),
				LocalNotion.Core.BookmarkBlock item => MapBookmark(context, item),
				User item => new Paragraph {
					Content = [MapPerson(item)],
					PlainText = PersonText(item)
				},
				_ => Unsupported(source)
			};
			return WithMetadata(node, metadata);
		} finally {
			context.Active.Remove(NormalizeID(graph.ObjectID));
		}
	}

	// The preview image or site icon of a bookmark, which is a file of the repository when a pull stored it and otherwise the address it has on the web.
	private string ResolveBookmarkFile(ProjectionContext context, string address)
		=> string.IsNullOrWhiteSpace(address) ? string.Empty
			: LocalNotionRenderLink.TryParse(address, out _) ? ResolveUrl(context.Resource, address, context.OutputDirectory)
			: address;

	// The bookmark of a link, with the title, summary and images that a pull stored for its address.
	private Bookmark MapBookmark(ProjectionContext context, LocalNotion.Core.BookmarkBlock block) {
		// A bookmark that was not stored shows the address as its title.
		var url = block.Bookmark?.Url ?? string.Empty;
		var bookmark = context.Resource.Bookmarks?.FirstOrDefault(item => item.Url == url);
		return new Bookmark {
			Url = url,
			Title = bookmark?.Title ?? url,
			Description = bookmark?.Summary ?? string.Empty,
			Image = ResolveBookmarkFile(context, bookmark?.ImageUrl),
			Icon = ResolveBookmarkFile(context, bookmark?.IconUrl),
			Caption = new RichText { Content = MapRichText(context, block.Bookmark?.Caption) }
		};
	}

	// A database that a page shows but that was not pulled with it, such as a linked view of a database elsewhere. It is a link to the
	// database when the repository holds it, and otherwise its title.
	private Block MapChildDatabase(ProjectionContext context, ChildDatabaseBlock block) {
		// Plain text has no links, so it names the database as well.
		var title = block.ChildDatabase?.Title ?? string.Empty;
		if (context.Purpose == ProjectionPurpose.Html && TryGetResource(block.Id, out _))
			return MapReferenceBlock(Reference(context, block.Id, true), true);
		return new Paragraph {
			Content = [title],
			PlainText = title + Environment.NewLine
		};
	}

	// The block that shows a reference to a page or database on its own line, or as the page embedded in its parent.
	private static ReferenceBlock MapReferenceBlock(Sphere10.Framework.Web.VisualRenderer.Reference reference, bool embedded) => new() {
		Url = reference.Url,
		Label = reference.Label,
		Icon = reference.Icon,
		Indicator = reference.Indicator,
		Available = reference.Available,
		Embedded = embedded,
		PlainText = Environment.NewLine
	};

	// The notes of a meeting, which are a toggle under the title of the meeting that holds its summary, notes and transcript.
	private Toggle MapMeetingNotes(ProjectionContext context, IEnumerable<RichTextBase> title, Block[] children) {
		// A meeting that was never given a title is named for what it is.
		var text = MapRichText(context, title);
		return new Toggle {
			Summary = new RichText { Content = text.Length > 0 ? text : ["Meeting notes"] },
			Children = children
		};
	}

	// The tabs of a tab block, in which each paragraph beneath the block is one tab that holds the children of the paragraph.
	private Tabs MapTabs(ProjectionContext context, NotionObjectGraph graph, int depth) {
		// A paragraph becomes a tab with its text, its colour and the icon of its source. A tab's title is plain text.
		var panels = (graph.Children ?? []).Select(child => {
			var node = MapNode(context, child, depth + 1);
			if (node is not Paragraph paragraph)
				return node; // Preserve unexpected source content rather than dropping it.
			var source = FindObject(context, child.ObjectID) as LocalNotion.Core.ParagraphBlock;
			return WithMetadata<Block>(new Tab {
				Title = ContentText(paragraph.Content),
				Color = paragraph.Color,
				Icon = MapIcon(context, source?.Paragraph?.Icon),
				Children = paragraph.Children
			}, MetadataOf(paragraph));
		}).ToArray();
		return new Tabs { Children = panels };
	}

	// The text that some content shows, without its styles and links, for a place that takes plain text.
	private static string ContentText(IEnumerable<object> content)
		=> string.Concat((content ?? []).Select(item => item switch {
			string text => text,
			Break => "\n",
			InlineContainer container => ContentText(container.Content),
			Sphere10.Framework.Web.VisualRenderer.Reference reference => reference.Label,
			Sphere10.Framework.Web.VisualRenderer.Person person => person.Name,
			Sphere10.Framework.Web.VisualRenderer.Equation equation => equation.Expression,
			Badge badge => badge.Text,
			Inline inline => inline.PlainText ?? string.Empty,
			_ => string.Empty
		}));

	// The columns of a column list.
	private Columns MapColumns(ProjectionContext context, NotionObjectGraph graph, int depth) {
		// A child that is not a column is wrapped in one, which takes the metadata of the child.
		var columns = (graph.Children ?? [])
			.Select(child => MapNode(context, child, depth + 1))
			.Select(node => node as Column ?? WithMetadata(new Column { Children = [node] }, MetadataOf(node)))
			.ToArray<Block>();
		return new Columns { Children = columns };
	}

	// The table of a table block, whose rows are the row blocks beneath it.
	private Table MapTable(ProjectionContext context, NotionObjectGraph graph, LocalNotion.Core.TableBlock table, int depth) {
		// Only row blocks are rows, and a table without children is a line break in plain text.
		var rows = table.HasChildren
			? (graph.Children ?? []).Select(child => MapNode(context, child, depth + 1)).OfType<TableRow>().ToArray()
			: [];
		// Preserve the existing renderer's interpretation, independent of the API names.
		var rowHeader = table.Table?.HasRowHeader ?? false;
		var columnHeader = table.Table?.HasColumnHeader ?? false;
		return new Table {
			ColumnCount = table.Table?.TableWidth ?? 0,
			Header = (rowHeader, columnHeader) switch {
				(true, true) => TableHeader.Both,
				(true, false) => TableHeader.Row,
				(false, true) => TableHeader.Column,
				_ => TableHeader.None
			},
			Columns = MapColumnWidths(table.Table).Select(width => new TableColumn { Width = width }).ToArray(),
			Rows = rows,
			PlainText = table.HasChildren ? null : Environment.NewLine
		};
	}

	// Notion's own application tells the width of each column, which the official API does not return. Notion stores a width only for
	// a column its author resized and draws every other column at its default width, so once a table has one width each column gets
	// one; otherwise a column without a width would shrink to its narrowest word beside the authored ones. A table without any width
	// keeps none and is drawn as the theme draws tables.
	private static int[] MapColumnWidths(LocalNotion.Core.TableBlock.Info info) {
		var authored = info?.Columns.ToEmptyIfNull().Select(column => column?.Width is { } width and > 0 ? (int?)Math.Round(width) : null).ToArray() ?? [];
		if (!authored.Any(width => width.HasValue))
			return [];
		return Enumerable.Range(0, Math.Max(info.TableWidth, authored.Length)).Select(index => index < authored.Length && authored[index].HasValue ? authored[index].Value : NotionDefaultColumnWidth).ToArray();
	}

	// The width, in CSS pixels, at which Notion draws a table column that its author has not resized.
	private const int NotionDefaultColumnWidth = 120;

	// The node of a code block, which shows its code or, for an HTML block captioned {INJECT}, is the markup itself and, for a JSON or XML
	// block captioned {FORM}, is the form it declares.
	private Block MapCode(ProjectionContext context, LocalNotion.Core.CodeBlock blockValue) {
		// An HTML block whose caption is {INJECT} is written into the page as markup, and its plain text is the code.
		var code = Plain(blockValue.Code?.RichText);
		if (blockValue.Code?.Language == "html" && Plain(blockValue.Code.Caption).Trim() == "{INJECT}")
			return new Html {
				Markup = code,
				PlainText = PlainText(blockValue.Code.RichText) + Environment.NewLine
			};

		// A form whose definition cannot be used stays the code its author wrote.
		if (IsForm(blockValue) && MapForm(context, code) is { } form)
			return form;
		return new Sphere10.Framework.Web.VisualRenderer.CodeBlock {
			Code = code,
			Language = MapCodeLanguage(blockValue.Code?.Language),
			Caption = new RichText { Content = MapRichText(context, blockValue.Code?.Caption) },
			PlainText = PlainText(blockValue.Code?.RichText) + Environment.NewLine
		};
	}

	private static CodeLanguage MapCodeLanguage(string language) {
		var identifier = (language ?? string.Empty).Replace("#", "Sharp").Replace("+", "Plus")
			.Replace("-", string.Empty).Replace(".", string.Empty).Replace(" ", string.Empty);
		return Enum.TryParse<CodeLanguage>(identifier, true, out var parsed) &&
			   string.Equals(Enum.GetName(parsed), identifier, StringComparison.OrdinalIgnoreCase)
			? parsed
			: CodeLanguage.Text;
	}

	// The reference to a page or database. Plain text shows none, so nothing is resolved for it.
	private Sphere10.Framework.Web.VisualRenderer.Reference Reference(ProjectionContext context, string id, bool omitIndicator)
		=> context.Purpose == ProjectionPurpose.Text
			? new Sphere10.Framework.Web.VisualRenderer.Reference { Label = string.Empty, Available = false, PlainText = Environment.NewLine }
			: ResolveReference(context.Resource, id, context.OutputDirectory, omitIndicator: omitIndicator);

	// The metadata of a node, which names its source and gives it an anchor that is unique in the document.
	private NodeMetadata Metadata(ProjectionContext context, IObject source, string id) {
		// An object that the document shows more than once gets a numbered anchor from its second occurrence on.
		var normalized = NormalizeID(id);
		var count = context.Occurrences.TryGetValue(normalized, out var seen) ? seen : 0;
		context.Occurrences[normalized] = count + 1;
		return new NodeMetadata(
			Id: count == 0 ? normalized : normalized + "-" + (count + 1),
			SourceId: id,
			SourceType: source is IBlock blockValue ? blockValue.Type.ToString().Replace('_', '-') : source?.GetType().Name ?? "missing",
			ObjectType: source?.Object.ToString().ToLowerInvariant().Replace('_', '-') ?? "block"
		);
	}

	// The metadata that a node carries.
	private static NodeMetadata MetadataOf(Node node) => new(node.Id, node.SourceId, node.SourceType, node.ObjectType);

	// A node with the metadata of its source in place of its own.
	private static T WithMetadata<T>(T node, NodeMetadata metadata) where T : Node
		=> (T)((Node)node with { Id = metadata.Id, SourceId = metadata.SourceId, SourceType = metadata.SourceType, ObjectType = metadata.ObjectType });

	// The block that stands for content the mapper has no node for, with the source as its diagnostic.
	private static Sphere10.Framework.Web.VisualRenderer.Unsupported Unsupported(object source) => new() {
		Kind = source?.GetType().Name ?? "missing",
		Diagnostic = Diagnostic(source),
		PlainText = Environment.NewLine
	};

	// The Notion object with an identifier, taken from the objects of the projection and then, for HTML, from the repository.
	private IObject FindObject(ProjectionContext context, string id) {
		// The identifier is tried in every form that it can be written in.
		foreach (var candidate in IDCandidates(id))
			if (context.Objects.TryGetValue(candidate, out var source))
				return source;
		if (context.Purpose == ProjectionPurpose.Html)
			foreach (var candidate in IDCandidates(id))
				if (_repository.Objects.TryGet(candidate, out var source))
					return source;
		return null;
	}

	private LocalNotionResource[] GetAncestry(LocalNotionResource resource) {
		var items = new List<LocalNotionResource>();
		var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		while (resource is not null && ids.Add(NormalizeID(resource.ID)) && items.Count < MaximumDepth) {
			items.Add(resource);
			if (string.IsNullOrWhiteSpace(resource.ParentResourceID) || !TryGetResource(resource.ParentResourceID, out resource))
				break;
		}
		return items.ToArray();
	}

	// A time of the repository as the page tells it, or the minimum for a time that is not known.
	private static DateTimeOffset Timestamp(DateTime value)
		=> value == default ? DateTimeOffset.MinValue : new DateTimeOffset(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value);

	// The colour of the renderer that a Notion colour stands for.
	private static Sphere10.Framework.Web.VisualRenderer.Color MapColor(Sphere10.Framework.Web.Notion.V1.Color? colorValue) => MapColor(colorValue?.ToString());

	// The colour of the renderer by the name that Notion gives it, read without its underscores. A name that the renderer does not have is the default.
	private static Sphere10.Framework.Web.VisualRenderer.Color MapColor(string colorValue)
		=> Enum.TryParse<Sphere10.Framework.Web.VisualRenderer.Color>(
			colorValue?.Replace("_", string.Empty), true, out Sphere10.Framework.Web.VisualRenderer.Color visual
		)
			? visual
			: Sphere10.Framework.Web.VisualRenderer.Color.Default;

	private static string EnumToken<T>(T value)
		where T : struct, Enum
		=> value.GetAttribute<EnumMemberAttribute>()?.Value?.Replace('_', '-') ?? value.ToString().ToLowerInvariant();

	private static string Diagnostic(object value) {
		try { return Tools.Json.WriteToString(value ?? "NULL"); } catch { return value?.GetType().Name ?? "NULL"; }
	}

	private static string Plain(IEnumerable<RichTextBase> text)
		=> string.Concat((text ?? []).Select(
			item => item?.PlainText ?? (item as RichTextText)?.Text?.Content ?? (item as RichTextEquation)?.Equation?.Expression ?? string.Empty
		));

	#region Inner Types

	// What a node tells of its source: its anchor in the document, the identifier of the source and the kinds of object and block it is.
	private sealed record NodeMetadata(string Id, string SourceId, string SourceType, string ObjectType);

	private sealed class ProjectionContext(
		LocalNotionEditableResource resource, IDictionary<string, IObject> objects, string outputDirectory, ProjectionPurpose purpose
	) {

		public LocalNotionEditableResource Resource { get; } = resource;

		public IDictionary<string, IObject> Objects { get; } = objects;

		public string OutputDirectory { get; } = outputDirectory;

		public ProjectionPurpose Purpose { get; } = purpose;

		public HashSet<string> Active { get; } = new(StringComparer.OrdinalIgnoreCase);

		public Dictionary<string, int> Occurrences { get; } = new(StringComparer.OrdinalIgnoreCase);
	}

	#endregion
}
