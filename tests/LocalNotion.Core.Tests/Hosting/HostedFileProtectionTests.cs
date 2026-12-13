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
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Covers which of a website's files ask for a credential. A pulled file has no parent, so its protection follows from the pages that name and show it.
/// </summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class HostedFileProtectionTests {

	private const string Credential = "fixture-user:fixture-password";

	private const string OtherCredential = "other-user:other-password";

	private static string _themesRoot;

	private string _root;

	private CMSLocalNotionRepository _repository;

	/// <summary>Extracts the themes once, for all repositories of the fixture.</summary>
	[OneTimeSetUp]
	public static async Task OneTimeSetUp() {
		// The seed repository fills the themes folder.
		_themesRoot = Path.Combine(Path.GetTempPath(), "localnotion-file-protection-themes-" + Guid.NewGuid().ToString("N"));
		var seedRoot = Path.Combine(_themesRoot, "seed");
		Directory.CreateDirectory(seedRoot);
		using var seed = await LocalNotionRepository.CreateNew(seedRoot, pathProfile: new LocalNotionPathProfile { ThemesPathR = _themesRoot });
	}

	/// <summary>Removes the themes.</summary>
	[OneTimeTearDown]
	public static void OneTimeTearDown() {
		// Only the folder of this fixture is removed.
		Assert.That(Path.GetFileName(_themesRoot), Does.StartWith("localnotion-file-protection-themes-"));
		Directory.Delete(_themesRoot, recursive: true);
	}

	/// <summary>Creates a repository that hosts its pages online.</summary>
	[SetUp]
	public async Task SetUp() {
		// It is a website without content.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-file-protection-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		var databaseID = Guid.NewGuid().ToString();
		var paths = LocalNotionPathProfile.WebHosting;
		paths.ThemesPathR = _themesRoot;
		_repository = (CMSLocalNotionRepository)await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: databaseID, pathProfile: paths);
		_repository.Resources.Create(
			new LocalNotionDatabase { ID = databaseID, Name = "example.invalid", Title = "CMS", PrimaryDataSourceID = Guid.NewGuid().ToString() }
		);
	}

	/// <summary>Removes the repository.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		_repository?.Dispose();
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-file-protection-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>A file that a protected page names and shows asks for the page's credential, and the file of another page does not.</summary>
	[Test]
	public async Task FileOfProtectedPageAsksForItsCredential() {
		// Two pages have a file each.
		var (own, other) = (AddFile("Own"), AddFile("Other"));
		AddPage("Protected", Credential, [own], [own]);
		AddPage("Public", null, [other], [other]);
		var mappings = await GenerateMappings();

		// The protected one asks the way its page does.
		Assert.That(Location(mappings, own), Does.Contain($"if ($http_authorization != \"Basic {Credential.ToBase64()}\") {{"));
		Assert.That(Location(mappings, own), Does.Contain("default_type text/plain;"));
		Assert.That(Accepts(mappings, own, Credential), Is.True);
		Assert.That(Accepts(mappings, own, OtherCredential) || Accepts(mappings, own, null), Is.False);
		Assert.That(Accepts(mappings, other, null), Is.True);
	}

	/// <summary>Every way of naming a file counts.</summary>
	[TestCase("block")]
	[TestCase("nested block")]
	[TestCase("cover")]
	[TestCase("icon")]
	[TestCase("property")]
	public async Task EveryWayOfNamingAFileProtectsIt(string way) {
		// The page names it in one place, and shows it.
		var file = AddFile("Own");
		var link = LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File);
		var page = AddPage("Protected", Credential, way == "block" ? [file] : [], [file]);
		var source = (Page)_repository.Objects.Get(page.ID);
		switch (way) {
			case "nested block":
				NameFile(page, file, nested: true);
				break;
			case "cover":
				source.Cover = new ExternalPageCover { External = new ExternalFileInfo { Url = link } };
				break;
			case "icon":
				source.Icon = new ExternalPageIcon { External = new ExternalFileInfo { Url = link } };
				break;
			case "property":
				source.Properties["Attachment"] = new FilesPropertyValue {
					Id = "attachment",
					Files = [new ExternalFileWithName { Name = "Own.txt", External = new ExternalFileWithName.Info { Url = link } }]
				};
				break;
		}
		_repository.Objects.Update(source);
		var mappings = await GenerateMappings();
		Assert.That(Accepts(mappings, file, null), Is.False);
		Assert.That(Accepts(mappings, file, Credential), Is.True);
	}

	/// <summary>A protected page's file asks for the credential where no page shows it, because nobody but its page's visitors has a use for it.</summary>
	[Test]
	public async Task FileThatNoPageShowsIsProtected() {
		// One page was rendered without it, and others were not rendered.
		var (unshown, unrendered) = (AddFile("Unshown"), AddFile("Unrendered"));
		AddPage("Protected", Credential, [unshown], []);
		AddPage("Unrendered", Credential, [unrendered], null);
		AddPage("Also Unrendered", OtherCredential, [unrendered], null);
		var mappings = await GenerateMappings();
		Assert.That(Accepts(mappings, unshown, null) || Accepts(mappings, unrendered, null), Is.False);
		Assert.That(Accepts(mappings, unshown, Credential) && Accepts(mappings, unrendered, Credential) && Accepts(mappings, unrendered, OtherCredential), Is.True);
	}

	/// <summary>A file that a page without a credential shows stays public, however the page writes its address.</summary>
	[TestCase("Cover & more ä", "<img src=\"{0}\">")]
	[TestCase("Cover & more ä", "<img src=\"https://example.invalid/{0}\">")]
	[TestCase("Cover & more ä", "<iframe src=\"viewer?file=https%3A%2F%2Fexample.invalid%2F{1}\">")]
	[TestCase("Cover & more ä", "<img src=\"{2}\">")]
	[TestCase("Cover%20twice", "<img src=\"{0}\">")]
	public async Task FileThatAPublicPageShowsStaysPublic(string title, string markup) {
		// Its name needs an encoding in an address and in markup.
		var file = AddFile(title);
		Assert.That(file.Renders[RenderType.File].Slug, Does.EndWith("/" + title + ".txt"));
		AddPage("Protected", Credential, [file], [file]);
		var page = AddPage("Public", null, [], []);
		Assert.That(Accepts(await GenerateMappings(), file, null), Is.False, "The public page does not show it yet.");

		// Rendering the public page again decides about it.
		var slug = file.Renders[RenderType.File].Slug;
		var content = string.Format(markup, slug, Uri.EscapeDataString(slug), slug.Replace("&", "&amp;").Replace(" ", "%20").Replace("ä", "%C3%A4"));
		ImportRender(page.ID, RenderType.HTML, content);
		Assert.That(Accepts(await GenerateMappings(), file, null), Is.True);
	}

	/// <summary>The pages of the website count as well, with every page of an article listing.</summary>
	[TestCase("cms/articles.html")]
	[TestCase("cms/articles-2.html")]
	public async Task FileThatAPublicWebsitePageShowsStaysPublic(string path) {
		// A listing shows the cover of an article that asks for a credential.
		var (shown, unshown) = (AddFile("Shown"), AddFile("Unshown"));
		AddPage("Protected", Credential, [shown, unshown], [shown, unshown]);
		WriteWebsitePage("cms/articles.html", []);
		WriteWebsitePage("cms/articles-2.html", []);
		WriteWebsitePage(path, [shown]);
		_repository.AddOrUpdateCMSItem(new CMSItem {
			Slug = "articles",
			RenderPath = "cms/articles.html",
			ListingRenderPaths = ["cms/articles.html", "cms/articles-2.html"]
		});
		var mappings = await GenerateMappings();
		Assert.That(Accepts(mappings, shown, null), Is.True);
		Assert.That(Accepts(mappings, unshown, null), Is.False);
	}

	/// <summary>A file that two protected pages name accepts the credential of each, so neither's visitors lose it.</summary>
	[Test]
	public async Task FileOfTwoPagesAcceptsBothCredentials() {
		// One of the credentials needs an escape in a pattern.
		const string special = "fixture-user:>>>";
		Assert.That(special.ToBase64(), Does.Contain("+"));
		var file = AddFile("Shared");
		AddPage("First", OtherCredential, [file], [file]);
		AddPage("Second", special, [file], [file]);
		var mappings = await GenerateMappings();

		// Nothing else is accepted, also where the pattern would match more without the escape.
		var pattern = $"^Basic ({special.ToBase64().Replace("+", "[+]")}|{OtherCredential.ToBase64()})$";
		Assert.That(Location(mappings, file), Does.Contain($"if ($http_authorization !~ \"{pattern}\") {{"));
		Assert.That(Accepts(mappings, file, OtherCredential) && Accepts(mappings, file, special), Is.True);
		Assert.That(Accepts(mappings, file, null) || Accepts(mappings, file, Credential), Is.False);
		Assert.That(AcceptsHeader(mappings, file, "Basic " + special.ToBase64().Replace("+", "")), Is.False);
		Assert.That(AcceptsHeader(mappings, file, "Basic " + OtherCredential.ToBase64() + "x"), Is.False);
	}

	/// <summary>Two pages with one credential ask for it once.</summary>
	[Test]
	public async Task FileOfTwoPagesWithOneCredentialAsksForIt() {
		// The condition is the one of a page.
		var file = AddFile("Shared");
		AddPage("First", Credential, [file], [file]);
		AddPage("Second", Credential, [file], [file]);
		Assert.That(Location(await GenerateMappings(), file), Does.Contain($"if ($http_authorization != \"Basic {Credential.ToBase64()}\") {{"));
	}

	/// <summary>A website page that combines protected pages has a credential of its own, with which its visitors see the files it shows.</summary>
	[Test]
	public async Task WebsitePageThatShowsAFileAddsItsCredential() {
		// A category combines the credentials of its pages, and a listing has several pages.
		const string combined = "fixture-user;other-user:fixture-password;other-password";
		var (file, listed, other) = (AddFile("File"), AddFile("Listed"), AddFile("Other"));
		AddPage("First", Credential, [file, listed, other], [file]);
		WriteWebsitePage("cms/category.html", [file]);
		WriteWebsitePage("cms/category-2.html", [listed]);
		_repository.AddOrUpdateCMSItem(new CMSItem {
			Slug = "category",
			RenderPath = "cms/category.html",
			ListingRenderPaths = ["cms/category.html", "cms/category-2.html"],
			Auth = combined
		});
		var mappings = await GenerateMappings();
		Assert.That(Accepts(mappings, file, combined) && Accepts(mappings, file, Credential), Is.True);
		Assert.That(Accepts(mappings, listed, combined) && Accepts(mappings, listed, Credential), Is.True);
		Assert.That(Accepts(mappings, other, combined), Is.False, "The category does not show it.");
		Assert.That(new[] { file, listed, other }.Any(candidate => Accepts(mappings, candidate, null)), Is.False);
	}

	/// <summary>A page whose Authentication is one word and its page of the website ask for one credential, and so do their files.</summary>
	[Test]
	public async Task FileOfPageWithOneWordAsksForOneCredential() {
		// The website keeps the word as the page has it.
		var file = AddFile("Own");
		AddPage("Protected", "word", [file], [file]);
		WriteWebsitePage("cms/protected.html", [file]);
		_repository.AddOrUpdateCMSItem(new CMSItem { Slug = "protected", RenderPath = "cms/protected.html", Auth = "word" });
		Assert.That(Location(await GenerateMappings(), file), Does.Contain($"if ($http_authorization != \"Basic {"word:word".ToBase64()}\") {{"));
	}

	/// <summary>A page inherits the credential of the page above it, also through a database, and so do its files.</summary>
	[TestCase(false)]
	[TestCase(true)]
	public async Task FileOfNestedPageAsksForTheInheritedCredential(bool throughDatabase) {
		// The nested page has no credential of its own.
		var (file, cover) = (AddFile("Own"), AddFile("Cover"));
		var parent = AddPage("Protected", Credential, [], []);
		var above = parent.ID;
		if (throughDatabase) {
			above = Guid.NewGuid().ToString();
			_repository.Objects.Create(new Database {
				Id = above,
				Title = [],
				Description = [],
				Parent = new PageParent { PageId = parent.ID },
				Cover = new ExternalPageCover { External = new ExternalFileInfo { Url = LocalNotionRenderLink.GenerateUrl(cover.ID, RenderType.File) } }
			});
			_repository.Resources.Create(new LocalNotionDatabase {
				ID = above,
				Name = "nested-database",
				Title = "Nested Database",
				ParentResourceID = parent.ID,
				PrimaryDataSourceID = Guid.NewGuid().ToString()
			});
		}
		AddPage("Nested", null, [file], [file], above);
		var mappings = await GenerateMappings();
		Assert.That(Accepts(mappings, file, null), Is.False);
		Assert.That(Accepts(mappings, file, Credential), Is.True);
		Assert.That(Accepts(mappings, cover, null), Is.EqualTo(!throughDatabase), "A database names files as well.");
	}

	/// <summary>The address of the stored file asks for the same credential where it differs from the file's route.</summary>
	[Test]
	public async Task StoredFileHasTheProtectionOfItsRoute() {
		// The route of the file is another one, and two pages with different credentials name it.
		var file = AddFile("Own");
		file.Renders[RenderType.File].Slug = "files/friendly";
		AddPage("First", Credential, [file], [file]);
		AddPage("Second", OtherCredential, [file], [file]);
		var mappings = await GenerateMappings();
		var stored = Locations(mappings, "/" + file.Renders[RenderType.File].LocalPath.ToUnixPath());
		Assert.That(stored, Has.Length.EqualTo(1));
		Assert.That(stored[0], Is.EqualTo(Location(mappings, file)));
		Assert.That(stored[0], Does.Contain("$http_authorization !~"));
	}

	/// <summary>A file that belongs to a protected page keeps the page's protection, whichever page shows it.</summary>
	[Test]
	public async Task FileWithAParentKeepsItsProtection() {
		// A pull sets no parent, so it was set on purpose.
		var parent = AddPage("Protected", Credential, [], []);
		var file = AddFile("Own", parent.ID);
		AddPage("Other", OtherCredential, [file], [file]);
		AddPage("Public", null, [file], [file]);
		var mappings = await GenerateMappings();
		Assert.That(Accepts(mappings, file, null) || Accepts(mappings, file, OtherCredential), Is.False);
		Assert.That(Accepts(mappings, file, Credential), Is.True);
	}

	/// <summary>A page or file without its file on disk, and a website page that was not rendered, hide nothing and stop nothing.</summary>
	[Test]
	public async Task MissingRenderIsIgnored() {
		// A file was not downloaded, a page's file was deleted, and two pages of the website have none.
		var file = AddFile("Own");
		var missing = new LocalNotionFile { ID = Guid.NewGuid().ToString(), Title = "Missing.txt", MimeType = "text/plain" };
		_repository.Resources.Create(missing);
		AddPage("Protected", Credential, [missing, file], [file]);
		_repository.AddOrUpdateCMSItem(new CMSItem { Slug = "unrendered" });
		var page = AddPage("Public", null, [file], [file]);
		File.Delete(Path.Combine(_root, page.Renders[RenderType.HTML].LocalPath));
		_repository.AddOrUpdateCMSItem(new CMSItem { Slug = "missing", RenderPath = "cms/missing.html" });
		Assert.That(Accepts(await GenerateMappings(), file, null), Is.False);
	}

	/// <summary>The mappings are the same in whichever order the pages come.</summary>
	[Test]
	public async Task OrderOfCredentialsIsStable() {
		// The same two pages name two files in another order.
		var (first, second) = (AddFile("First"), AddFile("Second"));
		AddPage("One", OtherCredential, [first], [first]);
		AddPage("Two", Credential, [first, second], [first, second]);
		AddPage("Three", OtherCredential, [second], [second]);
		var mappings = await GenerateMappings();
		Assert.That(Condition(Location(mappings, first)).Value, Does.Contain("!~"));
		Assert.That(Condition(Location(mappings, first)).Value, Is.EqualTo(Condition(Location(mappings, second)).Value));
	}

	/// <summary>A website without protected pages is not searched.</summary>
	[Test]
	public async Task WebsiteWithoutProtectedPagesIsNotSearched() {
		// Its pages and its files are public.
		var file = AddFile("Own");
		var page = AddPage("Public", null, [file], [file]);
		var searched = new List<string>();
		using (new FileStream(Path.Combine(_root, page.Renders[RenderType.HTML].LocalPath), FileMode.Open, FileAccess.Read, FileShare.None)) {
			var mappings = await GenerateMappings(new ObservingRepository(_repository) { SearchingLinkedFiles = searched.Add });
			Assert.That(Accepts(mappings, file, null), Is.True);
		}
		Assert.That(searched, Is.Empty);

		// Another page asks for a credential, and only its objects are searched.
		var other = AddPage("Protected", Credential, [file], [file]);
		await GenerateMappings(new ObservingRepository(_repository) { SearchingLinkedFiles = searched.Add });
		Assert.That(searched, Is.EqualTo(new[] { other.ID }));
		Assert.That(searched, Does.Not.Contain(page.ID));
	}

	/// <summary>A website that is no longer published keeps the protection of its pages' files.</summary>
	[Test]
	public async Task UnregisteredWebsiteKeepsTheProtection() {
		// The pages stay pulled.
		var file = AddFile("Own");
		AddPage("Protected", Credential, [file], [file]);
		_repository.UpdateCMSDatabase(null);
		await _repository.SaveAsync();
		using var repository = await LocalNotionRepository.Open(_root);
		Assert.That(repository, Is.Not.InstanceOf<CMSLocalNotionRepository>());
		var mappings = await GenerateMappings(repository);
		Assert.That(Accepts(mappings, file, null), Is.False);
		Assert.That(Accepts(mappings, file, Credential), Is.True);
	}

	/// <summary>The files of a page are the ones its objects name, each once, through every kind of repository.</summary>
	[Test]
	public async Task LinkedFilesAreTheFilesThatThePageNames() {
		// The page names one file twice, a page, an address that nothing was pulled from, and another page names another file.
		var (own, other) = (AddFile("Own"), AddFile("Other"));
		var neighbour = AddPage("Neighbour", null, [other], []);
		var page = AddPage("Page", null, [own, own], []);
		NameAddress(page, LocalNotionRenderLink.GenerateUrl(neighbour.ID, RenderType.HTML));
		NameAddress(page, LocalNotionRenderLink.GenerateUrl(Guid.NewGuid().ToString(), RenderType.File));
		await _repository.SaveAsync();
		Assert.That(_repository.Resources.GetLinkedFiles(page.ID), Is.EqualTo(new[] { own }));
		Assert.That(_repository.Resources.GetLinkedFiles(neighbour.ID), Is.EqualTo(new[] { other }));
		Assert.That(_repository.Resources.GetLinkedFiles(own.ID), Is.Empty);
		Assert.That(() => _repository.Resources.GetLinkedFiles(Guid.NewGuid().ToString()), Throws.InvalidOperationException);

		// The repositories around it answer the same.
		var synchronized = new SynchronizedLocalNotionRepository(_repository);
		Assert.That(synchronized.Resources.GetLinkedFiles(page.ID), Is.EqualTo(new[] { own }));
		using var monitored = new MonitoredRepository(_root);
		Assert.That(monitored.Resources.GetLinkedFiles(page.ID).Select(file => file.ID), Is.EqualTo(new[] { own.ID }));
	}

	/// <summary>Whether the route of a file lets a visitor with a credential in, or one without when it is null.</summary>
	private static bool Accepts(string mappings, LocalNotionFile file, string credential)
		=> AcceptsHeader(mappings, file, credential is null ? "" : "Basic " + credential.ToBase64());

	/// <summary>Whether the route of a file lets a request with an authorization header in.</summary>
	private static bool AcceptsHeader(string mappings, LocalNotionFile file, string header) {
		// Evaluate the condition the way Nginx does.
		var condition = Condition(Location(mappings, file));
		return !condition.Success || !(condition.Groups["operator"].Value == "!="
			? header != condition.Groups["value"].Value
			: !Regex.IsMatch(header, condition.Groups["value"].Value));
	}

	/// <summary>The condition under which a location refuses a visitor.</summary>
	private static Match Condition(string location)
		=> Regex.Match(location, @"if \(\$http_authorization (?<operator>!=|!~) ""(?<value>[^""]+)""\) \{\s+return 401;\s+\}\s+try_files ");

	/// <summary>The configuration of a file's route.</summary>
	private static string Location(string mappings, LocalNotionFile file) => Locations(mappings, "/" + file.Renders[RenderType.File].Slug).Single();

	/// <summary>The configurations of an address.</summary>
	private static string[] Locations(string mappings, string address)
		=> Regex.Matches(mappings, $@"^location = ""?{Regex.Escape(address)}""? \{{(?<body>.*?)(?=^location |\z)", RegexOptions.Multiline | RegexOptions.Singleline)
			.Select(match => match.Groups["body"].Value.Trim()).ToArray();

	/// <summary>The generated hosting of the repository.</summary>
	private Task<string> GenerateMappings() => GenerateMappings(_repository);

	/// <summary>The generated hosting of a repository.</summary>
	private static async Task<string> GenerateMappings(ILocalNotionRepository repository) {
		// The private folder holds the configuration.
		var generator = new NginxMappingsGenerator(repository);
		await generator.GenerateNGinxFolder();
		await generator.GenerateUrlMappingsFile();
		return await File.ReadAllTextAsync(Path.Combine(generator.CalculateNGinxFolderPath(), "conf", NginxMappingsGenerator.MappingFileName));
	}

	/// <summary>Adds a page that names files and whose render shows files. Without a list of them it has no render.</summary>
	private LocalNotionPage AddPage(string title, string authentication, LocalNotionFile[] named, LocalNotionFile[] shown, string parent = null) {
		// The Notion objects come first, as in a pull.
		var id = Guid.NewGuid().ToString();
		_repository.Objects.Create(new Page { Id = id, Parent = new WorkspaceParent(), Properties = new Dictionary<string, PropertyValue>() });
		_repository.Graphs.Create(new NotionObjectGraph { ObjectID = id, Children = [] });
		var page = new LocalNotionPage {
			ID = id,
			Name = title.ToLowerInvariant(),
			Title = title,
			ParentResourceID = parent,
			Keywords = [],
			CMSProperties = authentication is null ? null : new CMSProperties { Authentication = authentication }
		};
		_repository.Resources.Create(page);
		foreach (var file in named)
			NameFile(page, file);
		if (shown != null)
			ImportRender(id, RenderType.HTML, Show(shown));
		return page;
	}

	/// <summary>Adds a file the way a pull does, without a parent.</summary>
	private LocalNotionFile AddFile(string title, string parent = null) {
		// Its content is its title.
		var file = new LocalNotionFile { ID = Guid.NewGuid().ToString(), Title = title + ".txt", ParentResourceID = parent, MimeType = "text/plain" };
		_repository.Resources.Create(file);
		ImportRender(file.ID, RenderType.File, title);
		return file;
	}

	/// <summary>Adds a block to a page, or to one of its blocks, that names a file the way a pull saves it.</summary>
	private void NameFile(LocalNotionPage page, LocalNotionFile file, bool nested = false)
		=> NameAddress(page, LocalNotionRenderLink.GenerateUrl(file.ID, RenderType.File), nested);

	/// <summary>Adds a block to a page, or to one of its blocks, that has an address.</summary>
	private void NameAddress(LocalNotionPage page, string address, bool nested = false) {
		// The graph tells which blocks a page has.
		var image = new ImageBlock {
			Id = Guid.NewGuid().ToString(),
			Parent = new PageParent { PageId = page.ID },
			Image = new ExternalFile { External = new ExternalFile.Info { Url = address } }
		};
		_repository.Objects.Create(image);
		var node = new NotionObjectGraph { ObjectID = image.Id };
		var graph = _repository.Graphs.Get(page.ID);
		graph.Children = graph.Children.Append(nested ? new NotionObjectGraph { ObjectID = Guid.NewGuid().ToString(), Children = [node] } : node).ToArray();
		_repository.Graphs.Update(graph);
	}

	/// <summary>Writes a page of the website that shows files.</summary>
	private void WriteWebsitePage(string path, LocalNotionFile[] shown) {
		// The folder of the website may be new.
		Directory.CreateDirectory(Path.Combine(_root, "cms"));
		File.WriteAllText(Path.Combine(_root, path), Show(shown));
	}

	/// <summary>The content of a page that shows files.</summary>
	private static string Show(LocalNotionFile[] files)
		=> $"<html><body>{string.Concat(files.Select(file => $"<img src=\"https://example.invalid/{file.Renders[RenderType.File].Slug}\">"))}</body></html>";

	/// <summary>Gives a resource a file.</summary>
	private void ImportRender(string resourceID, RenderType type, string content) {
		// The repository copies it.
		var file = Path.GetTempFileName();
		File.WriteAllText(file, content);
		_repository.Resources.ImportRender(resourceID, type, file);
		File.Delete(file);
	}

	#region Inner Types

	/// <summary>Reports which resources' objects are searched for the files they name.</summary>
	private sealed class ObservingRepository : LocalNotionRepositoryDecorator {

		private readonly ObservingResourceRepository _resources;

		/// <summary>Wraps a repository.</summary>
		public ObservingRepository(ILocalNotionRepository repository)
			: base(repository) {
			_resources = new ObservingResourceRepository(this, repository.Resources);
		}

		/// <summary>Runs before each search.</summary>
		public Action<string> SearchingLinkedFiles { get; set; }

		/// <summary>The resources of the repository, which report every search for linked files.</summary>
		public override IResourceRepository Resources => _resources;
	}

	/// <summary>Reports a search for linked files to its owner and forwards it.</summary>
	private sealed class ObservingResourceRepository(ObservingRepository owner, IResourceRepository resources) : ResourceRepositoryDecorator(resources) {

		/// <inheritdoc />
		public override LocalNotionFile[] GetLinkedFiles(string resourceID) {
			// Observe, then forward.
			owner.SearchingLinkedFiles?.Invoke(resourceID);
			return base.GetLinkedFiles(resourceID);
		}
	}

	#endregion
}
