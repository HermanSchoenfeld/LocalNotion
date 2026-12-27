// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core;

/// <summary>
/// A Local Notion repository: what was pulled from Notion, what was rendered from it, and the settings of both, in one folder. Its content is reached
/// through three repositories, <see cref="Objects"/>, <see cref="Graphs"/> and <see cref="Resources"/>, and this interface holds what concerns the
/// repository as a whole: its settings, its CMS database and website pages, its redirects, and loading, saving, clearing and cleaning.
/// </summary>
public interface ILocalNotionRepository : IDisposable, IAsyncDisposable {

	event EventHandlerEx<object> Changing;
	event EventHandlerEx<object> Changed;
	event EventHandlerEx<object> Loading;
	event EventHandlerEx<object> Loaded;
	event EventHandlerEx<object> Saving;
	event EventHandlerEx<object> Saved;
	event EventHandlerEx<object> Clearing;
	event EventHandlerEx<object> Cleared;

	int Version { get; }

	public ILogger Logger { get; }

	string[] DefaultThemes { get; }

	/// <summary>Where online pages load their theme files from.</summary>
	ThemeHosting ThemeHosting { get; }

	public IPathResolver Paths { get; }

	string DefaultNotionApiKey { get; }

	/// <summary>The <c>token_v2</c> cookie that a pull reads Notion's private API with, or null when the repository has none.</summary>
	string DefaultNotionTokenV2 { get; }

	/// <summary>The CMS database that the repository publishes as a website, or null when it publishes none.</summary>
	string CMSDatabaseID { get; }

	/// <summary>What the repository keeps of a CMS database that is not registered any more, or null.</summary>
	UnregisteredCMS UnregisteredCMS { get; }

	//string CMSDataSourceID { get; }

	/// <summary>The Notion objects that were pulled, by identifier.</summary>
	IObjectRepository Objects { get; }

	/// <summary>The object graphs of the pulled pages and databases, by the identifier of the page or database.</summary>
	IGraphRepository Graphs { get; }

	/// <summary>The pages, databases, workspaces and files of the repository, with their rendered files. A change of them raises its events.</summary>
	IResourceRepository Resources { get; }

	IEnumerable<CMSItem> CMSItems { get; }

	IEnumerable<LocalNotionRedirect> Redirects { get; }

	GitSettings GitSettings { get; }

	NGinxSettings NGinxSettings { get; }

	ApacheSettings ApacheSettings { get; }

	bool RequiresLoad { get; }

	bool RequiresSave { get; }

	Task LoadAsync();

	Task SaveAsync();

	void UpdateGitSettings(bool? enabled = null, bool? push = null);

	/// <summary>
	/// Keeps the API key that pulls read Notion with in the registry, or forgets it when <paramref name="apiKey"/> is null or blank. The
	/// command line keeps keys in the user's secrets and calls this only to forget one that it moved there.
	/// </summary>
	/// <param name="apiKey">The API key of a Notion integration.</param>
	void UpdateNotionApiKey(string apiKey);

	/// <summary>Keeps the <c>token_v2</c> cookie that pulls read Notion's private API with, or forgets it when <paramref name="tokenV2"/> is null or blank.</summary>
	/// <param name="tokenV2">The cookie of a signed-in Notion user. It grants that user's whole account.</param>
	void UpdateNotionTokenV2(string tokenV2);

	/// <summary>
	/// Registers the CMS database that the repository publishes, or unregisters it when <paramref name="databaseID"/> is null. What was pulled stays, so
	/// registering the same database again restores its website. A repository opened before keeps its kind until it is opened again.
	/// </summary>
	/// <exception cref="InvalidOperationException">The repository has another CMS database or keeps what was pulled from one.</exception>
	void UpdateCMSDatabase(string databaseID);

	/// <summary>
	/// Removes what was pulled from the registered or unregistered CMS database and the website composed of it, and forgets the database. Objects, renders
	/// and the files that no other page names are deleted from the repository, and nothing changes in Notion.
	/// </summary>
	/// <exception cref="InvalidOperationException">The database is neither.</exception>
	CMSDatabaseRemoval RemoveCMSDatabase(string databaseID);

	/// <summary>Changes where the pages rendered from now on load their theme files from. Other pages keep their addresses until they are rendered again.</summary>
	void UpdateThemeHosting(ThemeHosting hosting);

	Task ClearAsync();

	Task CleanAsync();

	//void IdentifyPrimaryDataSourceID(string dataSourceID);

	/// <summary>
	/// Keeps <paramref name="from"/> as a redirect to <paramref name="to"/>. Earlier addresses that led to
	/// <paramref name="from"/> are retargeted to <paramref name="to"/>, and a redirect from <paramref name="to"/> is dropped.
	/// </summary>
	/// <returns>False when nothing is recorded: either address is empty, they are equal, or <paramref name="from"/> is live.</returns>
	bool AddRedirect(string from, string to, RedirectType type = RedirectType.Hard, string resourceID = null);

	/// <summary>Removes the redirect from <paramref name="from"/>, if one exists.</summary>
	bool RemoveRedirect(string from);

	/// <summary>When the last complete pull of the database started, in UTC, or null when none was recorded.</summary>
	DateTime? GetDatabaseSyncTime(string databaseID);

	/// <summary>
	/// Records that a pull of the database which started at <paramref name="startedOn"/> completed, whether or not anything changed. Only a pull of the
	/// database records it, never a pull of a single page.
	/// </summary>
	void RecordDatabaseSync(string databaseID, DateTime startedOn);

	/// <summary>
	/// The version of a page, database or data source in Notion that the repository's copy is current as of, or null when none was recorded.
	/// Only Notion's private API tells versions.
	/// </summary>
	long? GetObjectVersion(string objectID);

	/// <summary>
	/// Records the versions in Notion that the repository's copies are current as of, by object ID. They are kept with the times of the
	/// database syncs, outside the registry.
	/// </summary>
	void RecordObjectVersions(IEnumerable<KeyValuePair<string, long>> versions);

	public static bool IsValidObjectID(string objectID) => LocalNotionHelper.TryCovertObjectIdToGuid(objectID, out _);
}
