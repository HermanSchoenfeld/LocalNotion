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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>Covers registering, unregistering and removing the CMS database of a repository.</summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class RepositoryCMSDatabaseTests {

	private const string Credential = "fixture-user:fixture-password";

	private string _root;

	private string _registryFile;

	private string _databaseID;

	/// <summary>Names the repository of the test.</summary>
	[SetUp]
	public void SetUp() {
		// The test creates it.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-cms-database-" + Guid.NewGuid().ToString("N"));
		_registryFile = Path.Combine(_root, ".localnotion", "registry.json");
		_databaseID = Guid.NewGuid().ToString();
		Directory.CreateDirectory(_root);
	}

	/// <summary>Removes the repository.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-cms-database-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>Unregistering takes the website away and keeps everything that was pulled, with its protection.</summary>
	[Test]
	public async Task UnregisteringKeepsWhatWasPulled() {
		// Build a website and stop publishing it.
		await CreateWebsite();
		var before = ReadRegistry();
		using (var repository = await LocalNotionRepository.Open(_root)) {
			repository.UpdateCMSDatabase(null);
			Assert.That(repository.CMSItems, Is.Empty);
			await repository.SaveAsync();
		}

		// The repository is an ordinary one with the same resources.
		using var reopened = await LocalNotionRepository.Open(_root);
		Assert.That(reopened, Is.Not.InstanceOf<CMSLocalNotionRepository>());
		Assert.That(reopened.CMSDatabaseID, Is.Null);
		Assert.That(reopened.CMSItems, Is.Empty);
		Assert.That(reopened.UnregisteredCMS.Database, Is.EqualTo(_databaseID));
		Assert.That(reopened.Resources.OfType<LocalNotionPage>().Single(page => page.Title == "Protected").CMSProperties.Authentication, Is.EqualTo(Credential));
		Assert.That(JToken.DeepEquals(ReadRegistry()["resources"], before["resources"]), Is.True);
		Assert.That(File.Exists(Path.Combine(_root, "cms", "protected.html")), Is.True);
	}

	/// <summary>The raw pages of an unregistered website keep the protection of their routes.</summary>
	[Test]
	public async Task UnregisteringKeepsProtectedPagesProtected() {
		// Generate the hosting of the website, and again without it.
		await CreateWebsite();
		using var repository = await LocalNotionRepository.Open(_root);
		var before = await GenerateMappings(repository);
		repository.UpdateCMSDatabase(null);
		var after = await GenerateMappings(repository);

		// The website's route is gone and the raw one still asks for the credential.
		var raw = "/" + repository.Resources.OfType<LocalNotionPage>().Single(page => page.Title == "Protected").Renders[RenderType.HTML].Slug;
		Assert.That(Location(before, "/protected"), Does.Contain("$http_authorization"));
		Assert.That(Location(after, "/protected"), Is.Null);
		Assert.That(Location(before, raw), Does.Contain("$http_authorization"));
		Assert.That(Location(after, raw), Is.EqualTo(Location(before, raw)));
	}

	/// <summary>Registering the same database again restores the registry to the byte-level shape it had.</summary>
	[Test]
	public async Task RegisteringAgainRestoresTheWebsite() {
		// Unregister and register in two sessions.
		await CreateWebsite();
		var before = ReadRegistry();
		using (var repository = await LocalNotionRepository.Open(_root)) {
			repository.UpdateCMSDatabase(null);
			await repository.SaveAsync();
		}
		using (var repository = await LocalNotionRepository.Open(_root)) {
			repository.UpdateCMSDatabase(_databaseID.ToUpperInvariant().Replace("-", ""));
			await repository.SaveAsync();
		}

		// The website is what it was, and the repository knows it as one.
		using var reopened = await LocalNotionRepository.Open(_root);
		Assert.That(reopened, Is.InstanceOf<CMSLocalNotionRepository>());
		Assert.That(reopened.UnregisteredCMS, Is.Null);
		Assert.That(JToken.DeepEquals(ReadRegistry(), before), Is.True);
	}

	/// <summary>A repository that never published a website can start to, and its registry keeps its shape until then.</summary>
	[Test]
	public async Task OrdinaryRepositoryCanBeRegistered() {
		// Register for the first time.
		using (var repository = await LocalNotionRepository.CreateNew(_root)) {
			Assert.That(ReadRegistry().ContainsKey("unregistered_cms"), Is.False);
			repository.UpdateCMSDatabase(_databaseID);
			Assert.That(repository.CMSDatabaseID, Is.EqualTo(_databaseID));
			await repository.SaveAsync();
		}
		using var reopened = await LocalNotionRepository.Open(_root);
		Assert.That(reopened, Is.InstanceOf<CMSLocalNotionRepository>());
		Assert.That(ReadRegistry().ContainsKey("unregistered_cms"), Is.False);
	}

	/// <summary>A repository has one CMS database, also while it keeps what was pulled from an unregistered one.</summary>
	[Test]
	public async Task AnotherDatabaseIsRefusedUntilTheFirstIsRemoved() {
		// Neither the registered nor the unregistered state admits another.
		await CreateWebsite();
		var other = Guid.NewGuid().ToString();
		using var repository = await LocalNotionRepository.Open(_root);
		Assert.That(() => repository.UpdateCMSDatabase(other), Throws.InvalidOperationException.With.Message.Contains(_databaseID));
		Assert.That(repository.RequiresSave, Is.False);
		repository.UpdateCMSDatabase(null);
		Assert.That(() => repository.UpdateCMSDatabase(other), Throws.InvalidOperationException.With.Message.Contains(_databaseID));
		Assert.That(repository.UnregisteredCMS.Items, Is.Not.Empty);

		// Once its content is removed, another may be registered.
		repository.RemoveCMSDatabase(_databaseID);
		repository.UpdateCMSDatabase(other);
		Assert.That(repository.CMSDatabaseID, Is.EqualTo(other));
	}

	/// <summary>An unregistered database that nothing was pulled from does not stand in the way of another.</summary>
	[Test]
	public async Task EmptyDatabaseMayBeReplaced() {
		// Nothing was pulled between the two registrations.
		using var repository = await LocalNotionRepository.CreateNew(_root);
		repository.UpdateCMSDatabase(_databaseID);
		repository.UpdateCMSDatabase(null);
		var other = Guid.NewGuid().ToString();
		repository.UpdateCMSDatabase(other);
		Assert.That(repository.CMSDatabaseID, Is.EqualTo(other));
		Assert.That(repository.UnregisteredCMS, Is.Null);
	}

	/// <summary>Removing deletes the database and everything beneath it, the website and its files, and nothing else.</summary>
	[Test]
	public async Task RemovingDeletesWhatWasPulledAndNothingElse([Values] bool unregisteredBefore) {
		// Keep a page that does not belong to the website.
		await CreateWebsite();
		using (var repository = await LocalNotionRepository.Open(_root)) {
			var other = AddPage(repository, "Other", null, null);
			File.WriteAllText(Path.Combine(_root, "cms", "sitemap.xml"), "<urlset />");
			var website = repository.Resources.Where(resource => resource.ID != other.ID).ToArray();
			var items = repository.CMSItems.ToArray();
			var renders = website.SelectMany(resource => resource.Renders.Values).Select(render => Path.Combine(_root, render.LocalPath)).ToArray();
			Assert.That(renders.Concat(items.Select(item => Path.Combine(_root, item.RenderPath))), Has.All.Matches<string>(File.Exists));
			if (unregisteredBefore)
				repository.UpdateCMSDatabase(null);

			// Remove it.
			var removal = repository.RemoveCMSDatabase(_databaseID);
			Assert.That(removal.Resources, Is.EquivalentTo(website));
			Assert.That(removal.Items.Select(item => item.Slug), Is.EquivalentTo(items.Select(item => item.Slug)));
			Assert.That(renders.Concat(items.Select(item => Path.Combine(_root, item.RenderPath))), Has.None.Matches<string>(File.Exists));
			Assert.That(File.Exists(Path.Combine(_root, "cms", "sitemap.xml")), Is.False);
			await repository.SaveAsync();
		}

		// The other page and its object are untouched, and no object or graph of the website is left.
		using var reopened = await LocalNotionRepository.Open(_root);
		Assert.That(reopened, Is.Not.InstanceOf<CMSLocalNotionRepository>());
		Assert.That(reopened.CMSItems, Is.Empty);
		Assert.That(reopened.UnregisteredCMS, Is.Null);
		Assert.That(reopened.Resources.Select(resource => resource.Title), Is.EqualTo(new[] { "Other" }));
		Assert.That(reopened.Objects.IDs.Count(), Is.EqualTo(2), "A page and its paragraph.");
		Assert.That(reopened.Graphs.IDs.Count(), Is.EqualTo(1));
	}

	/// <summary>A pulled file has no parent, so the files go that only the removed pages name, and the ones another page names stay.</summary>
	[Test]
	public async Task RemovingDeletesFilesThatNoOtherPageNames() {
		// Two files are named by the website, and one of them by another page as well.
		await CreateWebsite();
		using var repository = await LocalNotionRepository.Open(_root);
		var page = repository.Resources.OfType<LocalNotionPage>().Single(resource => resource.Title == "Protected");
		var other = AddPage(repository, "Other", null, null);
		var (own, shared, unnamed) = (AddFile(repository, "Own"), AddFile(repository, "Shared"), AddFile(repository, "Unnamed"));
		NameFile(repository, page, own);
		NameFile(repository, page, shared);
		NameFile(repository, other, shared);
		var removal = repository.RemoveCMSDatabase(_databaseID);

		// What nobody names is not the website's, so it stays with the other page.
		Assert.That(removal.Resources, Does.Contain(own).And.Not.Contain(shared).And.Not.Contain(unnamed));
		Assert.That(repository.Resources.Contains(own.ID), Is.False);
		Assert.That(repository.Resources.Contains(shared.ID) && repository.Resources.Contains(unnamed.ID), Is.True);
		Assert.That(File.Exists(Path.Combine(_root, shared.Renders[RenderType.File].LocalPath)), Is.True);
	}

	/// <summary>Where nothing but a website was pulled, nothing is left of it.</summary>
	[Test]
	public async Task RemovingTheOnlyContentLeavesNothing() {
		// Earlier pulls left a file and an object that no page names any more.
		await CreateWebsite();
		using (var repository = await LocalNotionRepository.Open(_root)) {
			AddFile(repository, "Unnamed");
			repository.Objects.Create(new ParagraphBlock { Id = Guid.NewGuid().ToString(), Parent = new PageParent { PageId = _databaseID } });
			repository.RemoveCMSDatabase(_databaseID);
			await repository.SaveAsync();
		}
		using var reopened = await LocalNotionRepository.Open(_root);
		Assert.That(reopened.Resources, Is.Empty);
		Assert.That(reopened.Objects.IDs, Is.Empty);
		Assert.That(reopened.Graphs.IDs, Is.Empty);
		Assert.That(Directory.EnumerateFiles(Path.Combine(_root, "files"), "*", SearchOption.AllDirectories), Is.Empty);
	}

	/// <summary>The hosting files of a removed website are generated without it, also in the session that removed it.</summary>
	[Test]
	public async Task HostingIsGeneratedAfterARemoval() {
		// The session still has the kind of repository it opened.
		await CreateWebsite();
		using var repository = await LocalNotionRepository.Open(_root);
		repository.RemoveCMSDatabase(_databaseID);
		await Assert.ThatAsync(async () => await NginxMappingsGenerator.GenerateNGinxFiles(repository), Throws.Nothing);
		Assert.That(await GenerateMappings(repository), Does.Not.Contain("/protected"));
	}

	/// <summary>Only the repository's own CMS database can be removed.</summary>
	[Test]
	public async Task UnknownDatabaseIsNotRemoved() {
		// The website stays.
		await CreateWebsite();
		using var repository = await LocalNotionRepository.Open(_root);
		var resources = repository.Resources.Count();
		Assert.That(() => repository.RemoveCMSDatabase(Guid.NewGuid().ToString()), Throws.InvalidOperationException);
		Assert.That(repository.CMSDatabaseID, Is.EqualTo(_databaseID));
		Assert.That(repository.Resources.Count(), Is.EqualTo(resources));
		Assert.That(repository.RequiresSave, Is.False);
	}

	/// <summary>A session that unregisters its website adds no pages to it any more.</summary>
	[Test]
	public async Task UnregisteredWebsiteFollowsNoFurtherPages() {
		// Add, change and remove pages after unregistering.
		await CreateWebsite();
		using var repository = await LocalNotionRepository.Open(_root);
		repository.UpdateCMSDatabase(null);
		var kept = repository.UnregisteredCMS.Items.Length;
		var page = AddPage(repository, "Later", _databaseID, Properties(CMSPageType.Page, "later", null));
		repository.Resources.Update(page);
		repository.Resources.Delete(page.ID, true);
		Assert.That(repository.CMSItems, Is.Empty);
		Assert.That(repository.UnregisteredCMS.Items, Has.Length.EqualTo(kept));
	}

	/// <summary>A change is announced before and after it, and an unchanged registration is none.</summary>
	[Test]
	public async Task ChangeIsAnnouncedAndNeedsASave() {
		// Record what the listeners see.
		await CreateWebsite();
		using var repository = await LocalNotionRepository.Open(_root);
		var observations = new List<string>();
		repository.Changing += _ => observations.Add($"changing {repository.CMSDatabaseID is null} {repository.RequiresSave}");
		repository.Changed += _ => observations.Add($"changed {repository.CMSDatabaseID is null} {repository.RequiresSave}");
		repository.UpdateCMSDatabase(_databaseID);
		Assert.That(observations, Is.Empty);
		Assert.That(repository.RequiresSave, Is.False);
		repository.UpdateCMSDatabase(null);
		repository.UpdateCMSDatabase(null);
		Assert.That(observations, Is.EqualTo(new[] { "changing False False", "changed True True" }));
	}

	/// <summary>What is not the ID of a Notion object is rejected before anything changes.</summary>
	[TestCase("")]
	[TestCase("not-an-id")]
	public async Task InvalidDatabaseIsRejected(string databaseID) {
		// The repository has no CMS database.
		using var repository = await LocalNotionRepository.CreateNew(_root);
		Assert.That(() => repository.UpdateCMSDatabase(databaseID), Throws.InstanceOf<ArgumentException>());
		Assert.That(() => repository.RemoveCMSDatabase(databaseID), Throws.InstanceOf<ArgumentException>());
		Assert.That(repository.RequiresSave, Is.False);
	}

	/// <summary>The render paths of a kept website are readable on either platform, like those of a published one.</summary>
	[Test]
	public async Task KeptRenderPathsAreNormalized() {
		// Write a path the way Windows did.
		await CreateWebsite();
		using (var repository = await LocalNotionRepository.Open(_root)) {
			repository.UpdateCMSDatabase(null);
			await repository.SaveAsync();
		}
		var registry = ReadRegistry();
		registry["unregistered_cms"]["items"][0]["render_path"] = @"cms\protected.html";
		await File.WriteAllTextAsync(_registryFile, registry.ToString());
		using var reopened = await LocalNotionRepository.Open(_root);
		Assert.That(reopened.UnregisteredCMS.Items[0].RenderPath, Is.EqualTo("cms/protected.html"));
	}

	/// <summary>A decorator forwards the operations, the synchronized one under its lock, and a read-only view has none.</summary>
	[Test]
	public async Task DecoratorsForwardOrReject() {
		// Watch the lock from the repository beneath.
		await CreateWebsite();
		using (var repository = await LocalNotionRepository.Open(_root)) {
			var synchronized = new SynchronizedLocalNotionRepository(repository);
			repository.Changing += _ => Assert.That(synchronized.ThreadLock.IsWriteLockHeld, Is.True);
			synchronized.UpdateCMSDatabase(null);
			Assert.That(synchronized.UnregisteredCMS.Database, Is.EqualTo(_databaseID));
			Assert.That(synchronized.RemoveCMSDatabase(_databaseID).Resources, Is.Not.Empty);
			Assert.That(synchronized.UnregisteredCMS, Is.Null);
			Assert.That(synchronized.ThreadLock.IsReadLockHeld || synchronized.ThreadLock.IsWriteLockHeld, Is.False);
		}

		// The view watches the saved registry.
		using var monitored = new MonitoredRepository(_root);
		Assert.That(() => monitored.UpdateCMSDatabase(null), Throws.TypeOf<NotSupportedException>());
		Assert.That(() => monitored.RemoveCMSDatabase(_databaseID), Throws.TypeOf<NotSupportedException>());
	}

	/// <summary>The CMS properties of a published page.</summary>
	private static CMSProperties Properties(CMSPageType type, string slug, string authentication)
		=> new() { PageType = type, CustomSlug = slug, Status = CMSPageStatus.Published, Themes = [], Tags = [], Authentication = authentication };

	/// <summary>Adds a page with a paragraph and a render.</summary>
	private static LocalNotionPage AddPage(ILocalNotionRepository repository, string title, string parent, CMSProperties properties) {
		// The Notion objects come first, as in a pull.
		var id = Guid.NewGuid().ToString();
		var parentOfPage = parent is null ? (IParentOfPage)new WorkspaceParent() : new PageParent { PageId = parent };
		var contents = new ParagraphBlock.Info { RichText = [] };
		var paragraph = new ParagraphBlock { Id = Guid.NewGuid().ToString(), Parent = new PageParent { PageId = id }, Paragraph = contents };
		repository.Objects.Create(new Page { Id = id, Parent = parentOfPage, Properties = new Dictionary<string, PropertyValue>() });
		repository.Objects.Create(paragraph);
		repository.Graphs.Create(new NotionObjectGraph { ObjectID = id, Children = [new NotionObjectGraph { ObjectID = paragraph.Id }] });
		var page = new LocalNotionPage { ID = id, Name = title.ToLowerInvariant(), Title = title, ParentResourceID = parent, Keywords = [], CMSProperties = properties };
		repository.Resources.Create(page);
		ImportRender(repository, id, RenderType.HTML, title + ".html");
		return page;
	}

	/// <summary>Adds a file the way a pull does, without a parent.</summary>
	private static LocalNotionFile AddFile(ILocalNotionRepository repository, string title) {
		// Its content is its title.
		var file = new LocalNotionFile { ID = Guid.NewGuid().ToString(), Title = title + ".txt", MimeType = "text/plain" };
		repository.Resources.Create(file);
		ImportRender(repository, file.ID, RenderType.File, title);
		return file;
	}

	/// <summary>Adds a block to a page that names a file the way a pull saves it.</summary>
	private static void NameFile(ILocalNotionRepository repository, LocalNotionPage page, LocalNotionFile file) {
		// The block's address is a link to the file.
		var address = LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File);
		var image = new ImageBlock {
			Id = Guid.NewGuid().ToString(),
			Parent = new PageParent { PageId = page.ID },
			Image = new ExternalFile { External = new ExternalFile.Info { Url = address } }
		};
		repository.Objects.Create(image);
		var graph = repository.Graphs.Get(page.ID);
		graph.Children = graph.Children.Append(new NotionObjectGraph { ObjectID = image.Id }).ToArray();
		repository.Graphs.Update(graph);
	}

	/// <summary>Gives a resource a file.</summary>
	private static void ImportRender(ILocalNotionRepository repository, string resourceID, RenderType type, string content) {
		// The repository copies it.
		var file = Path.GetTempFileName();
		File.WriteAllText(file, content);
		repository.Resources.ImportRender(resourceID, type, file);
		File.Delete(file);
	}

	/// <summary>The generated hosting of a repository.</summary>
	private static async Task<string> GenerateMappings(ILocalNotionRepository repository) {
		// The private folder holds the configuration.
		var generator = new NginxMappingsGenerator(repository);
		await generator.GenerateNGinxFolder();
		await generator.GenerateUrlMappingsFile();
		return await File.ReadAllTextAsync(Path.Combine(generator.CalculateNGinxFolderPath(), "conf", NginxMappingsGenerator.MappingFileName));
	}

	/// <summary>The configuration of a route, or null.</summary>
	private static string Location(string mappings, string route) {
		// A route is quoted when it names a file.
		var start = new[] { $"location = {route} {{", $"location = \"{route}\" {{" }.Select(text => mappings.IndexOf(text, StringComparison.Ordinal)).Max();
		return start < 0 ? null : mappings[start..mappings.IndexOf("\n}", start, StringComparison.Ordinal)];
	}

	/// <summary>Creates a repository with a small website: a protected page with a file and a nested page, a section and a gallery card.</summary>
	private async Task CreateWebsite() {
		// The database and its data source are objects of their own.
		var created = await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: _databaseID, pathProfile: LocalNotionPathProfile.WebHosting);
		using var repository = (CMSLocalNotionRepository)created;
		var dataSourceID = Guid.NewGuid().ToString();
		repository.Objects.Create(new Database { Id = _databaseID, Title = [], Description = [], Parent = new WorkspaceParent() });
		repository.Objects.Create(new DataSource { Id = dataSourceID });
		repository.Graphs.Create(new NotionObjectGraph { ObjectID = _databaseID });
		repository.Resources.Create(new LocalNotionDatabase { ID = _databaseID, PrimaryDataSourceID = dataSourceID, Name = "cms", Title = "CMS", Keywords = [] });
		ImportRender(repository, _databaseID, RenderType.HTML, "database");

		// Its pages hang from the database, from the data source and from each other.
		var page = AddPage(repository, "Protected", _databaseID, Properties(CMSPageType.Page, "protected", Credential));
		var file = new LocalNotionFile { ID = Guid.NewGuid().ToString(), Title = "Attachment.txt", ParentResourceID = page.ID, MimeType = "text/plain" };
		repository.Resources.Create(file);
		ImportRender(repository, file.ID, RenderType.File, "attachment");
		AddPage(repository, "Nested", page.ID, Properties(CMSPageType.Page, "protected/nested", Credential));
		AddPage(repository, "Part", dataSourceID, Properties(CMSPageType.Section, "services#part", null));
		AddPage(repository, "Card", dataSourceID, Properties(CMSPageType.Gallery, "catalogue/card", null));

		// Render the website.
		foreach (var item in repository.CMSItems.ToArray()) {
			item.RenderPath = "cms/" + (item.Slug.Length == 0 ? "index" : item.Slug.Replace('/', '_')) + ".html";
			Directory.CreateDirectory(Path.Combine(_root, "cms"));
			await File.WriteAllTextAsync(Path.Combine(_root, item.RenderPath), item.Slug);
			repository.UpdateCMSItem(item);
		}
		Assert.That(repository.CMSItems.Select(item => item.Slug), Is.SupersetOf(new[] { "protected", "protected/nested", "services", "catalogue" }));
		await repository.SaveAsync();
	}

	/// <summary>The registry on disk.</summary>
	private JObject ReadRegistry() => JObject.Parse(File.ReadAllText(_registryFile));
}
