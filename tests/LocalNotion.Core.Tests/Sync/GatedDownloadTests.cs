// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using LocalNotion.Core;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class GatedDownloadTests {

	[TestCase("photo.png", "text/html")]
	[TestCase("manual.pdf", "text/html; charset=utf-8")]
	[TestCase("LN_abcdef", "TEXT/HTML")]
	[TestCase("archive.zip", "application/xhtml+xml")]
	public void AnHtmlPageReturnedForAnotherKindOfFileIsAGate(string filename, string mimeType)
		=> Assert.That(SyncOrchestratorBase.IsUnexpectedHtml(filename, mimeType), Is.True, "The server answered with a page, not the file; the original url is kept.");

	[TestCase("photo.png", "image/png")]
	[TestCase("manual.pdf", "application/pdf")]
	[TestCase("page.html", "text/html")]
	[TestCase("page.HTM", "text/html; charset=utf-8")]
	[TestCase("doc.xhtml", "application/xhtml+xml")]
	[TestCase("data.bin", null)]
	public void TheExpectedContentIsAccepted(string filename, string mimeType)
		=> Assert.That(SyncOrchestratorBase.IsUnexpectedHtml(filename, mimeType), Is.False);

	/// <summary>
	/// An external download keeps a name that works, gets the extension of its content type when it has none, and a short name when its address
	/// ends in text no file should be named after.
	/// </summary>
	[TestCase("photo.png", "image/png", "photo.png")]
	[TestCase("photo.png", "image/jpeg", "photo.png")]
	[TestCase("archive.tar.gz", null, "archive.tar.gz")]
	[TestCase("photo", "image/png", "photo.png")]
	[TestCase("photo", "IMAGE/SVG+XML; charset=utf-8", "photo.svg")]
	[TestCase("favicon", "image/vnd.microsoft.icon", "favicon.ico")]
	[TestCase("report", "application/x-unknown", "report")]
	[TestCase("report", null, "report")]
	[TestCase("v1.2", "image/png", "v1.2")]
	[TestCase("diagram.encodedtext", "image/svg+xml", "diagram.encodedtext.svg")]
	public void AnExternalFileGetsAUsableName(string filename, string mimeType, string expected)
		=> Assert.That(SyncOrchestratorBase.NameExternalFile(filename, mimeType, "d74a9b27-ebf9-eb14-bf3f-575224c06f2d"), Is.EqualTo(expected));

	/// <summary>A name longer than the limit is replaced by one made of the file's ID, with the extension of the content type.</summary>
	[TestCase("image/svg+xml", ".svg")]
	[TestCase("application/x-unknown", "")]
	public void AnAddressThatIsNoFileNameIsReplaced(string mimeType, string extension) {
		// A PlantUML address ends in the encoded diagram.
		var encoded = new string('F', SyncOrchestratorBase.MaximumExternalFileNameLength + 1);
		var name = SyncOrchestratorBase.NameExternalFile(encoded, mimeType, "d74a9b27-ebf9-eb14-bf3f-575224c06f2d");

		// The name is short, starts as generated names do and ends in the extension.
		Assert.That(name, Does.StartWith("LN_").And.EndWith(extension));
		Assert.That(name.Length, Is.LessThan(60));
		var longest = new string('F', SyncOrchestratorBase.MaximumExternalFileNameLength - 4) + ".png";
		Assert.That(SyncOrchestratorBase.NameExternalFile(longest, "image/png", "d74a9b27-ebf9-eb14-bf3f-575224c06f2d"), Is.EqualTo(longest));
	}

	/// <summary>The icon of a callout or paragraph that is an image outside Notion is a file that a pull can store, and an emoji is not.</summary>
	[Test]
	public void AnExternalIconIsAFileOfItsBlock() {
		// One callout with an external image as its icon, one paragraph likewise, one callout with an emoji.
		var callout = new CalloutBlock { Callout = new() { Icon = new ExternalPageIcon { External = new() { Url = "https://example.invalid/icon.svg" } } } };
		var paragraph = new ParagraphBlock { Paragraph = new() { Icon = new ExternalPageIcon { External = new() { Url = "https://example.invalid/mark.png" } } } };
		var emoji = new CalloutBlock { Callout = new() { Icon = new EmojiPageIcon { Emoji = "*" } } };

		// The address is read and replaced through the wrapper, which is how a pull points the block at the stored file.
		Assert.That(callout.HasFileAttachment() && paragraph.HasFileAttachment(), Is.True);
		Assert.That(emoji.HasFileAttachment(), Is.False);
		var file = callout.GetFileAttachment();
		Assert.That(file.GetUrl(), Is.EqualTo("https://example.invalid/icon.svg"));
		file.SetUrl("resource://stored");
		Assert.That(((ExternalPageIcon)callout.Callout.Icon).External.Url, Is.EqualTo("resource://stored"));
		Assert.That(paragraph.GetFileAttachment().GetUrl(), Is.EqualTo("https://example.invalid/mark.png"));
	}

	/// <summary>An icon of Notion's icon library on a callout is a file of its block too: its address follows from name and colour until a pull stores it.</summary>
	[Test]
	public void ALibraryIconIsAFileOfItsBlock() {
		// The interface names the icon and its colour only.
		var callout = new CalloutBlock { Callout = new() { Icon = new IconPageIcon { Icon = new NotionIcon { Name = "rocket", Color = "gray" } } } };

		// Before a pull the address is Notion's, and afterwards the one the pull gave it.
		Assert.That(callout.HasFileAttachment(), Is.True);
		var file = callout.GetFileAttachment();
		Assert.That(file.GetUrl(), Is.EqualTo("https://www.notion.so/icons/rocket_gray.svg"));
		file.SetUrl("resource://stored");
		Assert.That(file.GetUrl(), Is.EqualTo("resource://stored"));
		Assert.That(((IconPageIcon)callout.Callout.Icon).GetIconUrl(), Is.EqualTo("resource://stored"));
	}
}
