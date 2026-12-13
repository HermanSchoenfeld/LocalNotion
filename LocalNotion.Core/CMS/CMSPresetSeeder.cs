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
/// Adds choices to the multi-select properties of a CMS database by selecting them on one temporary Hidden row, which it moves to the trash.
/// A schema request takes at most 100 choices and drops those it leaves out, so it can neither complete nor extend a longer list.
/// </summary>
internal sealed class CMSPresetSeeder(V1.INotionClient client, TimeSpan requestInterval) {

	/// <summary>Adds the choices. The result tells what became of the row, also after a failure or a cancellation.</summary>
	/// <param name="dataSourceID">The data source of the database.</param>
	/// <param name="titlePropertyName">The name of its title property.</param>
	/// <param name="batches">The selections, one request each.</param>
	/// <param name="cancellationToken">Cancels the requests that add choices. The row is cleaned up regardless.</param>
	public async Task<CMSPresetSeeding> SeedAsync(
		string dataSourceID,
		string titlePropertyName,
		Dictionary<string, V1.PropertyValue>[] batches,
		CancellationToken cancellationToken = default
	) {
		// Keep the row ID before sending further requests.
		var setupPageID = Guid.Empty;
		Exception setupError = null;
		try {
			if (batches.Length > 0) {
				setupPageID = await CreateSetupPageAsync(dataSourceID, titlePropertyName, batches[0], cancellationToken);
				await SelectAsync(setupPageID, batches.Skip(1), cancellationToken);
			}
		} catch (Exception error) {
			setupError = error;
		}
		if (setupPageID == Guid.Empty)
			return new CMSPresetSeeding(setupPageID, false, setupError, null);

		// Archival is an awaited Notion operation, including after cancellation. Preserve both setup and cleanup failures.
		try {
			await ArchiveSetupPageAsync(setupPageID);
			return new CMSPresetSeeding(setupPageID, true, setupError, null);
		} catch (Exception error) {
			return new CMSPresetSeeding(setupPageID, false, setupError, error);
		}
	}

	private async Task<Guid> CreateSetupPageAsync(
		string dataSourceID,
		string titlePropertyName,
		Dictionary<string, V1.PropertyValue> selections,
		CancellationToken cancellationToken
	) {
		// An unpublished Page is never part of a website, also while a sync sees the row.
		var properties = new Dictionary<string, V1.PropertyValue>(selections) {
			[titlePropertyName] = new V1.TitlePropertyValue {
				Title = new List<V1.RichTextBase> { new V1.RichTextText { Text = new V1.Text { Content = "Local Notion CMS setup (temporary)" } } }
			},
			[Constants.PageTypePropertyName] = new V1.SelectPropertyValue { Select = new V1.SelectOption { Name = CMSDatabaseTemplate.SetupPageType } },
			[Constants.StatusPropertyName] = new V1.SelectPropertyValue { Select = new V1.SelectOption { Name = CMSDatabaseTemplate.SetupPageStatus } }
		};
		await Task.Delay(requestInterval, cancellationToken);
		var setupPage = await client.Pages.CreateAsync(new V1.PagesCreateParameters {
			Parent = new V1.DataSourceParentRequest { DataSourceId = dataSourceID },
			Properties = properties
		}, cancellationToken);
		var validPageID = Guid.TryParse(setupPage?.Id, out var setupPageID) && setupPageID != Guid.Empty;
		Guard.Ensure(validPageID, "Notion returned no usable setup row ID.");
		return setupPageID;
	}

	private async Task SelectAsync(Guid setupPageID, IEnumerable<Dictionary<string, V1.PropertyValue>> batches, CancellationToken cancellationToken) {
		// Selecting a choice that the property lacks adds it to the property.
		foreach (var batch in batches) {
			await Task.Delay(requestInterval, cancellationToken);
			await client.Pages.UpdateAsync(setupPageID.ToString("D"), new V1.PagesUpdateParameters { Properties = batch }, cancellationToken);
		}
	}

	private async Task ArchiveSetupPageAsync(Guid setupPageID) {
		// Cleanup must outlive caller cancellation, but it must not wait indefinitely.
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
		await Task.Delay(requestInterval, timeout.Token);
		var archived = await client.Pages.UpdateAsync(setupPageID.ToString("D"), new V1.PagesUpdateParameters { InTrash = true }, timeout.Token);
		Guard.Ensure(archived?.InTrash == true, "The temporary CMS setup row was not confirmed in the trash.");
	}
}
