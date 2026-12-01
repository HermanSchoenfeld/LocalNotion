// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace LocalNotion.Core;

public class CMSItem {
	
	[JsonProperty("slug", Required = Required.Always)]
	public string Slug { get; set; } 

	[JsonProperty("auth")]
	public string Auth { get; set; } 

	[JsonProperty("type", NullValueHandling = NullValueHandling.Ignore)]
	[JsonConverter(typeof(StringEnumConverter))]
	public CMSItemType ItemType { get; set; }

	[JsonProperty("dirty")]
	public bool Dirty { get; set; }

	[JsonIgnore]
	public bool IsEmpty => Parts.Length == 0;

	[JsonProperty("title", NullValueHandling = NullValueHandling.Ignore)]
	public string Title  { get; set; }

	[JsonProperty("description", NullValueHandling = NullValueHandling.Ignore)]
	public string Description { get; set; }
	
	[JsonProperty("keywords", NullValueHandling = NullValueHandling.Ignore)]
	public string[] Keywords { get; set; }
	
	[JsonProperty("image", NullValueHandling = NullValueHandling.Ignore)]
	public string Image { get; set; }

	[JsonProperty("author", NullValueHandling = NullValueHandling.Ignore)]
	public string Author { get; set; }

	[JsonProperty("header", NullValueHandling = NullValueHandling.Ignore)]
	public string HeaderID { get; set; }

	[JsonProperty("menu", NullValueHandling = NullValueHandling.Ignore)]
	public string MenuID { get; set; }

	[JsonProperty("parts", NullValueHandling = NullValueHandling.Ignore)]
	public string[] Parts { get; set; } = Array.Empty<string>();

	[JsonProperty("footer", NullValueHandling = NullValueHandling.Ignore)]
	public string FooterID { get; set; }

	[JsonProperty("internal", NullValueHandling = NullValueHandling.Ignore)]
	public string InternalID { get; set; }

	[JsonProperty("render_path", NullValueHandling = NullValueHandling.Ignore)]
	public string RenderPath { get; set; } = null;

	/// <summary>All generated article listing pages, with the primary render first. Empty for legacy and non-listing items.</summary>
	[JsonProperty("listing_render_paths")]
	public string[] ListingRenderPaths { get; set; } = Array.Empty<string>();

	/// <summary>The file that holds the whole hierarchy of a library, which its pages load. Only the item of the library itself has one.</summary>
	[JsonProperty("library_index_path", NullValueHandling = NullValueHandling.Ignore)]
	public string LibraryIndexPath { get; set; } = null;

	/// <summary>Whether this item lists the pages beneath it, in as many files as its listing needs.</summary>
	[JsonIgnore]
	public bool IsListing => ItemType is CMSItemType.CategoryPage or CMSItemType.LibraryPage;

	/// <summary>Every file that rendering this item writes.</summary>
	[JsonIgnore]
	public IEnumerable<string> OutputPaths
		=> (ListingRenderPaths ?? []).Append(RenderPath).Append(LibraryIndexPath).Where(path => !string.IsNullOrWhiteSpace(path)).Distinct();

	public bool ReferencesResource(string resourceID) 
		=> ReferencesAnyResources([resourceID]);

	public bool ReferencesAnyResource(IEnumerable<string> resourceIDs) 
		=> ReferencesAnyResources(resourceIDs.ToHashSet());

	public bool ReferencesAnyResources(HashSet<string> resourceIDs) {
		
		if (HeaderID != null && resourceIDs.Contains(HeaderID))
			return true;
		
		if (MenuID != null && resourceIDs.Contains(MenuID))
			return true;
		
		if (FooterID != null && resourceIDs.Contains(FooterID))
			return true;

		if (InternalID != null && resourceIDs.Contains(InternalID))
			return true;

		return Parts != null && Parts.Any(resourceIDs.Contains);

	}

	public void RemovePageReference(string page) {
		if (HeaderID == page)
			HeaderID = null;

		if (MenuID == page)
			MenuID = null;

		if (FooterID == page)
			FooterID = null;

		if (InternalID == page)
			InternalID = null;

		Parts = Parts.Except(page).ToArray();
	}
}
