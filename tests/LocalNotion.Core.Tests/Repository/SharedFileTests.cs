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
using System.Threading.Tasks;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Covers how a repository stores downloaded files. Uploads with the same content share one file, a file records the pages that use it, and it is
/// deleted when the last of them releases it.
/// </summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class SharedFileTests {

	private static string _themesRoot;

	private string _root;

	private LocalNotionRepository _repository;

	/// <summary>Extracts the themes once, for all repositories of the fixture.</summary>
	[OneTimeSetUp]
	public static async Task OneTimeSetUp() {
		// The seed repository fills the themes folder.
		_themesRoot = Path.Combine(Path.GetTempPath(), "localnotion-shared-file-themes-" + Guid.NewGuid().ToString("N"));
		var seedRoot = Path.Combine(_themesRoot, "seed");
		Directory.CreateDirectory(seedRoot);
		using var seed = await LocalNotionRepository.CreateNew(seedRoot, pathProfile: new LocalNotionPathProfile { ThemesPathR = _themesRoot });
	}

	/// <summary>Removes the themes.</summary>
	[OneTimeTearDown]
	public static void OneTimeTearDown() {
		// Only the folder of this fixture is removed.
		Assert.That(Path.GetFileName(_themesRoot), Does.StartWith("localnotion-shared-file-themes-"));
		Directory.Delete(_themesRoot, recursive: true);
	}

	/// <summary>Creates an empty repository that publishes a website, which is the kind that a monitored repository opens.</summary>
	[SetUp]
	public async Task SetUp() {
		// Each test has a folder of its own.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-shared-file-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		_repository = await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: NewID(), pathProfile: Paths());
	}

	/// <summary>Removes the repository.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		_repository?.Dispose();
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-shared-file-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>Two uploads with the same content share one file, which counts each page that uses it.</summary>
	[Test]
	public void TheSameContentIsStoredOnce() {
		// Two pages hold an upload each, with equal bytes.
		var (first, second) = (NewID(), NewID());
		var (firstPage, secondPage) = (NewID(), NewID());
		var stored = Import(first, "banner.png", "the same bytes", firstPage);
		var shared = Import(second, "copy-of-banner.png", "the same bytes", secondPage);

		// The second upload is served by the file of the first.
		Assert.That(shared, Is.SameAs(stored));
		Assert.That(stored.ID, Is.EqualTo(first));
		Assert.That(stored.Title, Is.EqualTo("banner.png"));
		Assert.That(stored.Sources, Is.EqualTo(new[] { first, second }));
		Assert.That(stored.References, Is.EqualTo(new[] { firstPage, secondPage }));
		Assert.That(stored.ReferenceCount, Is.EqualTo(2));
		Assert.That(stored.ContentHash, Is.EqualTo(Hashers.Hash(CHF.SHA2_256, "the same bytes"u8.ToArray()).ToHexString(true)));
		Assert.That(_repository.Resources.OfType<LocalNotionFile>().ToArray(), Is.EqualTo(new[] { stored }));

		// Each upload leads to it.
		Assert.That(
			_repository.Resources.TryGetFileBySource(first, out var byFirst) && _repository.Resources.TryGetFileBySource(second, out var bySecond) && byFirst == bySecond,
			Is.True
		);
		Assert.That(_repository.Resources.TryGetFileBySource(NewID(), out _), Is.False);
		Assert.That(_repository.Resources.Contains(second), Is.False);
	}

	/// <summary>Uploads with different content have a file each.</summary>
	[Test]
	public void DifferentContentIsStoredApart() {
		// One page holds two uploads.
		var page = NewID();
		var (first, second) = (Import(NewID(), "one.txt", "one", page), Import(NewID(), "two.txt", "two", page));

		// Neither serves the other.
		Assert.That(first, Is.Not.SameAs(second));
		Assert.That(first.ContentHash, Is.Not.EqualTo(second.ContentHash));
		Assert.That(first.Sources, Is.EqualTo(new[] { first.ID }));
		Assert.That(second.Sources, Is.EqualTo(new[] { second.ID }));
	}

	/// <summary>A page that is pulled again, or names the same upload twice, counts once.</summary>
	[Test]
	public void APageCountsOnce() {
		// Store the same upload twice for one page, and name it once more.
		var (upload, page) = (NewID(), NewID());
		var file = Import(upload, "icon.png", "bytes", page);
		Assert.That(Import(upload, "icon.png", "bytes", page), Is.SameAs(file));
		_repository.Resources.AddFileReference(file.ID, page);

		// One source, one reference.
		Assert.That(file.Sources, Is.EqualTo(new[] { upload }));
		Assert.That(file.References, Is.EqualTo(new[] { page }));
	}

	/// <summary>A download on behalf of no page stores the file without a reference.</summary>
	[Test]
	public void AFileWithoutAUserHasNoReference() {
		// No page is named.
		var file = Import(NewID(), "loose.txt", "bytes", null);

		// The file is there and nothing is counted.
		Assert.That(file.ReferenceCount, Is.Zero);
		Assert.That(_repository.Resources.ContainsRender(file.ID, RenderType.File), Is.True);
	}

	/// <summary>Releasing a reference keeps the file while another page uses it, and the last release deletes it.</summary>
	[Test]
	public void AFileGoesWithItsLastReference() {
		// Two pages share a file.
		var (first, second) = (NewID(), NewID());
		var (firstPage, secondPage) = (NewID(), NewID());
		var file = Import(first, "banner.png", "the same bytes", firstPage);
		Import(second, "banner.png", "the same bytes", secondPage);
		var path = RenderPath(file);

		// The first release only uncounts its page, and a page that does not use the file releases nothing.
		_repository.Resources.RemoveFileReference(file.ID, firstPage);
		_repository.Resources.RemoveFileReference(file.ID, NewID());
		Assert.That(file.References, Is.EqualTo(new[] { secondPage }));
		Assert.That(File.Exists(path), Is.True);

		// The last one takes the file and what led to it.
		_repository.Resources.RemoveFileReference(file.ID, secondPage);
		Assert.That(_repository.Resources.Contains(file.ID), Is.False);
		Assert.That(File.Exists(path), Is.False);
		Assert.That(_repository.Resources.TryGetFileBySource(first, out _) || _repository.Resources.TryGetFileBySource(second, out _), Is.False);
		Assert.That(() => _repository.Resources.RemoveFileReference(file.ID, secondPage), Throws.InvalidOperationException);
	}

	/// <summary>Removing a page releases its cover and icon, which stay while another page shows the same file.</summary>
	[Test]
	public void RemovingAPageReleasesItsCoverAndIcon() {
		// Two pages show one cover, and the first has an icon of its own.
		var (first, second) = (NewID(), NewID());
		var cover = Import(NewID(), "cover.png", "cover", first);
		Import(NewID(), "cover.png", "cover", second);
		var icon = Import(NewID(), "icon.png", "icon", first);
		AddPage(first, "First", cover, icon);
		AddPage(second, "Second", cover, null);

		// The first page takes its icon and leaves the shared cover.
		_repository.Resources.Delete(first, false);
		Assert.That(_repository.Resources.Contains(icon.ID), Is.False);
		Assert.That(_repository.Resources.Contains(cover.ID), Is.True);
		Assert.That(cover.References, Is.EqualTo(new[] { second }));

		// The second page takes the cover.
		_repository.Resources.Delete(second, false);
		Assert.That(_repository.Resources.Contains(cover.ID), Is.False);
	}

	/// <summary>A file from before references were counted stays while another page shows it as its cover or icon.</summary>
	[Test]
	public void AFileWithoutRecordedUsersStaysWhileAnotherPageShowsIt() {
		// Both pages show a cover that was stored the old way, and one of them has it as its icon as well.
		var (first, second) = (NewID(), NewID());
		var cover = AddStoredFile("cover.png", "cover");
		AddPage(first, "First", cover, null);
		AddPage(second, "Second", cover, cover);
		Assert.That(cover.ReferenceCount, Is.Zero);

		// It goes with the last page that shows it.
		_repository.Resources.Delete(first, false);
		Assert.That(_repository.Resources.Contains(cover.ID), Is.True);
		_repository.Resources.Delete(second, false);
		Assert.That(_repository.Resources.Contains(cover.ID), Is.False);
	}

	/// <summary>An upload whose content changed gets the new content at the address it had, for every page that uses it.</summary>
	[Test]
	public void AnUploadOfItsOwnIsReplacedInPlace() {
		// Two pages use one upload, which then changes.
		var (upload, firstPage, secondPage) = (NewID(), NewID(), NewID());
		var before = Import(upload, "report.pdf", "first edition", firstPage);
		_repository.Resources.AddFileReference(before.ID, secondPage);
		var after = Import(upload, "report.pdf", "second edition", firstPage);

		// The file kept its ID and its users, and holds the new bytes.
		Assert.That(after.ID, Is.EqualTo(upload));
		Assert.That(after.References, Is.EquivalentTo(new[] { firstPage, secondPage }));
		Assert.That(after.ContentHash, Is.Not.EqualTo(before.ContentHash));
		Assert.That(File.ReadAllText(RenderPath(after)), Is.EqualTo("second edition"));
		Assert.That(_repository.Resources.OfType<LocalNotionFile>().Count(), Is.EqualTo(1));
	}

	/// <summary>An upload that shared its file and then changed leaves the file to the other uploads.</summary>
	[Test]
	public void AnUploadThatChangedLeavesASharedFile() {
		// Two uploads share a file that the first one named.
		var (first, second) = (NewID(), NewID());
		var (firstPage, secondPage) = (NewID(), NewID());
		var shared = Import(first, "logo.png", "old logo", firstPage);
		Import(second, "logo.png", "old logo", secondPage);

		// The first upload changes.
		var changed = Import(first, "logo.png", "new logo", firstPage);

		// The second upload keeps the old content, and the first has a file of its own under another ID.
		Assert.That(changed, Is.Not.SameAs(shared));
		Assert.That(changed.ID, Is.Not.EqualTo(first).And.EqualTo(LocalNotionFile.CalculateID(first, changed.ContentHash)));
		Assert.That(changed.Sources, Is.EqualTo(new[] { first }));
		Assert.That(changed.References, Is.EqualTo(new[] { firstPage }));
		Assert.That(shared.Sources, Is.EqualTo(new[] { second }));
		Assert.That(shared.References, Is.EqualTo(new[] { secondPage }));
		Assert.That(File.ReadAllText(RenderPath(shared)), Is.EqualTo("old logo"));
		Assert.That(File.ReadAllText(RenderPath(changed)), Is.EqualTo("new logo"));
		Assert.That(_repository.Resources.TryGetFileBySource(first, out var byFirst) && byFirst == changed, Is.True);
		Assert.That(_repository.Resources.TryGetFileBySource(second, out var bySecond) && bySecond == shared, Is.True);
	}

	/// <summary>A file that was stored before files were compared by content is hashed by the first import and serves an upload with its content.</summary>
	[Test]
	public void StoredFilesAreHashedByTheFirstImport() {
		// The repository holds two files without a hash, and the bytes of one are lost.
		var stored = AddStoredFile("photo.jpg", "photo");
		var lost = AddStoredFile("lost.jpg", "lost");
		File.Delete(RenderPath(lost));
		Assert.That(stored.ContentHash, Is.Null);

		// An upload with the content of the stored one arrives.
		var page = NewID();
		var file = Import(NewID(), "photo-again.jpg", "photo", page);

		// The stored file serves it, and the file without bytes has no hash.
		Assert.That(file, Is.SameAs(stored));
		Assert.That(stored.ContentHash, Is.Not.Null);
		Assert.That(stored.Sources, Has.Length.EqualTo(2));
		Assert.That(stored.References, Is.EqualTo(new[] { page }));
		Assert.That(lost.ContentHash, Is.Null);
	}

	/// <summary>A file whose bytes were lost gets them back from the next download of its upload.</summary>
	[Test]
	public void AFileWithoutBytesGetsThemBack() {
		// The file of an upload is deleted from disk.
		var (upload, page) = (NewID(), NewID());
		var file = Import(upload, "chart.svg", "chart", page);
		File.Delete(RenderPath(file));
		Assert.That(_repository.Resources.ContainsRender(file.ID, RenderType.File), Is.False);

		// The same content is stored again under the same file.
		Assert.That(Import(upload, "chart.svg", "chart", page), Is.SameAs(file));
		Assert.That(File.ReadAllText(RenderPath(file)), Is.EqualTo("chart"));
	}

	/// <summary>The registry keeps what a file shares, and says nothing about sharing for a file that shares nothing.</summary>
	[Test]
	public async Task TheRegistryKeepsWhatAFileShares() {
		// One shared file, one file of a single upload without a user, and one from before.
		var (first, second, firstPage, secondPage) = (NewID(), NewID(), NewID(), NewID());
		var shared = Import(first, "shared.txt", "shared", firstPage);
		Import(second, "shared.txt", "shared", secondPage);
		var single = Import(NewID(), "single.txt", "single", null);
		var stored = AddStoredFile("stored.txt", "stored");
		await _repository.SaveAsync();
		_repository.Dispose();

		// The registry says what is not the default.
		var registry = await File.ReadAllTextAsync(Path.Combine(_root, LocalNotionPathProfile.Default.RegistryPathR));
		Assert.That(Count(registry, "\"sources\""), Is.EqualTo(1));
		Assert.That(Count(registry, "\"references\""), Is.EqualTo(1));
		Assert.That(Count(registry, "\"reference_count\": 2"), Is.EqualTo(1));
		Assert.That(Count(registry, "\"reference_count\""), Is.EqualTo(1));
		Assert.That(Count(registry, "\"content_hash\""), Is.EqualTo(2));

		// A repository opened again knows the same.
		_repository = await LocalNotionRepository.Open(_root);
		var reopened = _repository.Resources.GetFile(shared.ID);
		Assert.That(reopened.Sources, Is.EqualTo(new[] { first, second }));
		Assert.That(reopened.References, Is.EqualTo(new[] { firstPage, secondPage }));
		Assert.That(reopened.ContentHash, Is.EqualTo(shared.ContentHash));
		Assert.That(_repository.Resources.GetFile(single.ID).Sources, Is.EqualTo(new[] { single.ID }));
		Assert.That(_repository.Resources.GetFile(stored.ID).ContentHash, Is.Null);
		Assert.That(_repository.Resources.TryGetFileBySource(second, out var bySecond) && bySecond == reopened, Is.True);
	}

	/// <summary>Cleaning a repository from before files were shared records the content hash and the users of every file.</summary>
	[Test]
	public async Task CleaningRecordsContentAndUsers() {
		// A page names a file that was stored the old way, and another file is named by nothing.
		var page = NewID();
		var (named, loose) = (AddStoredFile("named.txt", "named"), AddStoredFile("loose.txt", "loose"));
		AddPage(page, "Page", null, null);
		NameFile(page, named);
		ImportPageRender(page);

		// Clean it.
		await _repository.CleanAsync();

		// Both have a hash, and the named one has its user.
		Assert.That(named.ContentHash, Is.EqualTo(Hashers.Hash(CHF.SHA2_256, "named"u8.ToArray()).ToHexString(true)));
		Assert.That(loose.ContentHash, Is.Not.Null);
		Assert.That(named.References, Is.EqualTo(new[] { page }));
		Assert.That(loose.References, Is.Empty);
	}

	/// <summary>
	/// Cleaning works on a repository that has no folder for one of its resource types, which is every cloned repository without a
	/// resource of that type, because Git keeps no empty folder.
	/// </summary>
	[Test]
	public async Task CleaningToleratesAResourceTypeWithoutAFolder() {
		// A page names a stored file, and every empty folder of a resource type is removed as a clone would leave it.
		var page = NewID();
		var named = AddStoredFile("named.txt", "named");
		AddPage(page, "Page", null, null);
		NameFile(page, named);
		ImportPageRender(page);
		var removed = 0;
		foreach (var resourceType in Enum.GetValues<LocalNotionResourceType>()) {
			var typeFolder = _repository.Paths.GetResourceTypeFolderPath(resourceType, FileSystemPathType.Absolute);
			if (!Directory.Exists(typeFolder) || Directory.EnumerateFileSystemEntries(typeFolder).Any())
				continue;
			Directory.Delete(typeFolder);
			removed++;
		}
		Assert.That(removed, Is.GreaterThan(0), "The fixture needs a resource type whose folder is empty.");

		// Clean it.
		await _repository.CleanAsync();

		// The file is still there, with its hash and its user.
		Assert.That(_repository.Resources.Contains(named.ID), Is.True);
		Assert.That(named.ContentHash, Is.Not.Null);
		Assert.That(named.References, Is.EqualTo(new[] { page }));
	}

	/// <summary>The synchronized and the monitored repository share files like the repository they wrap.</summary>
	[Test]
	public async Task TheDecoratorsShareFilesToo() {
		// Store through the synchronized repository.
		var (first, second, firstPage, secondPage) = (NewID(), NewID(), NewID(), NewID());
		using var synchronized = new SynchronizedLocalNotionRepository(_repository);
		var file = Import(synchronized, first, "shared.txt", "shared", firstPage);
		Assert.That(Import(synchronized, second, "shared.txt", "shared", null), Is.SameAs(file));
		synchronized.Resources.AddFileReference(file.ID, secondPage);
		Assert.That(synchronized.Resources.TryGetFileBySource(second, out var found) && found == file, Is.True);
		Assert.That(file.References, Is.EqualTo(new[] { firstPage, secondPage }));
		synchronized.Resources.RemoveFileReference(file.ID, firstPage);
		Assert.That(file.References, Is.EqualTo(new[] { secondPage }));
		await _repository.SaveAsync();

		// Read through the monitored one, which opens the repository itself.
		using var monitored = new MonitoredRepository(_root);
		Assert.That(monitored.Resources.TryGetFileBySource(second, out var seen) && seen.ID == file.ID, Is.True);
		monitored.Resources.RemoveFileReference(file.ID, secondPage);
		Assert.That(monitored.Resources.Contains(file.ID), Is.False);
	}

	/// <summary>The upload and its content decide the ID of a file that its upload cannot name.</summary>
	[Test]
	public void TheIDOfARenamedFileFollowsFromItsUploadAndContent() {
		// The same inputs give the same ID, and either input changes it.
		var upload = NewID();
		var id = LocalNotionFile.CalculateID(upload, "aa");
		Assert.That(LocalNotionFile.CalculateID(upload, "aa"), Is.EqualTo(id));
		Assert.That(LocalNotionFile.CalculateID(upload, "ab"), Is.Not.EqualTo(id));
		Assert.That(LocalNotionFile.CalculateID(NewID(), "aa"), Is.Not.EqualTo(id));
		Assert.That(ILocalNotionRepository.IsValidObjectID(id), Is.True);
	}

	/// <summary>The path profile of the fixture's repositories, which share the extracted themes.</summary>
	private static LocalNotionPathProfile Paths() {
		// Files have a folder each, as on a website.
		var paths = LocalNotionPathProfile.WebHosting;
		paths.ThemesPathR = _themesRoot;
		return paths;
	}

	/// <summary>An identifier as Notion gives an upload or a page.</summary>
	private static string NewID() => Guid.NewGuid().ToString();

	/// <summary>How often a registry has a text.</summary>
	private static int Count(string registry, string text) => registry.Split(text).Length - 1;

	/// <summary>Where the bytes of a file are.</summary>
	private string RenderPath(LocalNotionFile file) => Path.GetFullPath(file.Renders[RenderType.File].LocalPath, _root);

	/// <summary>Stores the content of an upload the way a pull does after a download.</summary>
	private LocalNotionFile Import(string upload, string filename, string content, string page) => Import(_repository, upload, filename, content, page);

	/// <summary>Stores the content of an upload through a given repository.</summary>
	private static LocalNotionFile Import(ILocalNotionRepository repository, string upload, string filename, string content, string page) {
		// The repository copies the downloaded file.
		var downloaded = Path.GetTempFileName();
		File.WriteAllText(downloaded, content);
		try {
			return repository.Resources.ImportFile(upload, filename, "text/plain", downloaded, page);
		} finally {
			File.Delete(downloaded);
		}
	}

	/// <summary>Adds a file the way a pull did before files were shared, without a content hash, sources or references.</summary>
	private LocalNotionFile AddStoredFile(string filename, string content) {
		// Its bytes are imported apart from the record.
		var file = new LocalNotionFile { ID = NewID(), Title = filename, MimeType = "text/plain" };
		_repository.Resources.Create(file);
		var downloaded = Path.GetTempFileName();
		File.WriteAllText(downloaded, content);
		_repository.Resources.ImportRender(file.ID, RenderType.File, downloaded);
		File.Delete(downloaded);
		return file;
	}

	/// <summary>Adds a page with its Notion object and graph, showing files as its cover and icon.</summary>
	private void AddPage(string id, string title, LocalNotionFile cover, LocalNotionFile icon) {
		// The Notion objects come first, as in a pull.
		_repository.Objects.Create(new Page { Id = id, Parent = new WorkspaceParent(), Properties = new Dictionary<string, PropertyValue>() });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = id, Children = [] });
		_repository.Resources.Create(new LocalNotionPage {
			ID = id,
			Name = title.ToLowerInvariant(),
			Title = title,
			Keywords = [],
			Cover = cover?.Renders[RenderType.File].Slug,
			Thumbnail = icon is null ? LocalNotionThumbnail.None : new LocalNotionThumbnail { Type = ThumbnailType.Image, Data = icon.Renders[RenderType.File].Slug }
		});
	}

	/// <summary>Gives a page its rendered file, without which cleaning removes the page.</summary>
	private void ImportPageRender(string page) {
		// The repository copies it.
		var rendered = Path.GetTempFileName();
		File.WriteAllText(rendered, "<html></html>");
		_repository.Resources.ImportRender(page, RenderType.HTML, rendered);
		File.Delete(rendered);
	}

	/// <summary>Adds a block to a page that names a file the way a pull saves it.</summary>
	private void NameFile(string page, LocalNotionFile file) {
		// The graph tells which blocks a page has.
		var image = new ImageBlock {
			Id = NewID(),
			Parent = new PageParent { PageId = page },
			Image = new ExternalFile { External = new ExternalFile.Info { Url = LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File) } }
		};
		_repository.Objects.Create(image);
		var graph = _repository.Graphs.Get(page);
		graph.Children = graph.Children.Append(new NotionObjectGraph { ObjectID = image.Id }).ToArray();
		_repository.Graphs.Update(graph);
	}
}
