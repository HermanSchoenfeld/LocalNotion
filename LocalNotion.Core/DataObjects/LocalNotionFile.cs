// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Text;
using Newtonsoft.Json;
using Sphere10.Framework;

namespace LocalNotion.Core;

public class LocalNotionFile : LocalNotionResource {

	public override LocalNotionResourceType Type => LocalNotionResourceType.File;

	[JsonProperty("mimetype")]
	public string MimeType { get; set; }

	/// <summary>
	/// The SHA-256 hash of the file's bytes in hexadecimal. Two files with the same hash hold the same content. Null for a file that was stored before
	/// files were compared by content, until the repository hashes it.
	/// </summary>
	[JsonProperty("content_hash", NullValueHandling = NullValueHandling.Ignore)]
	public string ContentHash { get; set; }

	/// <summary>
	/// The uploads whose content the file holds, each by the identifier that its address gives it. Uploads with the same content share one file. The upload
	/// that named the file is the only one until others join it.
	/// </summary>
	[JsonProperty("sources")]
	public string[] Sources { get => field ?? [ID]; set; }

	/// <summary>The pages and databases that use the file. Empty for a file that was stored before its users were recorded.</summary>
	[JsonProperty("references")]
	public string[] References { get => field ?? []; set; }

	/// <summary>How many pages and databases use the file. It is deleted when the last one releases it.</summary>
	[JsonProperty("reference_count")]
	public int ReferenceCount => References.Length;

	/// <summary>Keeps the sources out of the registry while the file's own upload is the only one.</summary>
	public bool ShouldSerializeSources() => Sources.Length != 1 || Sources[0] != ID;

	/// <summary>Keeps the references out of the registry while none is recorded.</summary>
	public bool ShouldSerializeReferences() => References.Length > 0;

	/// <summary>Keeps the count out of the registry while no reference is recorded, since the file's users are unknown then.</summary>
	public bool ShouldSerializeReferenceCount() => References.Length > 0;

	/// <summary>The hash that two files share exactly when their bytes are equal.</summary>
	public static string CalculateContentHash(string filePath) {
		// The file is read in blocks, so its size does not matter.
		using var stream = File.OpenRead(filePath);
		return Hashers.Hash(CHF.SHA2_256, stream).ToHexString(true);
	}

	/// <summary>
	/// The ID of a file that its upload cannot name, because a file that other uploads share has that name. It follows from the upload and the content.
	/// </summary>
	public static string CalculateID(string sourceID, string contentHash)
		=> LocalNotionHelper.ObjectGuidToId(new Guid(Hashers.Hash(CHF.Blake2b_128, Encoding.ASCII.GetBytes(sourceID + contentHash))));

	public static bool TryParse(string resourceID, string filename, string parentResourceID, string mimeType, out LocalNotionFile localNotionFile) {
		localNotionFile = new() {
			ID = resourceID,
			LastSyncedOn = DateTime.UtcNow,
			MimeType = mimeType ?? (Tools.FileSystem.TryGetMimeType(filename, out var mt) ? mt : "application/octet-stream"),
			Title = filename,
			ParentResourceID = parentResourceID
		};
		return true;
	}

	public static LocalNotionFile Parse(string resourceID, string filename, string parentResourceID, string mimeType) 
		=> TryParse(resourceID, filename, parentResourceID, mimeType, out var LocalNotionFile) ? LocalNotionFile : throw new FormatException($"Unable to parse {nameof(LocalNotionFile)}");
}
