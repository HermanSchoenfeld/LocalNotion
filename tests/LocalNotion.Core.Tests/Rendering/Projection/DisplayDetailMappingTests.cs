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
using NUnit.Framework;
using Visual = Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Guards the rule that every detail which Local Notion reads from Notion beyond the official API, and which changes how a page looks, has a
/// home in the visual model. A member added to one of the private API's format records fails here until it is mapped.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.All)]
public class DisplayDetailMappingTests {

	// Each display member of the private API's records, and the member of the visual model that carries it. A value that the builder resolves,
	// such as a group's identity or the manual order of rows, is carried by the member that holds the result.
	private static readonly Dictionary<(Type Source, string Member), (Type Visual, string Member)> Mappings = new() {
		[(typeof(PageFormat), nameof(PageFormat.FullWidth))] = (typeof(Visual.Page), nameof(Visual.Page.Width)),
		[(typeof(PageFormat), nameof(PageFormat.SmallText))] = (typeof(Visual.Page), nameof(Visual.Page.SmallText)),
		[(typeof(PageFormat), nameof(PageFormat.Font))] = (typeof(Visual.Page), nameof(Visual.Page.Font)),
		[(typeof(PageFormat), nameof(PageFormat.CoverPosition))] = (typeof(Visual.Page), nameof(Visual.Page.CoverPosition)),
		[(typeof(PageFormat), nameof(PageFormat.CardCoverPosition))] = (typeof(Visual.Record), nameof(Visual.Record.CoverPosition)),
		[(typeof(BlockFormat), nameof(BlockFormat.Width))] = (typeof(Visual.Media), nameof(Visual.Media.Width)),
		[(typeof(BlockFormat), nameof(BlockFormat.Height))] = (typeof(Visual.Media), nameof(Visual.Media.Height)),
		[(typeof(BlockFormat), nameof(BlockFormat.AspectRatio))] = (typeof(Visual.Media), nameof(Visual.Media.AspectRatio)),
		[(typeof(BlockFormat), nameof(BlockFormat.FullWidth))] = (typeof(Visual.Media), nameof(Visual.Media.Span)),
		[(typeof(BlockFormat), nameof(BlockFormat.PageWidth))] = (typeof(Visual.Media), nameof(Visual.Media.Span)),
		[(typeof(BlockFormat), nameof(BlockFormat.PreserveScale))] = (typeof(Visual.Media), nameof(Visual.Media.PreserveScale)),
		[(typeof(BlockFormat), nameof(BlockFormat.Alignment))] = (typeof(Visual.Media), nameof(Visual.Media.Align)),
		[(typeof(BlockFormat), nameof(BlockFormat.DisplaySource))] = (typeof(Visual.Media), nameof(Visual.Media.DisplaySource)),
		[(typeof(TableColumnFormat), nameof(TableColumnFormat.Width))] = (typeof(Visual.TableColumn), nameof(Visual.TableColumn.Width)),
		[(typeof(TableColumnFormat), nameof(TableColumnFormat.Color))] = (typeof(Visual.TableColumn), nameof(Visual.TableColumn.Color)),
		[(typeof(ViewFormat), nameof(ViewFormat.Groups))] = (typeof(Visual.View), nameof(Visual.View.Groups)),
		[(typeof(ViewFormat), nameof(ViewFormat.ManualOrder))] = (typeof(Visual.View), nameof(Visual.View.Rows)),
		[(typeof(ViewGroupFormat), nameof(ViewGroupFormat.Type))] = (typeof(Visual.ViewGroup), nameof(Visual.ViewGroup.Label)),
		[(typeof(ViewGroupFormat), nameof(ViewGroupFormat.Value))] = (typeof(Visual.ViewGroup), nameof(Visual.ViewGroup.Label)),
		[(typeof(ViewGroupFormat), nameof(ViewGroupFormat.Hidden))] = (typeof(Visual.ViewGroup), nameof(Visual.ViewGroup.Hidden)),
		[(typeof(BookmarkBlock.Info), nameof(BookmarkBlock.Info.Title))] = (typeof(Visual.Bookmark), nameof(Visual.Bookmark.Title)),
		[(typeof(BookmarkBlock.Info), nameof(BookmarkBlock.Info.Description))] = (typeof(Visual.Bookmark), nameof(Visual.Bookmark.Description)),
		[(typeof(BookmarkBlock.Info), nameof(BookmarkBlock.Info.IconUrl))] = (typeof(Visual.Bookmark), nameof(Visual.Bookmark.Icon)),
		[(typeof(BookmarkBlock.Info), nameof(BookmarkBlock.Info.CoverUrl))] = (typeof(Visual.Bookmark), nameof(Visual.Bookmark.Image)),
		[(typeof(CodeBlock.Info), nameof(CodeBlock.Info.Wrap))] = (typeof(Visual.CodeBlock), nameof(Visual.CodeBlock.Wrap)),
		[(typeof(TableBlock.Info), nameof(TableBlock.Info.Columns))] = (typeof(Visual.Table), nameof(Visual.Table.Columns))
	};

	// The records that the private API adds to Local Notion's model, whose members are all display details.
	private static readonly Type[] DisplayRecords = [
		typeof(PageFormat), typeof(BlockFormat), typeof(TableColumnFormat), typeof(ViewFormat), typeof(ViewGroupFormat),
		typeof(BookmarkBlock.Info), typeof(CodeBlock.Info), typeof(TableBlock.Info)
	];

	[Test]
	public void EveryDisplayDetailHasAVisualMember() {
		var unmapped = DisplayRecords
			// What Notion stores has a setter; a property worked out from the others, such as whether a format is empty, is not a detail.
			.SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
				.Where(property => property.SetMethod != null)
				.Select(property => (type, property.Name)))
			.Where(member => !Mappings.ContainsKey(member))
			.Select(member => member.type.Name + "." + member.Name)
			.ToArray();
		Assert.That(unmapped, Is.Empty, "Display details read from Notion with no member in the visual model.");
	}

	[Test]
	public void EveryMappedVisualMemberExists() {
		var missing = Mappings.Values
			.Where(target => target.Visual.GetProperty(target.Member, BindingFlags.Public | BindingFlags.Instance) == null)
			.Select(target => target.Visual.Name + "." + target.Member)
			.ToArray();
		Assert.That(missing, Is.Empty);
	}

	[Test]
	public void EveryMappedVisualMemberIsWritten() {
		// A member that the markup does not write would lose the detail on a round trip.
		var unwritten = Mappings.Values.Distinct()
			.Select(target => target.Visual.GetProperty(target.Member, BindingFlags.Public | BindingFlags.Instance))
			.Where(property => property != null && property.GetCustomAttribute<System.Xml.Serialization.XmlIgnoreAttribute>() != null)
			.Select(property => property.DeclaringType.Name + "." + property.Name)
			.ToArray();
		Assert.That(unwritten, Is.Empty);
	}

	[Test]
	public void EveryAddedBlockMemberIsAFormatOrBookkeeping() {
		// The blocks that the private API adds to carry only their format, which is mapped above, and the sync bookkeeping, which is not visual.
		var others = typeof(IBlock).Assembly.GetTypes()
			.Where(type => type.IsClass && !type.IsAbstract && typeof(IBlock).IsAssignableFrom(type))
			.SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(property => (type, property)))
			.Where(member => member.property.Name is not ("Version" or "SpaceId" or "Format"))
			.Where(member => member.type.BaseType?.GetProperty(member.property.Name) == null)
			.Select(member => member.type.Name + "." + member.property.Name)
			.ToArray();
		Assert.That(others, Is.Empty, "Members of Local Notion's blocks beyond the official API that the visual model may not carry.");
	}
}
