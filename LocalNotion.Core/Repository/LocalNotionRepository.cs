// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json;
using Sphere10.Framework;
using Sphere10.Framework.Data;
using Sphere10.Framework.Web.VisualRenderer;
using File = System.IO.File;
using System.Linq;

namespace LocalNotion.Core;

// Make ThreadSafe
public class LocalNotionRepository : SyncDisposable, ILocalNotionRepository {
	public event EventHandlerEx<object> Loading;
	public event EventHandlerEx<object> Loaded;
	public event EventHandlerEx<object> Changing;
	public event EventHandlerEx<object> Changed;
	public event EventHandlerEx<object> Saving;
	public event EventHandlerEx<object> Saved;
	public event EventHandlerEx<object> Clearing;
	public event EventHandlerEx<object> Cleared;

	protected LocalNotionRegistry Registry;
	// The three parts of the repository, which exist once it is loaded.
	private ObjectRepository _objects;
	private GraphRepository _graphs;
	private ResourceRepository _resources;
	private readonly MulticastLogger _logger;
	private readonly string _registryPath;
	// The LASTSYNC file, read when a pull first asks for it and written after the registry.
	private LocalNotionSyncRecord _syncRecord;
	private bool _syncRecordChanged;
	private bool _disposed;

	public LocalNotionRepository(string registryFile, ILogger logger = null) {
		Guard.ArgumentNotNull(registryFile, nameof(registryFile));
		Guard.FileExists(registryFile);
		_logger = new MulticastLogger();
		if (logger != null)
			_logger.Add(logger);
		
		RequiresLoad = true;

		// These are set when loaded
		_registryPath = registryFile;
		Registry = null;
		_objects = null;
		_graphs = null;
		_resources = null;
		Paths = null;
	}

	public int Version {
		get {
			CheckLoaded();
			return Registry.Version;
		}
	}

	public ILogger Logger => _logger;

	public string[] DefaultThemes {
		get {
			CheckLoaded();
			return Registry.DefaultThemes;
		}
	}

	/// <inheritdoc />
	public ThemeHosting ThemeHosting {
		get {
			CheckLoaded();
			return Registry.ThemeHosting;
		}
	}

	public IPathResolver Paths { get; private set; }

	public string DefaultNotionApiKey {
		get {
			CheckLoaded();
			return Registry.NotionApiKey;
		}
	}

	/// <inheritdoc />
	public string DefaultNotionTokenV2 {
		get {
			CheckLoaded();
			return Registry.NotionTokenV2;
		}
	}

	public string CMSDatabaseID {
		get {
			CheckLoaded();
			return Registry.CMSDatabase;
		}
	}

	/// <inheritdoc />
	public UnregisteredCMS UnregisteredCMS {
		get {
			CheckLoaded();
			return Registry.UnregisteredCMS;
		}
	}

	//public string CMSDataSourceID {
	//	get {
	//		CheckLoaded();
	//		return Registry.CMSPrimaryDataSource;
	//	}
	//}

	/// <inheritdoc />
	public IObjectRepository Objects {
		get {
			CheckLoaded();
			return _objects;
		}
	}

	/// <inheritdoc />
	public IGraphRepository Graphs {
		get {
			CheckLoaded();
			return _graphs;
		}
	}

	/// <inheritdoc />
	public IResourceRepository Resources {
		get {
			CheckLoaded();
			return _resources;
		}
	}

	public IEnumerable<CMSItem> CMSItems {
		get {
			CheckLoaded();
			return Registry.CMSItemsBySlug.Values;
		}
	}

	public IEnumerable<LocalNotionRedirect> Redirects {
		get {
			CheckLoaded();
			return Registry.RedirectsByFrom.Values;
		}
	}

	public GitSettings GitSettings {
		get {
			CheckLoaded();
			return Registry.GitSettings ?? GitSettings.Default;
		}
	}

	public NGinxSettings NGinxSettings => Registry.NGinxSettings;

	public ApacheSettings ApacheSettings => Registry.ApacheSettings;

	public bool RequiresLoad { get; private set; }

	/// <summary>Whether the registry has changes that are not on disk. The parts of the repository set it when they change what the registry records.</summary>
	public bool RequiresSave { get; protected internal set; }

	/// <summary>True while the repository is cleared, when neither it nor its parts tell anyone of the changes.</summary>
	protected internal bool SuppressNotifications { get; set; }

	public static async Task<LocalNotionRepository> CreateNew(
		string repoPath,
		string notionApiKey = null,
		string cmsDatabaseID = null,
		string[] themes = null,
		LogLevel logLevel = LogLevel.Info,
		LocalNotionPathProfile pathProfile = null,
		GitSettings gitSettings = null,
		NGinxSettings nginxSettings = null,
		ApacheSettings apacheSettings = null,
		ILogger logger = null,
		ThemeHosting themeHosting = ThemeHosting.Cdn,
		string notionTokenV2 = null
	) {
		Guard.ArgumentNotNull(repoPath, nameof(repoPath));
		Guard.DirectoryExists(repoPath);
		Guard.Ensure(cmsDatabaseID is null || LocalNotionHelper.IsValidObjectID(cmsDatabaseID), "Invalid CMS Database ID");
		Guard.Argument(Enum.IsDefined(themeHosting), nameof(themeHosting), "Unknown theme hosting");
		if (cmsDatabaseID != null)
			cmsDatabaseID = LocalNotionHelper.SanitizeObjectID(cmsDatabaseID);

		// Backup theme
		if (themes == null || themes.Length == 0)
			themes = new [] { Constants.DefaultTheme};

		// The registry file is computed from the profile
		pathProfile ??= LocalNotionPathProfile.Default;
		RepositoryFileSystemPaths.Normalize(pathProfile);

		var registryFile = Path.GetFullPath(pathProfile.RegistryPathR, repoPath);
		Guard.FileNotExists(registryFile);

		// Remove dangling files
		await Remove(repoPath, logger);

		// create registry objects
		var registry = new LocalNotionRegistry {
			NotionApiKey = notionApiKey,
			NotionTokenV2 = string.IsNullOrWhiteSpace(notionTokenV2) ? null : notionTokenV2,
			CMSDatabase = cmsDatabaseID ,
			DefaultThemes = themes,
			ThemeHosting = themeHosting,
			Paths = pathProfile,
			LogLevel = logLevel,
			Resources = Array.Empty<LocalNotionResource>(),
			GitSettings = gitSettings,
			NGinxSettings = nginxSettings,
			ApacheSettings = apacheSettings,
		};
		
		// Create folders
		var pathResolver = new PathResolver(repoPath, pathProfile);

		// Registry folder
		var registryParentFolder = Tools.FileSystem.GetParentDirectoryPath(registryFile);
		if (!Directory.Exists(registryParentFolder)) {
			if (Path.GetFileName(registryParentFolder) == Constants.DefaultRegistryFolderName)
				Directory.CreateDirectory(registryParentFolder);
			else
				// LN only creates .localnotion folders. For use-cases involving a custom path profile that changes
				// this foldername, the user must manually create this folder. This i 
				throw new DirectoryNotFoundException(registryParentFolder);  
		} else {
			Guard.Ensure(Tools.FileSystem.IsDirectoryEmpty(registryParentFolder), "Registry was not empty");
		}
		
		// internal resource paths
		foreach (var internalResourceType in Enum.GetValues<InternalResourceType>()) {
			var internalResourceFolderPath = pathResolver.GetInternalResourceFolderPath(internalResourceType, FileSystemPathType.Absolute);	
			if (!Directory.Exists(internalResourceFolderPath))
				await Task.Run(() => Tools.FileSystem.CreateDirectory(internalResourceFolderPath));
		}

		// resource paths
		foreach (var resourceType in Enum.GetValues<LocalNotionResourceType>()) {
			var resourceTypeFolderPath = pathResolver.GetResourceTypeFolderPath(resourceType, FileSystemPathType.Absolute);	
			if (!Directory.Exists(resourceTypeFolderPath))
				await Task.Run(() => Tools.FileSystem.CreateDirectory(resourceTypeFolderPath));
		}

		// create registry
		Tools.Json.WriteToFile(registryFile, registry);

		var repo = cmsDatabaseID is not null ? new CMSLocalNotionRepository(registryFile, logger) : new LocalNotionRepository(registryFile, logger);
		await repo.LoadAsync();
		return repo;
	}

	public static async Task<bool> Remove(string repoPath, ILogger logger = null) {
		Guard.ArgumentNotNullOrEmpty(repoPath, nameof(repoPath));
		Guard.DirectoryExists(repoPath);
		logger ??= new NoOpLogger();
		var registryFilePath = Path.Join(repoPath, LocalNotionPathProfile.Default.RegistryPathR).ToUnixPath();
		var removedSomething = false;
		if (File.Exists(registryFilePath)) {
			await RemoveViaRegistry(registryFilePath, logger);
			removedSomething = true;
		}

		var registryParentFolder = Tools.FileSystem.GetParentDirectoryPath(registryFilePath);
		if (Directory.Exists(registryParentFolder) && registryParentFolder != repoPath) {
			await Task.Run(() => Tools.FileSystem.DeleteDirectory(registryParentFolder)); // this can happen if registry file is deleted but this folder was left
			removedSomething = true;
		}
		return removedSomething;
	}

	public static async Task RemoveViaRegistry(string registryPath, ILogger logger = null) {
		Guard.ArgumentNotNull(registryPath, nameof(registryPath));
		Guard.FileExists(registryPath);
		logger ??= new NoOpLogger();
		var registry = LocalNotionRegistry.Load(registryPath);
		RepositoryFileSystemPaths.Normalize(registry);
		var pathResolver = new PathResolver(Path.GetFullPath(registry.Paths.RepositoryPathR, Path.GetDirectoryName(registryPath)), registry.Paths);
		await RemoveInternal(pathResolver, logger);
		
		// Remove any dangling renders
		foreach(var render in registry.Resources.SelectMany(x => x.Renders.Values).Select(x=>x.LocalPath)) {
			var fullRenderPath = Path.Combine(pathResolver.GetRepositoryPath(FileSystemPathType.Absolute), render);
			if (File.Exists(fullRenderPath)) {
				logger.Info($"Removing {fullRenderPath}");
				try {
					await Task.Run(() => Tools.FileSystem.DeleteFile(fullRenderPath));
				} catch (Exception error) {
					logger.Exception(error);
				}
			}
		}
	}

	public static bool Exists(string repositoryFolder) {
		Guard.ArgumentNotNull(repositoryFolder, nameof(repositoryFolder));
		return Directory.Exists(repositoryFolder) &&  File.Exists(PathResolver.ResolveDefaultRegistryFilePath(repositoryFolder));
	}

	public static Task<LocalNotionRepository> Open(string repositoryFolder, ILogger logger = null) {
		Guard.ArgumentNotNull(repositoryFolder, nameof(repositoryFolder));
		if (!Directory.Exists(repositoryFolder))
			throw new DirectoryNotFoundException(repositoryFolder);
		return OpenRegistry(PathResolver.ResolveDefaultRegistryFilePath(repositoryFolder), logger);
	}
	
	public static async Task<LocalNotionRepository> OpenRegistry(string registryFile, ILogger logger = null) {
		Guard.ArgumentNotNull(registryFile, nameof(registryFile));
		if (!File.Exists(registryFile))
			throw new FileNotFoundException(registryFile);
		
		var repo = LocalNotionRegistry.IsForCms(registryFile) ? new CMSLocalNotionRepository(registryFile, logger) : new LocalNotionRepository(registryFile, logger);
		await repo.LoadAsync();
		return repo;
	}

	//public void IdentifyPrimaryDataSourceID(string dataSourceID) {
	//	if (string.IsNullOrWhiteSpace(Registry.CMSPrimaryDataSource)) {
	//		Registry.CMSPrimaryDataSource = dataSourceID;
	//		Logger.Info($"Identified CMS Datasource: {dataSourceID}");
	//		RequiresSave = true;
	//	} else if (dataSourceID == Registry.CMSPrimaryDataSource) {
	//		// no-op
	//	} else {
	//		throw new ApplicationException($"Primary datasource cannot be changed to {dataSourceID} as it is already set to {Registry.CMSPrimaryDataSource}.");
	//	}
	//}

	public async Task LoadAsync() {
		CheckNotLoaded();
		Guard.FileExists(_registryPath);
		NotifyLoading();

		// First check for unfinished transaction
		await SaveInternal_CompleteUnfinishedPhase(_registryPath);

		// load the registry
		Registry = await Task.Run(() => LocalNotionRegistry.Load(_registryPath));
		RepositoryFileSystemPaths.Normalize(Registry);

		// create path resolver
		Paths = new PathResolver(Path.GetFullPath(Registry.Paths.RepositoryPathR, Path.GetDirectoryName(_registryPath)), Registry.Paths);

		// LocalNotion keeps a complete theme tree for renderers that consume physical files.
		await RepositoryThemeDeployment.DeployMissing(
			Paths.GetInternalResourceFolderPath(InternalResourceType.Themes, FileSystemPathType.Absolute),
			Paths.GetRepositoryPath(FileSystemPathType.Absolute)
		);

		// Prepare repository logger
		_logger.Add(
			new ThreadIdLogger(new TimestampLogger(new RollingFileLogger(Path.Combine(Paths.GetInternalResourceFolderPath(InternalResourceType.Logs, FileSystemPathType.Absolute), Constants.DefaultLogFilename)))) {
				Options = Registry.LogLevel.ToLogOptions()
			}
		);
		SystemLog.RegisterLogger(_logger);

		// Open the Notion objects, their graphs and the resources that the registry records
		_objects = new ObjectRepository(this);
		_graphs = new GraphRepository(this);
		_resources = new ResourceRepository(this, Registry, _objects, _graphs);

		RequiresLoad = false;
		NotifyLoaded();

		// Remove clean due to race-condition caused by Website loading repo during a download but not registry update
		// await CleanAsync();
	
	}

	public async Task SaveAsync() {
		CheckLoaded();
		if (!RequiresSave)
			return;
		// 3-phased save approach ensures registry never corrupted if process abandoned mid-way
		// note: LoadAsync will complete mid-run saves
		var registryFile = Paths.GetRegistryFilePath(FileSystemPathType.Absolute);
		Guard.FileExists(registryFile);
		await SaveInternal_PersistPhase(registryFile);
		await SaveInternal_OverwritePhase(registryFile);
		await SaveInternal_CleanPhase(registryFile);

		// The registry is saved first, so LASTSYNC never records a pull whose results are not on disk.
		if (_syncRecordChanged) {
			await Task.Run(() => _syncRecord.Save(Paths.GetLastSyncFilePath(FileSystemPathType.Absolute)));
			_syncRecordChanged = false;
		}
	}

	public void UpdateGitSettings(bool? enabled = null, bool? push = null) {
		// Retain options the caller did not specify.
		CheckLoaded();
		var settings = GitSettings;
		var updatedEnabled = enabled ?? settings.Enabled;
		var updatedPush = push ?? settings.Push;
		if (settings.Enabled == updatedEnabled && settings.Push == updatedPush)
			return;

		// Use the repository's normal change notifications and save lifecycle.
		NotifyChanging();
		Registry.GitSettings = new GitSettings {
			Enabled = updatedEnabled,
			Push = updatedPush,
			AdditionalData = settings.AdditionalData
		};
		RequiresSave = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public void UpdateNotionApiKey(string apiKey) {
		// An unchanged key leaves the repository as it is.
		CheckLoaded();
		apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
		if (string.Equals(Registry.NotionApiKey.ToNullWhenWhitespace(), apiKey, StringComparison.Ordinal))
			return;

		// Use the repository's normal change notifications and save lifecycle.
		NotifyChanging();
		Registry.NotionApiKey = apiKey;
		RequiresSave = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public void UpdateNotionTokenV2(string tokenV2) {
		// An unchanged token leaves the repository as it is.
		CheckLoaded();
		tokenV2 = string.IsNullOrWhiteSpace(tokenV2) ? null : tokenV2.Trim();
		if (string.Equals(Registry.NotionTokenV2.ToNullWhenWhitespace(), tokenV2, StringComparison.Ordinal))
			return;

		// Use the repository's normal change notifications and save lifecycle.
		NotifyChanging();
		Registry.NotionTokenV2 = tokenV2;
		RequiresSave = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public void UpdateCMSDatabase(string databaseID) {
		// An unchanged setting leaves the repository as it is.
		CheckLoaded();
		if (databaseID != null)
			databaseID = LocalNotionHelper.SanitizeObjectID(databaseID);
		if (Registry.CMSDatabase == databaseID)
			return;

		// One repository publishes one website, so what was pulled from two CMS databases must not meet in it.
		var kept = Registry.UnregisteredCMS;
		if (databaseID != null) {
			Guard.Ensure(Registry.CMSDatabase is null, $"The repository already has the CMS database '{Registry.CMSDatabase}'.");
			Guard.Ensure(kept is null || kept.Database == databaseID || kept.Items.Length == 0 && !_resources.Contains(kept.Database),
				$"The repository keeps what was pulled from the CMS database '{kept?.Database}'.");
		}

		// The website goes with its registration, and comes back with it.
		NotifyChanging();
		Registry.UnregisteredCMS = databaseID is null ? new UnregisteredCMS { Database = Registry.CMSDatabase, Items = Registry.CMSItems } : null;
		Registry.CMSItems = databaseID != null && kept?.Database == databaseID ? kept.Items : [];
		Registry.CMSDatabase = databaseID;
		RequiresSave = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public CMSDatabaseRemoval RemoveCMSDatabase(string databaseID) {
		// A repository that publishes the database stops before its pages go.
		CheckLoaded();
		databaseID = LocalNotionHelper.SanitizeObjectID(databaseID);
		Guard.Ensure(databaseID == Registry.CMSDatabase || databaseID == Registry.UnregisteredCMS?.Database, $"The repository has no CMS database '{databaseID}'.");
		if (Registry.CMSDatabase == databaseID)
			UpdateCMSDatabase(null);

		// Remove the database, everything beneath it and the Notion objects they consist of.
		var resources = _resources.TryGet(databaseID, out var database)
			? _resources.Where(resource => _resources.GetAncestry(resource).Contains(database)).ToArray()
			: [];
		var objects = resources.SelectMany(_resources.GetObjectIDs).Distinct().ToArray();
		var named = _resources.FindNamedFiles(objects);
		foreach (var resource in resources)
			if (_resources.Contains(resource.ID))
				_resources.Delete(resource.ID, false);
		foreach (var objectID in objects)
			if (_objects.Contains(objectID))
				_objects.Delete(objectID);

		// A pulled file belongs to no page, so the files go that no other page names. Without any page nothing refers to what is left.
		var editables = _resources.OfType<LocalNotionEditableResource>().ToArray();
		var stillNamed = _resources.FindNamedFiles(editables.SelectMany(_resources.GetObjectIDs));
		var files = _resources.OfType<LocalNotionFile>().Where(file => editables.Length == 0 || named.Contains(file.ID) && !stillNamed.Contains(file.ID)).ToArray();
		foreach (var file in files)
			_resources.Delete(file.ID, false);
		if (editables.Length == 0 && Directory.Exists(Paths.GetInternalResourceFolderPath(InternalResourceType.Objects, FileSystemPathType.Absolute)))
			_objects.Clear();

		// Remove the website composed of them.
		var items = Registry.UnregisteredCMS.Items;
		foreach (var item in items)
			DeleteCMSRenders(item);
		var sitemap = Path.Combine(Paths.GetResourceTypeFolderPath(LocalNotionResourceType.CMS, FileSystemPathType.Absolute), Constants.SitemapFileName);
		if (File.Exists(sitemap))
			File.Delete(sitemap);
		Registry.UnregisteredCMS = null;
		if (SyncRecord.Databases.Remove(databaseID))
			_syncRecordChanged = true;
		RequiresSave = true;
		return new CMSDatabaseRemoval(resources.Union(files).ToArray(), items);
	}

	/// <inheritdoc />
	public void UpdateThemeHosting(ThemeHosting hosting) {
		// An unchanged setting leaves the repository as it is.
		CheckLoaded();
		if (!Enum.IsDefined(hosting))
			throw new ArgumentOutOfRangeException(nameof(hosting));
		if (Registry.ThemeHosting == hosting)
			return;

		// Use the repository's normal change notifications and save lifecycle.
		NotifyChanging();
		Registry.ThemeHosting = hosting;
		RequiresSave = true;
		NotifyChanged();
	}

	public async Task ClearAsync() {
		NotifyClearing();
		SuppressNotifications = true;
		try {
			await Task.Run(() => _objects.Clear());
			await Task.Run(() => _graphs.Clear());
			await Task.Run(() => _resources.Clear());
			// Nothing pulled is left, so the next pull of every database reads all of it.
			if (SyncRecord.Databases.Count > 0) {
				SyncRecord.Databases.Clear();
				_syncRecordChanged = true;
				RequiresSave = true;
			}
			if (RequiresSave)
				await SaveAsync();
		} finally {
			SuppressNotifications = false;
		}
		NotifyCleared();
	}

	public async Task CleanAsync() {
		// TODO: only cleans when ObjectID folders are used, need to 
		// - clean dangling renders

		// Fix any dangling/missing resources
		var resourceToRemove = new List<LocalNotionResource>();
		var filesToRemove = new List<string>();
		var foldersToRemove = new List<string>();

		// Scan through
		foreach (var resource in Registry.Resources) {
			if (Paths.UsesObjectIDSubFolders(resource.Type)) {
				var folder = Paths.GetResourceFolderPath(resource.Type, resource.ID, FileSystemPathType.Absolute);
				if (!Directory.Exists(folder)) {
					// registered resource but no folder exists for it
					resourceToRemove.Add(resource);
				} else if (Directory.GetFiles(folder).Length == 0) {
					// registered resource but folder is empty
					resourceToRemove.Add(resource);
					foldersToRemove.Add(folder);
				}
			}
		}

		// A repository that never stored a resource of a type may have no folder for it (Git keeps no empty folder, so a cloned
		// repository is of that kind). Such a type has nothing to scan.
		var resourceFolders = Enumerable.Empty<string>();
		foreach (var resourceType in Enum.GetValues<LocalNotionResourceType>()) {
			if (!Paths.UsesObjectIDSubFolders(resourceType))
				continue;
			var typeFolder = Paths.GetResourceTypeFolderPath(resourceType, FileSystemPathType.Absolute);
			if (Directory.Exists(typeFolder))
				resourceFolders = resourceFolders.Union(Tools.FileSystem.GetSubDirectories(typeFolder, FileSystemPathType.Absolute));
		}

		foreach (var resourceFolder in resourceFolders) {
			var resourceID = Path.GetFileName(resourceFolder);
			// resource folder exists but is not registered
			if (!_resources.Contains(resourceID))
				foldersToRemove.Add(resourceFolder);
		}

		foreach (var resource in resourceToRemove) {
			RequiresSave = true;
			Registry.Remove(resource);
		}

		foreach (var file in filesToRemove) {
			await Task.Run(() => Tools.FileSystem.DeleteFile(file));
		}

		foreach (var folder in foldersToRemove) {
			await Task.Run(() => Tools.FileSystem.DeleteDirectory(folder));
		}

		// A repository from before files were shared gets the content hash and the users of every file. The lookups still hold what was removed above.
		_resources.FlushCaches();
		_resources.HashStoredFiles();
		_resources.RebuildFileReferences();

		// This can happen when resources are fixed
		if (RequiresSave)
			await SaveAsync();
		_resources.FlushCaches();
	}

	#region Redirects

	public bool AddRedirect(string from, string to, RedirectType type = RedirectType.Hard, string resourceID = null) {
		CheckLoaded();
		from = NormalizeAddress(from);
		to = NormalizeAddress(to);
		// The home page and live addresses are never redirected, nor is an address to itself.
		if (from.Length == 0 || to.Length == 0 || from == to || IsLiveAddress(from))
			return false;

		// The target is an address in use, so a redirect away from it (an earlier move back) no longer applies.
		var redirects = Registry.RedirectsByFrom;
		redirects.Remove(to);

		// Earlier addresses that led here now lead straight to the new address and keep their dates.
		foreach (var earlier in redirects.Values.Where(redirect => redirect.To == from))
			earlier.To = to;
		if (redirects.TryGetValue(from, out var existing)) {
			existing.To = to;
			existing.Type = type;
			existing.ResourceID = resourceID ?? existing.ResourceID;
		} else
			redirects.Add(from, new LocalNotionRedirect { From = from, To = to, Type = type, ResourceID = resourceID, CreatedOn = DateTime.UtcNow.Date });
		RequiresSave = true;
		Logger.Info($"Redirecting '/{from}' to '/{to}'");
		return true;
	}

	public bool RemoveRedirect(string from) {
		CheckLoaded();
		if (!Registry.RedirectsByFrom.Remove(NormalizeAddress(from)))
			return false;
		RequiresSave = true;
		return true;
	}

	#endregion

	#region Database syncs

	/// <inheritdoc />
	public DateTime? GetDatabaseSyncTime(string databaseID) {
		CheckLoaded();
		return SyncRecord.Databases.TryGetValue(LocalNotionHelper.SanitizeObjectID(databaseID), out var startedOn) ? startedOn : null;
	}

	/// <inheritdoc />
	public void RecordDatabaseSync(string databaseID, DateTime startedOn) {
		CheckLoaded();
		SyncRecord.Databases[LocalNotionHelper.SanitizeObjectID(databaseID)] = startedOn.ToUniversalTime();
		_syncRecordChanged = true;
		RequiresSave = true;
	}

	/// <inheritdoc />
	public long? GetObjectVersion(string objectID) {
		CheckLoaded();
		return SyncRecord.Versions.TryGetValue(LocalNotionHelper.SanitizeObjectID(objectID), out var version) ? version : null;
	}

	/// <inheritdoc />
	public void RecordObjectVersions(IEnumerable<KeyValuePair<string, long>> versions) {
		// A pull that tells nothing new leaves the file as it is.
		CheckLoaded();
		Guard.ArgumentNotNull(versions, nameof(versions));
		var recorded = SyncRecord.Versions;
		foreach (var (objectID, version) in versions) {
			var id = LocalNotionHelper.SanitizeObjectID(objectID);
			if (recorded.TryGetValue(id, out var existing) && existing == version)
				continue;
			recorded[id] = version;
			_syncRecordChanged = true;
			RequiresSave = true;
		}
	}

	/// <summary>
	/// The LASTSYNC file. A repository without one, or with one that cannot be read, has never been synced, and gets an empty file.
	/// </summary>
	private LocalNotionSyncRecord SyncRecord {
		get {
			if (_syncRecord is not null)
				return _syncRecord;
			var file = Paths.GetLastSyncFilePath(FileSystemPathType.Absolute);
			if (File.Exists(file)) {
				try {
					return _syncRecord = LocalNotionSyncRecord.Load(file);
				} catch (JsonException error) {
					Logger.Warning($"The LASTSYNC file could not be read, so every database is pulled in full: {error.Message}");
				}
			}
			_syncRecord = new LocalNotionSyncRecord();
			_syncRecord.Save(file);
			return _syncRecord;
		}
	}

	#endregion

	/// <summary>
	/// Marks the repository as changing and runs its handling of a resource that is about to be added, before the resources raise their event. False while
	/// notifications are suppressed, and the resources then raise no event either.
	/// </summary>
	internal bool NotifyResourceAdding(string resourceID) {
		if (SuppressNotifications)
			return false;
		NotifyChanging();
		OnResourceAdding(resourceID);
		return true;
	}

	/// <summary>Marks the repository as changed and runs its handling of an added resource. False while notifications are suppressed.</summary>
	internal bool NotifyResourceAdded(LocalNotionResource resource) {
		if (SuppressNotifications)
			return false;
		NotifyChanged();
		OnResourceAdded(resource);
		return true;
	}

	/// <summary>Marks the repository as changing and runs its handling of a resource that is about to change. False while notifications are suppressed.</summary>
	internal bool NotifyResourceUpdating(string resourceID) {
		if (SuppressNotifications)
			return false;
		NotifyChanging();
		OnResourceUpdating(resourceID);
		return true;
	}

	/// <summary>Marks the repository as changed and runs its handling of a changed resource. False while notifications are suppressed.</summary>
	internal bool NotifyResourceUpdated(LocalNotionResource resource) {
		if (SuppressNotifications)
			return false;
		NotifyChanged();
		OnResourceUpdated(resource);
		return true;
	}

	/// <summary>Marks the repository as changing and runs its handling of a resource that is about to be removed. False while notifications are suppressed.</summary>
	internal bool NotifyResourceRemoving(string resourceID) {
		if (SuppressNotifications)
			return false;
		NotifyChanging();
		OnResourceRemoving(resourceID);
		return true;
	}

	/// <summary>Marks the repository as changed and runs its handling of a removed resource. False while notifications are suppressed.</summary>
	internal bool NotifyResourceRemoved(LocalNotionResource resource) {
		if (SuppressNotifications)
			return false;
		NotifyChanged();
		OnResourceRemoved(resource);
		return true;
	}

	protected override void DisposeInternal() {
		if (_disposed)
			return;
		_disposed = true;
		_resources?.Dispose();
		Registry = null;
		_objects?.Dispose();
		_graphs?.Dispose();
	}

	protected async Task SaveInternal_PersistPhase(string registryFile) {
		RepositoryFileSystemPaths.Normalize(Registry);
		var dbO = Registry.Resources.FirstOrDefault(x => x is LocalNotionDatabase);
		if (dbO is not null) { 
			var xxx = Tools.Json.WriteToString(dbO);
		}
		var persistFile = registryFile + ".persist";
		await Task.Run(() => Tools.Json.WriteToFile(persistFile, Registry));
		var commitFile = registryFile + ".commit";
		Tools.FileSystem.RenameFile(persistFile, commitFile);
	}

	protected async Task SaveInternal_OverwritePhase(string registryFile) {
		var commitFile = registryFile + ".commit";
		Guard.FileExists(commitFile);
		await Tools.FileSystem.CopyFileAsync(commitFile, registryFile, true);
		RequiresSave = false;
	}

	protected async Task SaveInternal_CleanPhase(string registryFile) {
		var persistFile = registryFile + ".persist";
		var commitFile = registryFile + ".commit";
		if (File.Exists(persistFile))
			await Task.Run(() => Tools.FileSystem.DeleteFile(persistFile));

		if (File.Exists(commitFile))
			await Task.Run(() => Tools.FileSystem.DeleteFile(commitFile));
	}

	protected async Task SaveInternal_CompleteUnfinishedPhase(string registryFile) {
		var commitFile = registryFile + ".commit";
		if (File.Exists(commitFile)) {
			await SaveInternal_OverwritePhase(registryFile);
		}
		await SaveInternal_CleanPhase(registryFile);
	}

	protected static async Task RemoveInternal(IPathResolver pathResolver, ILogger logger = null) {
		logger ??= new NoOpLogger();

		var registryFile = pathResolver.GetRegistryFilePath(FileSystemPathType.Absolute);
		
		// Cleanup parent folder
		var registryParentFolder = Tools.FileSystem.GetParentDirectoryPath(registryFile);
		if (Directory.Exists(registryParentFolder) && !Tools.FileSystem.IsDirectoryEmpty(registryParentFolder)) {
			logger.Info($"Removing {registryParentFolder}");
			await Task.Run(() => Tools.FileSystem.DeleteDirectory(registryParentFolder));
		}
		
		// Remove resource paths if exists
		var repoPath = Tools.FileSystem.GetCaseCorrectDirectoryPath(pathResolver.GetRepositoryPath(FileSystemPathType.Absolute));
		foreach(var resourceType in Enum.GetValues<LocalNotionResourceType>()) {
			var resourceTypePath = pathResolver.GetResourceTypeFolderPath(resourceType, FileSystemPathType.Absolute);
			if (Directory.Exists(resourceTypePath) && Tools.FileSystem.GetCaseCorrectDirectoryPath(resourceTypePath) != repoPath ) {
				logger.Info($"Removing {resourceTypePath}");
				await Task.Run(() => Tools.FileSystem.DeleteDirectory(resourceTypePath));
			}
		}

		// Remove internal resource paths if exists
		foreach(var internalResourceType in Enum.GetValues<InternalResourceType>()) {
			var resourceTypePath = pathResolver.GetInternalResourceFolderPath(internalResourceType, FileSystemPathType.Absolute);
			if (Directory.Exists(resourceTypePath) && !Tools.FileSystem.IsDirectoryEmpty(resourceTypePath)) {
				logger.Info($"Removing {resourceTypePath}");
				await Task.Run(() => Tools.FileSystem.DeleteDirectory(resourceTypePath));
			}
		}
	}

	/// <summary>Whether a request for <paramref name="address"/> is answered by content, which a redirect must never replace.</summary>
	protected virtual bool IsLiveAddress(string address) => _resources.TryFindRenderBySlug(address, out _);

	/// <summary>Deletes the files of a website page.</summary>
	protected void DeleteCMSRenders(CMSItem cmsItem) {
		// An article listing has several, and a library has its index file as well.
		foreach (var path in cmsItem.OutputPaths) {
			var renderFile = Path.GetFullPath(path, Paths.GetRepositoryPath(FileSystemPathType.Absolute));
			if (File.Exists(renderFile)) {
				Logger.Info($"Deleting CMS render '{renderFile}'");
				Tools.FileSystem.DeleteFile(renderFile);
			}
		}
	}

	protected static string NormalizeAddress(string address) => Tools.Url.StripAnchorTag(address ?? string.Empty).Trim('/');

	protected virtual void OnLoading() {
	}

	protected virtual void OnLoaded() {
	}

	protected virtual void OnChanging() {
	}

	protected virtual void OnChanged() {
	}

	protected virtual void OnSaving() {
	}

	protected virtual void OnSaved() {
	}

	protected virtual void OnClearing() {
	}

	protected virtual void OnCleared() {
	}

	protected virtual void OnResourceAdding(string resourceID) {
	}
	
	protected virtual void OnResourceAdded(LocalNotionResource resource) {
		Logger.Info($"Added resource '{resource.Title}' ({resource.ID})");
	}

	protected virtual void OnResourceUpdating(string resourceID) {
	}
	
	protected virtual void OnResourceUpdated(LocalNotionResource resource) {
		Logger.Info($"Updated resource '{resource.Title}' ({resource.ID})");
	}

	protected virtual void OnResourceRemoving(string resourceID) {
	}
	
	protected virtual void OnResourceRemoved(LocalNotionResource resource) {
		Logger.Info($"Removed resource '{resource.Title}' ({resource.ID})");
	}

	protected void NotifyLoading() {
		if (SuppressNotifications)
			return;

		OnLoading();
		Loading?.Invoke(this);
	}

	protected void NotifyLoaded() {
		if (SuppressNotifications)
			return;

		OnLoaded();
		Loaded?.Invoke(this);
	}

	protected void NotifyChanging() {
		if (SuppressNotifications)
			return;

		OnChanging();
		Changing?.Invoke(this);
	}

	protected void NotifyChanged() {
		if (SuppressNotifications)
			return;

		OnChanged();
		Changed?.Invoke(this);
	}

	protected void NotifySaving() { 
		if (SuppressNotifications)
			return;

		OnSaving();
		Saving?.Invoke(this);
	}

	protected void NotifySaved() {
		if (SuppressNotifications)
			return;
		OnSaved();
		Saved?.Invoke(this);
	}

	protected void NotifyClearing() { 
		if (SuppressNotifications)
			return;
		
		NotifyChanging();
		OnClearing();
		Clearing?.Invoke(this);
	}

	protected void NotifyCleared() {
		if (SuppressNotifications)
			return;
		NotifyChanged();
		OnCleared();
		Cleared?.Invoke(this);
	}

	protected void CheckNotLoaded() {
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (!RequiresLoad)
			throw new InvalidOperationException($"{nameof(LocalNotionRepository)} was loaded");
	}

	/// <summary>Fails for a repository that was disposed or not loaded yet. The parts of the repository check it before they work.</summary>
	protected internal void CheckLoaded() {
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (RequiresLoad)
			throw new InvalidOperationException($"{nameof(LocalNotionRepository)} was not loaded");
	}

}
