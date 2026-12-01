// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Covers the update scope of a repository's resources. Changes inside a scope are saved once, when the outermost scope ends, also when the work inside
/// it failed. A change outside any scope waits for an explicit save.
/// </summary>
[TestFixture]
[Category("Integration")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[Parallelizable(ParallelScope.Children)]
public class ResourceUpdateScopeTests {

	private static string _themesRoot;

	private string _root;

	private LocalNotionRepository _repository;

	/// <summary>Extracts the themes once, for all repositories of the fixture.</summary>
	[OneTimeSetUp]
	public static async Task OneTimeSetUp() {
		// The seed repository fills the themes folder.
		_themesRoot = Path.Combine(Path.GetTempPath(), "localnotion-update-scope-themes-" + Guid.NewGuid().ToString("N"));
		var seedRoot = Path.Combine(_themesRoot, "seed");
		Directory.CreateDirectory(seedRoot);
		using var seed = await LocalNotionRepository.CreateNew(seedRoot, pathProfile: new LocalNotionPathProfile { ThemesPathR = _themesRoot });
	}

	/// <summary>Removes the themes.</summary>
	[OneTimeTearDown]
	public static void OneTimeTearDown() {
		// Only the folder of this fixture is removed.
		Assert.That(Path.GetFileName(_themesRoot), Does.StartWith("localnotion-update-scope-themes-"));
		Directory.Delete(_themesRoot, recursive: true);
	}

	/// <summary>Creates an empty repository that publishes a website, which is the kind that a monitored repository opens.</summary>
	[SetUp]
	public async Task SetUp() {
		// Each test has a folder of its own.
		_root = Path.Combine(Path.GetTempPath(), "localnotion-update-scope-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
		var paths = LocalNotionPathProfile.WebHosting;
		paths.ThemesPathR = _themesRoot;
		_repository = await LocalNotionRepository.CreateNew(_root, cmsDatabaseID: Guid.NewGuid().ToString(), pathProfile: paths);
	}

	/// <summary>Removes the repository.</summary>
	[TearDown]
	public void TearDown() {
		// Only the folder of this test is removed.
		_repository?.Dispose();
		Assert.That(Path.GetFileName(_root), Does.StartWith("localnotion-update-scope-"));
		Directory.Delete(_root, recursive: true);
	}

	/// <summary>A scope saves what was changed inside it when it ends.</summary>
	[Test]
	public async Task AScopeSavesWhenItEnds() {
		// Nothing is on disk while the scope is open.
		await using (_repository.Resources.EnterUpdateScope()) {
			AddFile("first.txt");
			Assert.That(SavedFiles(), Is.Empty);
			Assert.That(_repository.RequiresSave, Is.True);
		}

		// The end of the scope saved it.
		Assert.That(SavedFiles(), Is.EqualTo(new[] { "first.txt" }));
		Assert.That(_repository.RequiresSave, Is.False);
	}

	/// <summary>Scopes inside a scope join it, so the repository is saved when the outermost one ends and not before.</summary>
	[Test]
	public async Task NestedScopesSaveWithTheOutermost() {
		// Two scopes end inside the outer one, the second of them two levels down.
		await using (_repository.Resources.EnterUpdateScope()) {
			await using (_repository.Resources.EnterUpdateScope())
				AddFile("first.txt");
			Assert.That(SavedFiles(), Is.Empty);
			await using (_repository.Resources.EnterUpdateScope())
				await using (_repository.Resources.EnterUpdateScope())
					AddFile("second.txt");
			Assert.That(SavedFiles(), Is.Empty);
		}

		// The outermost scope saved both.
		Assert.That(SavedFiles(), Is.EqualTo(new[] { "first.txt", "second.txt" }));
	}

	/// <summary>The outermost scope saves exactly once, however many scopes joined it.</summary>
	[Test]
	public async Task TheOutermostScopeSavesOnce() {
		// The saves that pass through a synchronized repository can be counted.
		using var synchronized = new CountingRepository(_repository);
		await using (synchronized.Resources.EnterUpdateScope()) {
			await using (synchronized.Resources.EnterUpdateScope())
				AddFile("first.txt");
			await using (_repository.Resources.EnterUpdateScope())
				AddFile("second.txt");
			Assert.That(synchronized.Saves, Is.Zero);
		}

		// One save through the repository that opened the outermost scope, although a scope of the repository inside it had joined.
		Assert.That(synchronized.Saves, Is.EqualTo(1));
		Assert.That(SavedFiles(), Is.EqualTo(new[] { "first.txt", "second.txt" }));
	}

	/// <summary>A scope whose work failed still saves, so that what was changed until then is kept.</summary>
	[Test]
	public void AScopeThatFailsStillSaves() {
		// The work fails after its first change.
		Assert.That(async () => {
			await using (_repository.Resources.EnterUpdateScope()) {
				AddFile("first.txt");
				throw new InvalidOperationException("The pull failed.");
			}
		}, Throws.InvalidOperationException.With.Message.EqualTo("The pull failed."));

		// The change is on disk.
		Assert.That(SavedFiles(), Is.EqualTo(new[] { "first.txt" }));
		Assert.That(_repository.RequiresSave, Is.False);
	}

	/// <summary>A change outside any scope is saved by the explicit save, as it always was.</summary>
	[Test]
	public async Task AChangeOutsideAScopeWaitsForTheSave() {
		// Nothing saves it on its own.
		AddFile("first.txt");
		Assert.That(SavedFiles(), Is.Empty);
		Assert.That(_repository.RequiresSave, Is.True);

		// The save does.
		await _repository.SaveAsync();
		Assert.That(SavedFiles(), Is.EqualTo(new[] { "first.txt" }));
	}

	/// <summary>A scope that is entered after another has ended is a scope of its own and saves again.</summary>
	[Test]
	public async Task ScopesOneAfterTheOtherSaveEach() {
		// Two batches.
		using var synchronized = new CountingRepository(_repository);
		await using (synchronized.Resources.EnterUpdateScope())
			AddFile("first.txt");
		await using (synchronized.Resources.EnterUpdateScope())
			AddFile("second.txt");

		// A save each.
		Assert.That(synchronized.Saves, Is.EqualTo(2));
	}

	/// <summary>A monitored repository cannot be saved, so its scope fails when it ends.</summary>
	[Test]
	public async Task AMonitoredRepositoryRefusesTheSaveOfItsScope() {
		// The repository on disk is read by the monitored one.
		await _repository.SaveAsync();
		using var monitored = new MonitoredRepository(_root);

		// Entering the scope is possible, and its end is the save that is refused.
		Assert.That(async () => {
			await using (monitored.Resources.EnterUpdateScope()) {
			}
		}, Throws.TypeOf<NotSupportedException>());
	}

	/// <summary>Adds a file resource, which marks the repository as needing a save.</summary>
	private void AddFile(string title) => _repository.Resources.Create(new LocalNotionFile { ID = Guid.NewGuid().ToString(), Title = title, MimeType = "text/plain" });

	/// <summary>The titles of the files that the registry on disk records.</summary>
	private string[] SavedFiles()
		=> JObject.Parse(File.ReadAllText(Path.Combine(_root, LocalNotionPathProfile.Default.RegistryPathR)))["resources"]
			.Where(resource => (string)resource["type"] == "file")
			.Select(resource => (string)resource["title"])
			.ToArray();

	#region Inner Types

	/// <summary>
	/// Counts the saves that pass through a synchronized repository. The save itself goes to the wrapped repository without the lock, because the
	/// synchronized save holds a thread-bound lock over an await and fails when the save continues on another thread.
	/// </summary>
	private sealed class CountingRepository(ILocalNotionRepository repository) : SynchronizedLocalNotionRepository(repository) {

		/// <summary>How often the repository was asked to save.</summary>
		public int Saves { get; private set; }

		/// <inheritdoc />
		public override Task SaveAsync() {
			// Count, then save without the lock.
			Saves++;
			return InternalRepository.SaveAsync();
		}

		/// <summary>Leaves the wrapped repository open, since the fixture disposes it.</summary>
		public override void Dispose() {
		}
	}

	#endregion
}
