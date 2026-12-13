// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// The portable, schema-only CMS template based on staging.sphere10.com, with supported behavior and menu presets.
/// No content, credentials, source database IDs or property IDs are included.
/// </summary>
public sealed class CMSDatabaseTemplate {

	/// <summary>How many properties a CMS database has.</summary>
	public const int PropertyCount = 20;

	/// <summary>How many choices a request to Notion may name for one property.</summary>
	public const int MaximumOptionsPerRequest = 100;

	/// <summary>The role of the temporary row that adds choices.</summary>
	internal const string SetupPageType = "Page";

	/// <summary>The status of the temporary row that adds choices, which keeps it unpublished.</summary>
	internal const string SetupPageStatus = "Hidden";

	public V1.DatabasesCreateRequest CreateRequest(Guid parentPageID, string title) {
		Guard.Argument(parentPageID != Guid.Empty, nameof(parentPageID), "A non-empty parent page ID is required.");
		Guard.ArgumentNotNullOrWhitespace(title, nameof(title));
		Guard.ArgumentLTE(title.Length, 2000, nameof(title), "The database title must contain no more than 2000 characters.");
		return new V1.DatabasesCreateRequest {
			Parent = new V1.PageParentOfDatabaseRequest { PageId = parentPageID.ToString("D") },
			Title = new List<V1.RichTextBaseInput> { new V1.RichTextTextInput { Text = new V1.Text { Content = title } } },
			IsInline = false,
			InitialDataSource = new V1.InitialDataSourceRequest { Properties = CreateInitialProperties() }
		};
	}

	/// <summary>The properties as a schema request may add them, with the first choices of the longer lists.</summary>
	public Dictionary<string, V1.DataSourcePropertyConfigRequest> CreateInitialProperties() {
		// Notion caps schema option arrays at 100; the remaining presets are added through a temporary page.
		var properties = CreateProperties();
		foreach (var property in properties.Values.Where(x => x.Type == "multi_select")) {
			var configuration = (JObject)property.AdditionalData["multi_select"];
			configuration["options"] = new JArray(((JArray)configuration["options"]).Take(MaximumOptionsPerRequest));
		}
		return properties;
	}

	public Dictionary<string, V1.DataSourcePropertyConfigRequest> CreateProperties() {
		// Read on demand so non-CMS commands do not initialize or retain the template.
		using var stream = typeof(CMSDatabaseTemplate).Assembly.GetManifestResourceStream("LocalNotion.Core.CMS.BlankCMSDatabase.json");
		Guard.Ensure(stream != null, "The embedded CMS database template is missing.");
		using var reader = new StreamReader(stream);
		var properties = JsonConvert.DeserializeObject<Dictionary<string, V1.DataSourcePropertyConfigRequest>>(reader.ReadToEnd());
		Guard.Ensure(properties != null && properties.Count == PropertyCount, "The embedded CMS database template is invalid.");
		return properties;
	}

	public Dictionary<string, V1.PropertyValue>[] CreateOverflowBatches() {
		var batches = new List<Dictionary<string, V1.PropertyValue>>();
		foreach (var property in CreateProperties().Where(x => x.Value.Type == "multi_select")) {
			var options = GetOptions(property.Value);
			for (var offset = MaximumOptionsPerRequest; offset < options.Length; offset += MaximumOptionsPerRequest)
				batches.Add(CreateSelection(property.Key, options.Skip(offset).Take(MaximumOptionsPerRequest)));
		}
		return batches.ToArray();
	}

	/// <summary>The selections that add the missing choices of a database's multi-select properties, one request each.</summary>
	public Dictionary<string, V1.PropertyValue>[] CreateOptionBatches(CMSDatabaseDifferences differences, DataSource dataSource) {
		// The presets keep their order and color.
		var presets = CreateProperties();
		return differences.MissingOptions
			.Where(missing => dataSource.Properties[missing.Property] is MultiSelectDataSourcePropertyConfig)
			.SelectMany(missing => GetOptions(presets[missing.Property])
				.Where(option => missing.Options.Contains(option.Name))
				.Chunk(MaximumOptionsPerRequest)
				.Select(options => CreateSelection(missing.Property, options))
			)
			.ToArray();
	}

	/// <summary>Compares a database with the template. Its colors, order and further properties and choices do not matter.</summary>
	public CMSDatabaseDifferences Compare(DataSource dataSource) {
		Guard.ArgumentNotNull(dataSource, nameof(dataSource));
		var properties = dataSource.Properties ?? new Dictionary<string, DataSourcePropertyConfig>();
		var missingProperties = new List<string>();
		var missingOptions = new List<CMSMissingOptions>();
		var incompatibilities = new List<string>();
		foreach (var (name, expected) in CreateProperties()) {
			// Every database has a title, so it can only have another name. The others can be spelled differently, which Notion does not tell apart.
			if (!properties.TryGetValue(name, out var actual)) {
				var title = expected.Type == "title" ? properties.FirstOrDefault(property => property.Value.Type == "title").Key : null;
				if (title != null)
					incompatibilities.Add($"The title property is named '{title}' and must be named '{name}'.");
				else if (properties.Keys.FirstOrDefault(key => IsSameName(key, name)) is { } spelling)
					incompatibilities.Add($"The property '{spelling}' must be named '{name}'.");
				else
					missingProperties.Add(name);
				continue;
			}
			if (actual.Type != expected.Type) {
				incompatibilities.Add($"The type of '{name}' is {actual.Type} and must be {expected.Type}.");
				continue;
			}

			// A property of the right type can still lack what the template presets.
			if (actual is NumberDataSourcePropertyConfig number) {
				var format = (string)((JObject)expected.AdditionalData["number"])["format"];
				if (number.Number?.Format != format)
					incompatibilities.Add($"The number format of '{name}' is {number.Number?.Format ?? "not set"} and must be {format}.");
			}
			var existing = GetOptions(actual);
			var missing = new List<string>();
			foreach (var option in GetOptions(expected).Select(option => option.Name).Where(option => !existing.Contains(option)))
				if (existing.FirstOrDefault(candidate => IsSameName(candidate, option)) is { } spelling)
					incompatibilities.Add($"The choice '{spelling}' of '{name}' must be named '{option}'.");
				else
					missing.Add(option);
			if (missing.Count > 0)
				missingOptions.Add(new CMSMissingOptions(name, missing.ToArray()));
		}
		return new CMSDatabaseDifferences {
			MissingProperties = missingProperties.ToArray(),
			MissingOptions = missingOptions.ToArray(),
			Incompatibilities = incompatibilities.ToArray()
		};
	}

	public void Validate(DataSource dataSource) {
		var expected = CreateProperties();
		Guard.Ensure(dataSource?.Properties != null && dataSource.Properties.Count == expected.Count, "The new CMS property count did not match the template.");
		foreach (var property in expected) {
			Guard.Ensure(dataSource.Properties.TryGetValue(property.Key, out var actual) && actual.Type == property.Value.Type,
				"The new CMS property types did not match the template.");
			if (property.Value.Type == "number") {
				var format = (string)((JObject)property.Value.AdditionalData["number"])["format"];
				Guard.Ensure(actual is NumberDataSourcePropertyConfig number && number.Number?.Format == format, "The new CMS number format did not match the template.");
			}
			if (property.Value.Type is not ("select" or "multi_select"))
				continue;

			var expectedOptions = (JArray)((JObject)property.Value.AdditionalData[property.Value.Type])["options"];
			var actualOptions = actual switch {
				SelectDataSourcePropertyConfig select => select.Select?.Options,
				MultiSelectDataSourcePropertyConfig multiSelect => multiSelect.MultiSelect?.Options,
				_ => null
			};
			Guard.Ensure(actualOptions != null && actualOptions.Count == expectedOptions.Count, "The new CMS preset option count did not match the template.");
			for (var index = 0; index < expectedOptions.Count; index++) {
				Guard.Ensure(actualOptions[index].Name == (string)expectedOptions[index]["name"]
					&& actualOptions[index].Color?.ToString().ToLowerInvariant() == (string)expectedOptions[index]["color"],
					"The new CMS preset option names, colors or order did not match the template.");
			}
		}
	}

	/// <summary>The preset choices of a property, or none when it has no choices.</summary>
	internal static V1.SelectOption[] GetOptions(V1.DataSourcePropertyConfigRequest property)
		=> property.Type is "select" or "multi_select"
			? ((JObject)property.AdditionalData[property.Type])["options"].ToObject<V1.SelectOption[]>()
			: Array.Empty<V1.SelectOption>();

	/// <summary>Whether a row of a database can be kept unpublished by its role and status.</summary>
	internal static bool AcceptsSetupPage(DataSource dataSource)
		=> Accepts(dataSource, Constants.PageTypePropertyName, SetupPageType) && Accepts(dataSource, Constants.StatusPropertyName, SetupPageStatus);

	// Notion matches names without regard to case and surrounding spaces.
	private static bool IsSameName(string left, string right) => string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

	private static bool Accepts(DataSource dataSource, string property, string option)
		=> dataSource.Properties.TryGetValue(property, out var value) && value is SelectDataSourcePropertyConfig && GetOptions(value).Contains(option);

	private static string[] GetOptions(DataSourcePropertyConfig property)
		=> (property switch {
			SelectDataSourcePropertyConfig select => select.Select?.Options,
			MultiSelectDataSourcePropertyConfig multiSelect => multiSelect.MultiSelect?.Options,
			_ => null
		} ?? []).Select(option => option.Name).ToArray();

	private static Dictionary<string, V1.PropertyValue> CreateSelection(string property, IEnumerable<V1.SelectOption> options)
		=> new() { [property] = new V1.MultiSelectPropertyValue { MultiSelect = options.ToList() } };
}
