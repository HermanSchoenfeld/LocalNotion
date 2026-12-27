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

public abstract class LocalNotionRepositoryDecorator : ILocalNotionRepository {

	public event EventHandlerEx<object> Loading { add => InternalRepository.Loading += value; remove => InternalRepository.Loading -= value; }
	public event EventHandlerEx<object> Loaded { add => InternalRepository.Loaded += value; remove => InternalRepository.Loaded -= value; }
	public event EventHandlerEx<object> Changing { add => InternalRepository.Changing += value; remove => InternalRepository.Changing -= value; }
	public event EventHandlerEx<object> Changed { add => InternalRepository.Changed += value; remove => InternalRepository.Changed -= value; }
	public event EventHandlerEx<object> Saving { add => InternalRepository.Saving += value; remove => InternalRepository.Saving -= value; }
	public event EventHandlerEx<object> Saved { add => InternalRepository.Saved += value; remove => InternalRepository.Saved -= value; }
	public event EventHandlerEx<object> Clearing { add => InternalRepository.Clearing += value; remove => InternalRepository.Clearing -= value; }
	public event EventHandlerEx<object> Cleared { add => InternalRepository.Cleared += value; remove => InternalRepository.Cleared -= value; }

	protected LocalNotionRepositoryDecorator(ILocalNotionRepository internalRepository) {
		InternalRepository = internalRepository;
	}

	protected ILocalNotionRepository InternalRepository { get; }

	public virtual int Version => InternalRepository.Version;

	public virtual ILogger Logger => InternalRepository.Logger;

	public virtual string[] DefaultThemes => InternalRepository.DefaultThemes;

	/// <inheritdoc />
	public virtual ThemeHosting ThemeHosting => InternalRepository.ThemeHosting;

	public virtual IPathResolver Paths => InternalRepository.Paths;

	public virtual string DefaultNotionApiKey => InternalRepository.DefaultNotionApiKey;

	public virtual string DefaultNotionTokenV2 => InternalRepository.DefaultNotionTokenV2;

	public string CMSDatabaseID => InternalRepository.CMSDatabaseID;

	/// <inheritdoc />
	public virtual UnregisteredCMS UnregisteredCMS => InternalRepository.UnregisteredCMS;

	//public string CMSDataSourceID => InternalRepository.CMSDataSourceID;

	/// <inheritdoc />
	public virtual IObjectRepository Objects => InternalRepository.Objects;

	/// <inheritdoc />
	public virtual IGraphRepository Graphs => InternalRepository.Graphs;

	/// <inheritdoc />
	public virtual IResourceRepository Resources => InternalRepository.Resources;

	public virtual IEnumerable<CMSItem> CMSItems => InternalRepository.CMSItems;

	public virtual IEnumerable<LocalNotionRedirect> Redirects => InternalRepository.Redirects;

	public virtual GitSettings GitSettings => InternalRepository.GitSettings;

	public virtual NGinxSettings NGinxSettings => InternalRepository.NGinxSettings;

	public virtual ApacheSettings ApacheSettings => InternalRepository.ApacheSettings;

	public virtual bool RequiresLoad => InternalRepository.RequiresLoad;

	public virtual bool RequiresSave => InternalRepository.RequiresSave;

	//public virtual void IdentifyPrimaryDataSourceID(string dataSourceID)  =>	InternalRepository.IdentifyPrimaryDataSourceID(dataSourceID);

	public virtual Task LoadAsync() => InternalRepository.LoadAsync();

	public virtual Task SaveAsync() => InternalRepository.SaveAsync();

	public virtual void UpdateGitSettings(bool? enabled = null, bool? push = null) => InternalRepository.UpdateGitSettings(enabled, push);

	/// <inheritdoc />
	public virtual void UpdateNotionApiKey(string apiKey) => InternalRepository.UpdateNotionApiKey(apiKey);

	/// <inheritdoc />
	public virtual void UpdateNotionTokenV2(string tokenV2) => InternalRepository.UpdateNotionTokenV2(tokenV2);

	/// <inheritdoc />
	public virtual void UpdateCMSDatabase(string databaseID) => InternalRepository.UpdateCMSDatabase(databaseID);

	/// <inheritdoc />
	public virtual CMSDatabaseRemoval RemoveCMSDatabase(string databaseID) => InternalRepository.RemoveCMSDatabase(databaseID);

	/// <inheritdoc />
	public virtual void UpdateThemeHosting(ThemeHosting hosting) => InternalRepository.UpdateThemeHosting(hosting);

	public virtual Task ClearAsync() => InternalRepository.ClearAsync();

	public virtual Task CleanAsync() => InternalRepository.CleanAsync();

	public virtual bool AddRedirect(string from, string to, RedirectType type = RedirectType.Hard, string resourceID = null) => InternalRepository.AddRedirect(from, to, type, resourceID);

	public virtual bool RemoveRedirect(string from) => InternalRepository.RemoveRedirect(from);

	public virtual DateTime? GetDatabaseSyncTime(string databaseID) => InternalRepository.GetDatabaseSyncTime(databaseID);

	public virtual void RecordDatabaseSync(string databaseID, DateTime startedOn) => InternalRepository.RecordDatabaseSync(databaseID, startedOn);

	public virtual long? GetObjectVersion(string objectID) => InternalRepository.GetObjectVersion(objectID);

	public virtual void RecordObjectVersions(IEnumerable<KeyValuePair<string, long>> versions) => InternalRepository.RecordObjectVersions(versions);

	public virtual void Dispose() => InternalRepository.Dispose();

	public virtual ValueTask DisposeAsync() => InternalRepository.DisposeAsync();

}
