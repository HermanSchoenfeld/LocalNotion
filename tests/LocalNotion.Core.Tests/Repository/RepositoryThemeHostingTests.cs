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
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core.Tests;

// The renderer names a File too, so the one meant here is named.
using File = System.IO.File;

/// <summary>Covers the setting that decides where a repository's online pages load their theme files from.</summary>
[TestFixture]
[Category("Integration")]
[NonParallelizable]
public class RepositoryThemeHostingTests {

	private string _fixtureRoot;

	private string _themesRoot;

	private string _repositoryRoot;

	private string _registryFile;

	/// <summary>Extracts the themes once, for all repositories of the fixture.</summary>
	[OneTimeSetUp]
	public async Task OneTimeSetUp() {
		// The seed repository fills the themes folder.
		_fixtureRoot = Path.Combine(Path.GetTempPath(), "localnotion-repository-themes-" + Guid.NewGuid().ToString("N"));
		_themesRoot = Path.Combine(_fixtureRoot, "themes");
		var seedRoot = Path.Combine(_fixtureRoot, "seed");
		Directory.CreateDirectory(seedRoot);
		using var seed = await LocalNotionRepository.CreateNew(seedRoot, pathProfile: new LocalNotionPathProfile { ThemesPathR = _themesRoot });
	}

	/// <summary>Writes the registry of a repository made before the setting existed.</summary>
	[SetUp]
	public void SetUp() {
		// The registry names no hosting.
		_repositoryRoot = Path.Combine(_fixtureRoot, "repository-" + Guid.NewGuid().ToString("N"));
		_registryFile = Path.Combine(_repositoryRoot, ".localnotion", "registry.json");
		Directory.CreateDirectory(Path.GetDirectoryName(_registryFile));
		Tools.Json.WriteToFile(_registryFile, new LocalNotionRegistry {
			Paths = new LocalNotionPathProfile { ThemesPathR = _themesRoot },
			DefaultThemes = ["cms", "custom"]
		});
	}

	/// <summary>Removes the repository of the test.</summary>
	[TearDown]
	public void TearDown() {
		// Only folders of this fixture are removed.
		Assert.That(Path.GetDirectoryName(Path.GetFullPath(_repositoryRoot)), Is.EqualTo(_fixtureRoot));
		if (Directory.Exists(_repositoryRoot))
			Directory.Delete(_repositoryRoot, recursive: true);
	}

	/// <summary>Removes the extracted themes.</summary>
	[OneTimeTearDown]
	public void OneTimeTearDown() {
		// Only the folder of this fixture is removed.
		Assert.That(Path.GetFileName(_fixtureRoot), Does.StartWith("localnotion-repository-themes-"));
		if (Directory.Exists(_fixtureRoot))
			Directory.Delete(_fixtureRoot, recursive: true);
	}

	/// <summary>A registry without the setting uses the CDN, and using the CDN adds no setting to a registry.</summary>
	[Test]
	public async Task RegistryWithoutTheSettingUsesTheCdnAndKeepsItsShape() {
		// Change something else and save.
		using var repository = await LocalNotionRepository.Open(_repositoryRoot);
		Assert.That(repository.ThemeHosting, Is.EqualTo(ThemeHosting.Cdn));
		repository.UpdateGitSettings(enabled: true);
		await repository.SaveAsync();
		Assert.That(ReadRegistry().ContainsKey("theme_hosting"), Is.False);
	}

	/// <summary>Every accepted form of the setting is read.</summary>
	[TestCase("\"cdn\"", ThemeHosting.Cdn)]
	[TestCase("\"local\"", ThemeHosting.Local)]
	[TestCase("\"Local\"", ThemeHosting.Local)]
	[TestCase("null", ThemeHosting.Cdn)]
	public async Task SettingIsReadFromTheRegistry(string value, ThemeHosting expected) {
		// Write the value by hand, as a user may.
		var registry = ReadRegistry();
		registry["theme_hosting"] = JToken.Parse(value);
		await File.WriteAllTextAsync(_registryFile, registry.ToString());
		using var repository = await LocalNotionRepository.Open(_repositoryRoot);
		Assert.That(repository.ThemeHosting, Is.EqualTo(expected));
		Assert.That(repository.RequiresSave, Is.False);
	}

	/// <summary>An unknown value is reported instead of falling back to the CDN unnoticed.</summary>
	[Test]
	public async Task UnknownSettingIsRejected() {
		// The registry names something that is neither of the two.
		var registry = ReadRegistry();
		registry["theme_hosting"] = "elsewhere";
		await File.WriteAllTextAsync(_registryFile, registry.ToString());
		await Assert.ThatAsync(async () => await LocalNotionRepository.Open(_repositoryRoot), Throws.InstanceOf<JsonException>());
	}

	/// <summary>A changed setting is saved, and changing it back removes it from the registry.</summary>
	[Test]
	public async Task ChangedSettingIsSavedAndReadAgain() {
		// Host the theme files.
		using (var repository = await LocalNotionRepository.Open(_repositoryRoot)) {
			repository.UpdateThemeHosting(ThemeHosting.Local);
			await repository.SaveAsync();
		}
		Assert.That((string)ReadRegistry()["theme_hosting"], Is.EqualTo("local"));

		// Return to the CDN.
		using (var repository = await LocalNotionRepository.Open(_repositoryRoot)) {
			Assert.That(repository.ThemeHosting, Is.EqualTo(ThemeHosting.Local));
			Assert.That(repository.DefaultThemes, Is.EqualTo(new[] { "cms", "custom" }), "The setting does not change which themes are used.");
			repository.UpdateThemeHosting(ThemeHosting.Cdn);
			await repository.SaveAsync();
		}
		Assert.That(ReadRegistry().ContainsKey("theme_hosting"), Is.False);
	}

	/// <summary>A new repository is created with the hosting it is given.</summary>
	[TestCase(ThemeHosting.Cdn)]
	[TestCase(ThemeHosting.Local)]
	public async Task NewRepositoryHasTheHostingItIsCreatedWith(ThemeHosting hosting) {
		// Create a repository beside the others.
		var root = Path.Combine(_repositoryRoot, "new");
		Directory.CreateDirectory(root);
		using var repository = await LocalNotionRepository.CreateNew(root, pathProfile: new LocalNotionPathProfile { ThemesPathR = _themesRoot }, themeHosting: hosting);
		Assert.That(repository.ThemeHosting, Is.EqualTo(hosting));
		Assert.That(repository.RequiresSave, Is.False);
	}

	/// <summary>Setting the hosting a repository has changes nothing.</summary>
	[Test]
	public async Task UnchangedSettingLeavesTheRepositoryClean() {
		// Listen for changes.
		using var repository = await LocalNotionRepository.Open(_repositoryRoot);
		var before = await File.ReadAllBytesAsync(_registryFile);
		var notifications = new List<string>();
		repository.Changing += _ => notifications.Add("changing");
		repository.Changed += _ => notifications.Add("changed");

		// Set the current hosting and save.
		repository.UpdateThemeHosting(ThemeHosting.Cdn);
		await repository.SaveAsync();
		Assert.That(repository.RequiresSave, Is.False);
		Assert.That(notifications, Is.Empty);
		Assert.That(await File.ReadAllBytesAsync(_registryFile), Is.EqualTo(before));
	}

	/// <summary>A change is announced before and after it, and is not saved until the repository is.</summary>
	[Test]
	public async Task ChangeIsAnnouncedAndNeedsASave() {
		// Record what the listeners see.
		using var repository = await LocalNotionRepository.Open(_repositoryRoot);
		var before = await File.ReadAllBytesAsync(_registryFile);
		var observations = new List<string>();
		repository.Changing += _ => observations.Add($"changing {repository.ThemeHosting} {repository.RequiresSave}");
		repository.Changed += _ => observations.Add($"changed {repository.ThemeHosting} {repository.RequiresSave}");
		repository.UpdateThemeHosting(ThemeHosting.Local);
		Assert.That(observations, Is.EqualTo(new[] { "changing Cdn False", "changed Local True" }));
		Assert.That(await File.ReadAllBytesAsync(_registryFile), Is.EqualTo(before));
	}

	/// <summary>A value outside the enumeration is rejected before anything changes.</summary>
	[Test]
	public async Task UndefinedHostingIsRejected() {
		// The value has no name.
		using var repository = await LocalNotionRepository.Open(_repositoryRoot);
		Assert.That(() => repository.UpdateThemeHosting((ThemeHosting)99), Throws.TypeOf<ArgumentOutOfRangeException>());
		Assert.That(repository.RequiresSave, Is.False);

		// A new repository is not created with it either.
		var root = Path.Combine(_repositoryRoot, "new");
		Directory.CreateDirectory(root);
		await Assert.ThatAsync(async () => await LocalNotionRepository.CreateNew(root, themeHosting: (ThemeHosting)99), Throws.InstanceOf<ArgumentException>());
		Assert.That(Directory.EnumerateFileSystemEntries(root), Is.Empty);
	}

	/// <summary>A repository that is not loaded has no setting to read or change.</summary>
	[Test]
	public void UnloadedRepositoryRejectsTheSetting() {
		// The registry is not read yet.
		using var repository = new LocalNotionRepository(_registryFile);
		Assert.That(() => repository.ThemeHosting, Throws.TypeOf<InvalidOperationException>());
		Assert.That(() => repository.UpdateThemeHosting(ThemeHosting.Local), Throws.TypeOf<InvalidOperationException>());
	}

	/// <summary>A decorator forwards the setting, and the synchronized one holds its lock meanwhile.</summary>
	[Test]
	public async Task SynchronizedDecoratorScopesReadsAndChanges() {
		// Watch the lock from the repository beneath.
		using var repository = await LocalNotionRepository.Open(_repositoryRoot);
		var observing = new ObservingRepository(repository);
		var synchronized = new SynchronizedLocalNotionRepository(observing);
		observing.ReadingThemeHosting = () => Assert.That(synchronized.ThreadLock.IsReadLockHeld, Is.True);
		repository.Changing += _ => Assert.That(synchronized.ThreadLock.IsWriteLockHeld, Is.True);

		// Read, change and read again.
		Assert.That(synchronized.ThemeHosting, Is.EqualTo(ThemeHosting.Cdn));
		synchronized.UpdateThemeHosting(ThemeHosting.Local);
		Assert.That(synchronized.ThemeHosting, Is.EqualTo(ThemeHosting.Local));
		Assert.That(repository.ThemeHosting, Is.EqualTo(ThemeHosting.Local));
		Assert.That(synchronized.ThreadLock.IsReadLockHeld || synchronized.ThreadLock.IsWriteLockHeld, Is.False);
	}

	/// <summary>A read-only view of a repository cannot change the setting.</summary>
	[Test]
	public async Task MonitoredRepositoryRejectsAChange() {
		// The view watches the registry and never writes it.
		var before = await File.ReadAllBytesAsync(_registryFile);
		using var monitored = new MonitoredRepository(_repositoryRoot);
		Assert.That(() => monitored.UpdateThemeHosting(ThemeHosting.Local), Throws.TypeOf<NotSupportedException>());
		Assert.That(await File.ReadAllBytesAsync(_registryFile), Is.EqualTo(before));
	}

	/// <summary>The registry on disk.</summary>
	private JObject ReadRegistry() => JObject.Parse(File.ReadAllText(_registryFile));

	#region Inner Types

	/// <summary>Reports when the setting is read.</summary>
	private sealed class ObservingRepository(ILocalNotionRepository repository) : LocalNotionRepositoryDecorator(repository) {

		/// <summary>Runs before each read.</summary>
		public Action ReadingThemeHosting { get; set; }

		/// <inheritdoc />
		public override ThemeHosting ThemeHosting {
			get {
				// Observe, then forward.
				ReadingThemeHosting?.Invoke();
				return base.ThemeHosting;
			}
		}
	}

	#endregion
}
