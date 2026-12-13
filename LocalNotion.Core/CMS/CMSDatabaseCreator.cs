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
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// Creates one CMS database, seeds presets through a temporary Hidden row, and verifies zero active rows.
/// Does not initialize a local repository, copy source content or retry creation requests.
/// </summary>
/// <remarks>Requests are those of the official API's client. What Notion returns is read as Local Notion's model.</remarks>
public sealed class CMSDatabaseCreator {
	private readonly V1.INotionClient _client;
	private readonly CMSDatabaseTemplate _template;
	private readonly TimeSpan _requestInterval;

	public CMSDatabaseCreator(V1.INotionClient client)
		: this(client, new CMSDatabaseTemplate()) {
	}

	public CMSDatabaseCreator(V1.INotionClient client, CMSDatabaseTemplate template, TimeSpan? requestInterval = null) {
		Guard.ArgumentNotNull(client, nameof(client));
		Guard.ArgumentNotNull(template, nameof(template));
		Guard.Argument(!requestInterval.HasValue || requestInterval.Value >= TimeSpan.Zero, nameof(requestInterval), "Request spacing must not be negative.");
		_client = client;
		_template = template;
		_requestInterval = requestInterval ?? TimeSpan.FromMilliseconds(360);
	}

	public async Task<Database> CreateAsync(Guid parentPageID, string title, CancellationToken cancellationToken = default) {
		// Creation is not retried: a lost response can still mean Notion created the database.
		cancellationToken.ThrowIfCancellationRequested();
		var request = _template.CreateRequest(parentPageID, title);
		var database = V1ObjectReader.Read<Database>(await _client.Databases.CreateAsync(request, cancellationToken));
		var validDatabaseID = Guid.TryParse(database?.Id, out var databaseID) && databaseID != Guid.Empty;
		Guard.Ensure(validDatabaseID, "Notion returned no usable database ID. Check the parent before retrying.");
		string dataSourceID = null;
		var seeding = new CMSPresetSeeding(Guid.Empty, false, null, null);

		// Page selections add presets beyond Notion's 100-option schema limit.
		try {
			dataSourceID = GetDataSourceID(database);
			var batches = _template.CreateOverflowBatches();
			seeding = await new CMSPresetSeeder(_client, _requestInterval).SeedAsync(dataSourceID, Constants.TitlePropertyName, batches, cancellationToken);
		} catch (Exception error) {
			seeding = seeding with { Error = error };
		}
		var (setupPageID, setupPageArchived) = (seeding.SetupPageID, seeding.SetupPageArchived);
		if (seeding.Error != null || seeding.CleanupError != null)
			throw new CMSDatabaseCreationException(databaseID, setupPageID, setupPageArchived, seeding.Error, seeding.CleanupError);

		// Report an incomplete database if readback fails; never retry creation or remove unrelated rows.
		try {
			await VerifyDatabaseAsync(dataSourceID, cancellationToken);
		} catch (Exception error) {
			throw new CMSDatabaseCreationException(databaseID, setupPageID, setupPageArchived, error);
		}
		return database;
	}

	private static string GetDataSourceID(Database database) {
		var dataSources = database.DataSources?.ToArray();
		Guard.Ensure(dataSources?.Length == 1 && Guid.TryParse(dataSources[0].DataSourceId, out var dataSourceID) && dataSourceID != Guid.Empty,
			"Notion returned no unique initial data source.");
		return dataSources[0].DataSourceId;
	}

	private async Task VerifyDatabaseAsync(string dataSourceID, CancellationToken cancellationToken) {
		// Read back the saved schema and confirm there are no active rows.
		await Task.Delay(_requestInterval, cancellationToken);
		var retrieved = await _client.DataSources.RetrieveAsync(new V1.RetrieveDataSourceRequest { DataSourceId = dataSourceID }, cancellationToken);
		var dataSource = V1ObjectReader.Read<DataSource>(retrieved);
		_template.Validate(dataSource);
		await Task.Delay(_requestInterval, cancellationToken);
		var activeRows = await _client.DataSources.QueryAsync(new V1.QueryDataSourceRequest { DataSourceId = dataSourceID, PageSize = 1 }, cancellationToken);
		Guard.Ensure(activeRows?.Results != null && activeRows.Results.Count == 0 && !activeRows.HasMore, "The new CMS database was not empty after setup.");
	}
}
