// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using Newtonsoft.Json;

namespace LocalNotion.Core;

public class LocalNotionDatabase : LocalNotionEditableResource {

	public override LocalNotionResourceType Type => LocalNotionResourceType.Database;

	/// <summary>
	/// The data source whose rows the repository holds as the rows of this database. One database holds the rows of a data source, and a
	/// database that only shows them names the data source in <see cref="LinkedDataSourceID" /> instead.
	/// </summary>
	[JsonProperty("primary_datasource_id")]
	public string PrimaryDataSourceID { get; set; }

	/// <summary>
	/// The data source that a linked database shows. A linked database is a database of its own, with views of its own, whose rows belong to
	/// the database that Notion made the data source in. The repository keeps those rows with the database that holds them, so a linked
	/// database has no rows of its own. Null for any other database.
	/// </summary>
	[JsonProperty("linked_datasource_id", NullValueHandling = NullValueHandling.Ignore)]
	public string LinkedDataSourceID { get; set; }

	/// <summary>Whether this database shows the rows of a data source that another database holds.</summary>
	[JsonIgnore]
	public bool IsLinked => !string.IsNullOrWhiteSpace(LinkedDataSourceID);

	[JsonProperty("description")]
	public string Description { get; set; }

	[JsonProperty("properties")]
	public IDictionary<string, DataSourcePropertyConfig> Properties { get; set; }
	
}