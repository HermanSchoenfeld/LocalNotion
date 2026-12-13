// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// Completes the schema of an existing CMS database. It adds the properties and choices that are missing and changes nothing the database has.
/// A property of another type, a title with another name and everything else that would change content is left to the owner and reported.
/// </summary>
/// <remarks>Requests are those of the official API's client. What Notion returns is read as Local Notion's model.</remarks>
public sealed class CMSDatabaseRepairer {

	private readonly V1.INotionClient _client;

	private readonly CMSDatabaseTemplate _template;

	private readonly TimeSpan _requestInterval;

	/// <summary>Creates a repairer with the spacing that Notion's rate limit asks for.</summary>
	public CMSDatabaseRepairer(V1.INotionClient client)
		: this(client, new CMSDatabaseTemplate()) {
	}

	/// <summary>Creates a repairer.</summary>
	/// <param name="client">The client of the integration that may update the database.</param>
	/// <param name="template">What a CMS database consists of.</param>
	/// <param name="requestInterval">The pause before each request.</param>
	public CMSDatabaseRepairer(V1.INotionClient client, CMSDatabaseTemplate template, TimeSpan? requestInterval = null) {
		Guard.ArgumentNotNull(client, nameof(client));
		Guard.ArgumentNotNull(template, nameof(template));
		Guard.Argument(!requestInterval.HasValue || requestInterval.Value >= TimeSpan.Zero, nameof(requestInterval), "Request spacing must not be negative.");
		_client = client;
		_template = template;
		_requestInterval = requestInterval ?? TimeSpan.FromMilliseconds(360);
	}

	/// <summary>Adds what the database lacks and compares it again.</summary>
	/// <exception cref="CMSDatabaseRepairException">The choices could not all be added.</exception>
	public async Task<CMSDatabaseRepair> RepairAsync(Guid databaseID, CancellationToken cancellationToken = default) {
		// The schema belongs to the database's primary data source, which a pull reads as well.
		Guard.Argument(databaseID != Guid.Empty, nameof(databaseID), "A non-empty database ID is required.");
		var database = await _client.Databases.RetrieveAsync(databaseID.ToString("D"), cancellationToken);
		var dataSourceID = database?.DataSources?.FirstOrDefault()?.DataSourceId;
		Guard.Ensure(Guid.TryParse(dataSourceID, out _), "Notion returned no data source of the database.");
		var dataSource = await RetrieveAsync(dataSourceID, cancellationToken);
		var before = _template.Compare(dataSource);

		// Add the missing properties, and extend the short lists of the select properties.
		var changes = CreateSchemaChanges(dataSource, before);
		if (changes.Count > 0) {
			await Task.Delay(_requestInterval, cancellationToken);
			await _client.PatchAsync<V1.DataSource>(
				"/v1/data_sources/" + dataSourceID,
				new Dictionary<string, object> { ["properties"] = changes },
				cancellationToken: cancellationToken
			);
			dataSource = await RetrieveAsync(dataSourceID, cancellationToken);
		}

		// Select the missing choices of the multi-select properties on a row, which needs the role and status that keep it unpublished.
		var batches = _template.CreateOptionBatches(_template.Compare(dataSource), dataSource);
		if (batches.Length > 0 && CMSDatabaseTemplate.AcceptsSetupPage(dataSource)) {
			var title = dataSource.Properties.Single(property => property.Value is TitleDataSourcePropertyConfig).Key;
			var seeding = await new CMSPresetSeeder(_client, _requestInterval).SeedAsync(dataSourceID, title, batches, cancellationToken);
			if ((seeding.Error ?? seeding.CleanupError) is { } error)
				throw new CMSDatabaseRepairException(seeding.SetupPageID, seeding.SetupPageArchived, error);
			dataSource = await RetrieveAsync(dataSourceID, cancellationToken);
		}

		// Report from what Notion saved.
		var remaining = _template.Compare(dataSource);
		return new CMSDatabaseRepair(before.ResolvedIn(remaining), remaining);
	}

	private async Task<DataSource> RetrieveAsync(string dataSourceID, CancellationToken cancellationToken) {
		// Space the request like the others.
		await Task.Delay(_requestInterval, cancellationToken);
		var retrieved = await _client.DataSources.RetrieveAsync(new V1.RetrieveDataSourceRequest { DataSourceId = dataSourceID }, cancellationToken);
		return V1ObjectReader.Read<DataSource>(retrieved);
	}

	private Dictionary<string, object> CreateSchemaChanges(DataSource dataSource, CMSDatabaseDifferences differences) {
		// A title property cannot be added, because every database has one.
		var missing = _template.CreateInitialProperties().Where(property => differences.MissingProperties.Contains(property.Key)).ToArray();
		var changes = missing.ToDictionary(property => property.Key, property => (object)property.Value);

		// Notion drops the choices that a list leaves out, so a list names the existing ones first, as they are.
		var presets = _template.CreateProperties();
		foreach (var options in differences.MissingOptions) {
			if (dataSource.Properties[options.Property] is not SelectDataSourcePropertyConfig select)
				continue;
			var existing = (select.Select?.Options ?? []).Select(option => new JObject { ["id"] = option.Id, ["name"] = option.Name });
			var added = CMSDatabaseTemplate.GetOptions(presets[options.Property])
				.Where(option => options.Options.Contains(option.Name))
				.Select(JObject.FromObject)
				.Select(RemoveNulls);
			var list = new JArray(existing.Concat(added));
			if (list.Count <= CMSDatabaseTemplate.MaximumOptionsPerRequest)
				changes.Add(options.Property, new JObject { ["type"] = "select", ["select"] = new JObject { ["options"] = list } });
		}
		return changes;
	}

	private static JObject RemoveNulls(JObject value) {
		// A new choice has no ID yet.
		foreach (var property in value.Properties().Where(property => property.Value.Type == JTokenType.Null).ToArray())
			property.Remove();
		return value;
	}
}
