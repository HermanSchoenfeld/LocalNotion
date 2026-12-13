// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LocalNotion.Core;

/// <summary>
/// The LASTSYNC file of a repository, beside the registry and ignored by git. A repository without the file has never been synced, so its next fast
/// pull reads everything.
/// </summary>
public class LocalNotionSyncRecord {
	private IDictionary<string, DateTime> _databases = new Dictionary<string, DateTime>(StringComparer.Ordinal);
	private IDictionary<string, long> _versions = new Dictionary<string, long>(StringComparer.Ordinal);

	/// <summary>
	/// When the last complete pull of each database started, in UTC, by database ID. A fast pull reads from Notion only what changed after it.
	/// </summary>
	[JsonProperty("databases")]
	public IDictionary<string, DateTime> Databases {
		get => _databases;
		set => _databases = new Dictionary<string, DateTime>(value ?? new Dictionary<string, DateTime>(), StringComparer.Ordinal);
	}

	/// <summary>
	/// The version of each page, database and data source in Notion that the repository's copy is current as of, by object ID. Only Notion's
	/// private API tells versions, so a repository that is pulled without it records none. A fast pull compares them with Notion's.
	/// </summary>
	[JsonProperty("versions", DefaultValueHandling = DefaultValueHandling.Ignore)]
	public IDictionary<string, long> Versions {
		get => _versions;
		set => _versions = new Dictionary<string, long>(value ?? new Dictionary<string, long>(), StringComparer.Ordinal);
	}

	/// <summary>Whether the versions are written, which they are once there is one.</summary>
	public bool ShouldSerializeVersions() => _versions.Count > 0;

	[JsonExtensionData]
	public IDictionary<string, JToken> AdditionalData { get; set; }

	public static LocalNotionSyncRecord Load(string file) {
		Guard.ArgumentNotNull(file, nameof(file));
		var record = JsonConvert.DeserializeObject<LocalNotionSyncRecord>(File.ReadAllText(file));
		if (record is null)
			throw new JsonSerializationException("The LASTSYNC file must contain a JSON object.");
		return record;
	}

	public void Save(string file) {
		Guard.ArgumentNotNull(file, nameof(file));
		Tools.Json.WriteToFile(file, this);
	}
}
