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
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>Owns source projection, destination allocation, and persistence outside the renderer.</summary>
public class RenderingManager {

	// What the name of a library's index file adds to the name of the library's first page.
	private const string LibraryIndexSuffix = "_library.js";

	private readonly Dictionary<string, string> _cmsDestinations = new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, string[]> _cmsListingDestinations = new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, CmsArticleListing> _cmsArticleListings = new(StringComparer.OrdinalIgnoreCase);

	private readonly Dictionary<string, CmsRenderState> _previousCmsStates = new(StringComparer.OrdinalIgnoreCase);

	private readonly ThemeCatalog _themes;

	private ILocalNotionRepository _sources;

	private HtmlRenderer _html;

	private HashSet<string> _publishedAssets;

	private OfflineAddressResolver _offlineAddresses;

	public RenderingManager(ILocalNotionRepository repository, ILogger logger = null) {
		this.Repository = repository ?? throw new ArgumentNullException(nameof(repository));
		this.Logger = logger ?? new NoOpLogger();
		_sources = repository;
		_themes = new ThemeCatalog(new ThemeOptions {
			ThemesDirectory = repository.Paths.GetInternalResourceFolderPath(InternalResourceType.Themes, FileSystemPathType.Absolute)
		});
		_html = new HtmlRenderer(_themes);
	}

	public ILogger Logger { get; set; }

	public string AssetsDirectory => Path.Combine(Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute), Constants.DefaultRenderAssetsFolderName);

	protected ILocalNotionRepository Repository { get; }

	/// <summary>Uses one theme and source snapshot and verifies each asset once for a render batch.</summary>
	public ActionScope BeginBatch() {
		var renderer = new HtmlRenderer(_themes.CreateSnapshot());
		var previousRenderer = _html;
		var previousAssets = _publishedAssets;
		var previousSources = _sources;
		if (previousAssets is null) {
			_cmsDestinations.Clear();
			_cmsListingDestinations.Clear();
			_cmsArticleListings.Clear();
			_previousCmsStates.Clear();
			_sources = new RenderSourceRepository(Repository);
		}
		_html = renderer;
		_publishedAssets = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
		return new ActionScope(() => {
			_html = previousRenderer;
			_publishedAssets = previousAssets;
			_sources = previousSources;
		});
	}

	/// <summary>Reserve the whole render batch before projection so forward links use final filenames.</summary>
	public void PrepareRenderPaths(IEnumerable<string> resourceIDs, RenderType renderTypeValue = RenderType.HTML, IEnumerable<CMSItem> cmsItems = null, bool faultTolerant = false, CancellationToken cancellationTokenValue = default) {
		EnsureSupported(renderTypeValue);
		cancellationTokenValue.ThrowIfCancellationRequested();
		foreach (var resourceID in resourceIDs.Distinct(StringComparer.OrdinalIgnoreCase))
			Reserve(() => ReserveResourcePath(resourceID));
		if (cmsItems != null) {
			var items = cmsItems.ToArray();
			foreach (var item in items)
				Reserve(() => ReserveCmsPath(item));
			// Primary CMS destinations have priority over supplementary listing files.
			foreach (var item in items.Where(item => item.IsListing))
				Reserve(() => ReserveCmsListingPaths(item));
			// Every page of a library names the library's index file, so its name is settled before any of them is projected.
			foreach (var item in items.Where(item => item.IsListing))
				Reserve(() => ReserveLibraryIndexPath(item));
		}
		void Reserve(Action actionValue) {
			cancellationTokenValue.ThrowIfCancellationRequested();
			try { actionValue(); } catch (OperationCanceledException) { throw; } catch (Exception error) when (faultTolerant) { Logger.Warning("Failed to reserve a render destination; rendering will report the affected resource."); Logger.Exception(error); }
		}
	}

	public string RenderLocalResource(string resourceID, RenderType renderTypeValue, RenderMode renderModeValue) {
		EnsureSupported(renderTypeValue);
		ArgumentNullException.ThrowIfNull(resourceID);
		var resource = GetEditableResource(resourceID);
		var destination = ReserveResourcePath(resource.ID);
		var directoryValue = Path.GetDirectoryName(destination);
		var temporary = Path.GetTempFileName();
		try {
			DocumentBlock model = new NotionRenderModelBuilder(_sources, Logger).Build(resource.ID, directoryValue);
			var result = _html.Render(model, Options(directoryValue, renderModeValue));
			PublishAssets(result.Assets);
			File.WriteAllText(temporary, ResolveOfflineAddresses(result.Html, directoryValue));
			return Repository.Resources.ImportRender(resource.ID, RenderType.HTML, temporary);
		} catch (OperationCanceledException) {
			throw;
		} catch (Exception error) {
			// Preserve the existing diagnostic-render behavior and the original exception.
			Tools.Exceptions.ExecuteIgnoringException(() => {
				File.WriteAllText(temporary, error.ToDiagnosticString());
				Repository.Resources.ImportRender(resource.ID, RenderType.HTML, temporary);
			});
			throw;
		} finally {
			File.Delete(temporary);
		}
	}

	public void RenderCMSItem(CMSItem item) {
		if (Repository is not CMSLocalNotionRepository cmsRepository)
			throw new InvalidOperationException("CMS rendering requires a CMS repository.");
		ArgumentNullException.ThrowIfNull(item);
		CaptureCmsState(item);
		var previous = _previousCmsStates[item.Slug];
		string[] destinations;
		string indexDestination;
		try {
			var destination = ReserveCmsPath(item);
			destinations = item.IsListing ? ReserveCmsListingPaths(item) : [destination];
			indexDestination = item.IsListing ? ReserveLibraryIndexPath(item) : null;
			var outputs = new List<CmsOutput>();
			// Project and render every slice before replacing any existing listing output.
			for (var index = 0; index < destinations.Length; index++) {
				var directoryValue = Path.GetDirectoryName(destinations[index]);
				Logger.Info($"Rendering CMS item '{Path.GetRelativePath(Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute), destinations[index])}'");
				DocumentBlock document = new CmsRenderModelBuilder(cmsRepository, directoryValue, Logger, _sources)
					.Build(item, index + 1, item.IsListing ? _cmsArticleListings[item.Slug] : null);
				var result = _html.Render(document, Options(directoryValue, RenderMode.ReadOnly));
				PublishAssets(result.Assets);
				var html = ResolveOfflineAddresses(result.Html, directoryValue);
#if CleanHTML
				if (document.RenderFrame && !result.SuppressFormatting)
					html = HtmlFormatting.Format(html);
#endif
				outputs.Add(new CmsOutput(destinations[index], html));
			}
			// A library's own page also writes the hierarchy that every page of the library loads.
			if (indexDestination != null)
				outputs.Add(new CmsOutput(indexDestination, RenderLibraryIndex(cmsRepository, item, indexDestination)));
			var repositoryPath = Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute);
			WriteOutputs(outputs.ToArray(), () => {
				item.ListingRenderPaths = item.IsListing ? destinations.Select(path => Path.GetRelativePath(repositoryPath, path).Replace('\\', '/')).ToArray() : [];
				item.LibraryIndexPath = indexDestination == null ? null : Path.GetRelativePath(repositoryPath, indexDestination).Replace('\\', '/');
				item.Dirty = false;
				if (cmsRepository.ContainsCmsItem(item.Slug))
					cmsRepository.UpdateCMSItem(item);
			});
		} catch {
			RestoreCmsState(item);
			throw;
		}
		_previousCmsStates.Remove(item.Slug);
		// Retirement follows the commit boundary. A cleanup failure must retain the new, complete manifest.
		var written = indexDestination == null ? destinations : destinations.Append(indexDestination).ToArray();
		var retired = previous.ListingRenderPaths.Append(previous.RenderPath).Append(previous.LibraryIndexPath)
			.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct();
		foreach (var path in retired) {
			var absolute = Path.GetFullPath(path, Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute));
			if (!written.Any(current => PathsEqual(current, absolute)) && File.Exists(absolute))
				File.Delete(absolute);
		}
	}

	private LocalNotionEditableResource GetEditableResource(string resourceID) {
		if (!Repository.Resources.TryGet(resourceID, out var resource) && Guid.TryParse(resourceID, out var guidValue)) {
			if (!Repository.Resources.TryGet(LocalNotionHelper.ObjectGuidToId(guidValue), out resource))
				Repository.Resources.TryGet(guidValue.ToString("N"), out resource);
		}
		return resource as LocalNotionEditableResource
			?? throw new InvalidOperationException($"Resource '{resourceID}' is not a page or database.");
	}

	private string ReserveResourcePath(string resourceID) {
		var resource = GetEditableResource(resourceID);
		if (!resource.Renders.TryGetValue(RenderType.HTML, out var entry)) {
			Repository.Resources.ImportBlankRender(resource.ID, RenderType.HTML);
			entry = resource.Renders[RenderType.HTML];
		}
		return Path.GetFullPath(entry.LocalPath, Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute));
	}

	private string ReserveCmsPath(CMSItem item) {
		CaptureCmsState(item);
		if (_cmsDestinations.TryGetValue(item.Slug, out var reserved))
			return reserved;
		var root = Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute);
		var desired = Repository.Paths.CalculateResourceFilePath(LocalNotionResourceType.CMS, item.Slug, item.Title, RenderType.HTML, FileSystemPathType.Absolute);
		var previous = string.IsNullOrWhiteSpace(item.RenderPath) ? null : Path.GetFullPath(item.RenderPath, root);
		var unconflictedPrevious = previous == null ? null : Repository.Paths.RemoveConflictResolutionFromFilePath(previous);
		var destination = unconflictedPrevious != null && PathsEqual(unconflictedPrevious, desired)
			? previous : Repository.Paths.ResolveConflictingFilePath(desired);
		Directory.CreateDirectory(Path.GetDirectoryName(destination));
		// A placeholder reserves the filename for subsequent members of this batch.
		if (!File.Exists(destination)) {
			using var placeholder = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
			_previousCmsStates[item.Slug].NewOutputs.Add(destination);
		}
		item.RenderPath = Path.GetRelativePath(root, destination).Replace('\\', '/');
		_cmsDestinations[item.Slug] = destination;
		if (Repository is CMSLocalNotionRepository cmsRepository && cmsRepository.ContainsCmsItem(item.Slug))
			cmsRepository.UpdateCMSItem(item);
		return destination;
	}

	private string[] ReserveCmsListingPaths(CMSItem item) {
		if (_cmsListingDestinations.TryGetValue(item.Slug, out var reserved))
			return reserved;
		if (Repository is not CMSLocalNotionRepository cmsRepository)
			throw new InvalidOperationException("CMS rendering requires a CMS repository.");
		var primary = ReserveCmsPath(item);
		var root = Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute);
		var state = _previousCmsStates[item.Slug];
		var listing = new CmsArticleListing(cmsRepository, item);
		_cmsArticleListings[item.Slug] = listing;
		var destinations = new string[listing.PageCount];
		destinations[0] = primary;
		for (var index = 1; index < destinations.Length; index++) {
			var desired = Path.Combine(Path.GetDirectoryName(primary), Path.GetFileNameWithoutExtension(primary) + "_page_" + (index + 1) + ".html");
			var previous = state.ListingRenderPaths.Length > index ? Path.GetFullPath(state.ListingRenderPaths[index], root) : null;
			var destination = previous != null && PathsEqual(Repository.Paths.RemoveConflictResolutionFromFilePath(previous), desired)
				&& !_cmsDestinations.Values.Any(path => PathsEqual(path, previous))
				? previous : Repository.Paths.ResolveConflictingFilePath(desired);
			if (!File.Exists(destination)) {
				using var placeholder = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
				state.NewOutputs.Add(destination);
			}
			destinations[index] = destination;
		}
		item.ListingRenderPaths = destinations.Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).ToArray();
		_cmsListingDestinations[item.Slug] = destinations;
		return destinations;
	}

	// The index of a library has one name beside the library's first page, because every page of the library names it. A topic has none.
	private string ReserveLibraryIndexPath(CMSItem item) {
		if (Repository is not CMSLocalNotionRepository cmsRepository)
			throw new InvalidOperationException("CMS rendering requires a CMS repository.");
		var primary = ReserveCmsPath(item);
		if (!cmsRepository.CMSDatabase.TryGetContent(item.Slug, out var node) || !CmsLibrary.TryFind(node, out var library) || !ReferenceEquals(library.Root, node))
			return null;
		var destination = Path.Combine(Path.GetDirectoryName(primary), Path.GetFileNameWithoutExtension(primary) + LibraryIndexSuffix);
		item.LibraryIndexPath = Path.GetRelativePath(Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute), destination).Replace('\\', '/');
		if (cmsRepository.ContainsCmsItem(item.Slug))
			cmsRepository.UpdateCMSItem(item);
		return destination;
	}

	// The whole hierarchy of a library as the script that hands it to the library's pages, under the library's key.
	private string RenderLibraryIndex(CMSLocalNotionRepository cmsRepository, CMSItem item, string destination) {
		// Render the hierarchy with the links that a page beside the file would have.
		var directoryValue = Path.GetDirectoryName(destination);
		DocumentBlock navigation = new CmsRenderModelBuilder(cmsRepository, directoryValue, Logger, _sources).BuildLibraryNavigation(item);
		var result = _html.Render(navigation, Options(directoryValue, RenderMode.ReadOnly));
		PublishAssets(result.Assets);

		// Every page of the library loads the file, so the line breaks and indentation between its tags are left out.
		var markup = Regex.Replace(ResolveOfflineAddresses(result.Html, directoryValue), @"\s*[\r\n]+\s*", string.Empty);
		var key = new CmsLibrary(cmsRepository.CMSDatabase.GetContent(item.Slug)).Key;
		return "(window.localNotionLibraries = window.localNotionLibraries || {})[" + JsonConvert.ToString(key) + "] = " + JsonConvert.ToString(markup) + ";\n";
	}

	private void CaptureCmsState(CMSItem item) {
		if (!_previousCmsStates.ContainsKey(item.Slug))
			_previousCmsStates[item.Slug] = new CmsRenderState(item.RenderPath, item.ListingRenderPaths?.ToArray() ?? [], item.LibraryIndexPath, item.Dirty);
	}

	private void RestoreCmsState(CMSItem item) {
		if (!_previousCmsStates.Remove(item.Slug, out var state))
			return;
		item.RenderPath = state.RenderPath;
		item.ListingRenderPaths = state.ListingRenderPaths;
		item.LibraryIndexPath = state.LibraryIndexPath;
		item.Dirty = state.Dirty;
		_cmsDestinations.Remove(item.Slug);
		_cmsListingDestinations.Remove(item.Slug);
		_cmsArticleListings.Remove(item.Slug);
		if (Repository is CMSLocalNotionRepository cmsRepository && cmsRepository.ContainsCmsItem(item.Slug))
			cmsRepository.UpdateCMSItem(item);
		foreach (var path in state.NewOutputs)
			if (File.Exists(path) && new FileInfo(path).Length == 0)
				File.Delete(path);
	}

	// A page for viewing from disk cannot use an address that begins with a slash, so each one that names something in the repository is
	// replaced by the path to it. An online page keeps its addresses.
	private string ResolveOfflineAddresses(string html, string directoryValue)
		=> Repository.Paths.Mode == LocalNotionMode.Offline ? (_offlineAddresses ??= new OfflineAddressResolver(Repository)).Resolve(html, directoryValue) : html;

	private RenderOptions Options(string directoryValue, RenderMode mode) {
		var assetRelativePath = Path.GetRelativePath(directoryValue, AssetsDirectory).Replace('\\', '/');
		var assetBase = Repository.Paths.Mode == LocalNotionMode.Online
			? Repository.Paths.GetRemoteHostedBaseUrl().TrimEnd('/') + "/" + Path.GetRelativePath(Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute), AssetsDirectory).Replace('\\', '/')
			: assetRelativePath;
		return new RenderOptions {
			Themes = Repository.DefaultThemes,
			Mode = mode == RenderMode.Editable ? Sphere10.Framework.Web.VisualRenderer.RenderMode.Editable : Sphere10.Framework.Web.VisualRenderer.RenderMode.ReadOnly,
			Environment = Repository.Paths.Mode == LocalNotionMode.Online ? RenderEnvironment.Online : RenderEnvironment.Offline,
			AssetBaseUrl = assetBase,
			ThemeHosting = Repository.ThemeHosting
		};
	}

	private void PublishAssets(IEnumerable<RenderAsset> assets) {
		var root = Path.GetFullPath(AssetsDirectory);
		var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
		foreach (var asset in assets) {
			var pathValue = Path.GetFullPath(asset.RelativePath.Replace('/', Path.DirectorySeparatorChar), root);
			if (!pathValue.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
				throw new InvalidOperationException($"Asset path '{asset.RelativePath}' escapes the output directory.");
			if (_publishedAssets?.Contains(pathValue) == true)
				continue;
			if (File.Exists(pathValue) && File.ReadAllBytes(pathValue).AsSpan().SequenceEqual(asset.Content.Span)) {
				_publishedAssets?.Add(pathValue);
				continue;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(pathValue));
			var temporary = pathValue + "." + Guid.NewGuid().ToString("N") + ".tmp";
			try {
				File.WriteAllBytes(temporary, asset.Content.ToArray());
				File.Move(temporary, pathValue, overwrite: true);
				_publishedAssets?.Add(pathValue);
			} finally { if (File.Exists(temporary)) File.Delete(temporary); }
		}
	}

	private static void WriteOutputs(CmsOutput[] outputs, Action commit) {
		var staged = new List<CmsStagedOutput>();
		try {
			// Stage complete replacements and backups before publishing the first page.
			foreach (var output in outputs) {
				var temporary = Path.Combine(Path.GetDirectoryName(output.Destination), ".render-" + Guid.NewGuid().ToString("N"));
				var entry = new CmsStagedOutput(output.Destination, temporary + ".tmp", temporary + ".bak");
				staged.Add(entry);
				File.WriteAllText(entry.Temporary, output.Html);
				if (File.Exists(entry.Destination))
					File.Copy(entry.Destination, entry.Backup);
			}
			foreach (var entry in staged) {
				File.Move(entry.Temporary, entry.Destination, overwrite: true);
				entry.Published = true;
			}
			commit();
		} catch {
			foreach (var entry in staged.Where(entry => entry.Published)) {
				if (File.Exists(entry.Backup))
					File.Move(entry.Backup, entry.Destination, overwrite: true);
				else
					File.Delete(entry.Destination);
			}
			throw;
		} finally {
			foreach (var entry in staged) {
				// Temporary-file cleanup must not turn a committed output into a metadata rollback.
				Tools.Exceptions.ExecuteIgnoringException(() => File.Delete(entry.Temporary));
				Tools.Exceptions.ExecuteIgnoringException(() => File.Delete(entry.Backup));
			}
		}
	}

	private static bool PathsEqual(string left, string right) => string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
				OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

	private static void EnsureSupported(RenderType type) {
		if (type != RenderType.HTML)
			throw new NotSupportedException($"Rendering '{type}' is not supported; use HTML.");
	}

	#region Inner Types

	private sealed record CmsOutput(string Destination, string Html);

	private sealed class CmsRenderState(string renderPath, string[] listingRenderPaths, string libraryIndexPath, bool dirty) {
		public string RenderPath { get; } = renderPath;
		public string[] ListingRenderPaths { get; } = listingRenderPaths;
		public string LibraryIndexPath { get; } = libraryIndexPath;
		public bool Dirty { get; } = dirty;
		public List<string> NewOutputs { get; } = new();
	}

	private sealed class CmsStagedOutput(string destination, string temporary, string backup) {
		public string Destination { get; } = destination;
		public string Temporary { get; } = temporary;
		public string Backup { get; } = backup;
		public bool Published { get; set; }
	}

	#endregion
}
