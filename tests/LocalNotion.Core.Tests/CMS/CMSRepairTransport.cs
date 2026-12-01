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
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Notion.Client;

namespace LocalNotion.Core.Tests;

/// <summary>
/// An existing database in Notion. Like Notion it keeps only the choices that a schema request names, takes at most 100 of them, refuses a second
/// title, adds a choice that a row selects and matches names without regard to case and surrounding spaces.
/// </summary>
public sealed class CMSRepairTransport : IRestClient {

	private const string DataSourceID = "2c488c62-d537-4b8f-898d-d6484f9476b9";

	private const string SetupPageID = "4bbaf28f-2701-43f7-ab70-49182f987cc6";

	private readonly List<JObject> _rowBodies = [];

	private int _nextID;

	/// <summary>Creates a database that has everything the template has.</summary>
	public CMSRepairTransport() {
		// Each property and choice has an ID in Notion.
		foreach (var (name, property) in new CMSDatabaseTemplate().CreateProperties()) {
			var configuration = (JObject)property.AdditionalData[property.Type];
			foreach (var option in configuration["options"] as JArray ?? [])
				option["id"] = NewID();
			Schema[name] = new JObject { ["id"] = NewID(), ["name"] = name, ["type"] = property.Type, [property.Type] = configuration };
		}
	}

	/// <summary>The database.</summary>
	public Guid DatabaseID { get; } = Guid.Parse("c2c3fd36-bc08-4355-a0db-fb746b88d4a1");

	/// <summary>The properties, as Notion returns them.</summary>
	public JObject Schema { get; } = new();

	/// <summary>The data sources the database names.</summary>
	public DataSourceReferenceResponse[] DataSources { get; set; } = [new DataSourceReferenceResponse { DataSourceId = DataSourceID }];

	/// <summary>The schema requests.</summary>
	public List<JObject> SchemaBodies { get; } = [];

	/// <summary>The requests that create and change the temporary row.</summary>
	public JObject[] RowBodies => _rowBodies.ToArray();

	/// <summary>Whether a temporary row is left outside the trash.</summary>
	public bool HasActiveRow { get; private set; }

	/// <summary>A property that Notion does not add although it accepts the request.</summary>
	public string IgnoredProperty { get; set; }

	/// <summary>How many requests of any kind arrived.</summary>
	public int RequestCount { get; private set; }

	/// <summary>Fails the request it returns an error for, named by its method and address.</summary>
	public Func<string, Exception> Fail { get; set; } = _ => null;

	/// <summary>The names of the choices of a property, in their order.</summary>
	public string[] Options(string property) => OptionsOf(property).Select(option => (string)option["name"]).ToArray();

	/// <summary>The choices of a property.</summary>
	public JArray OptionsOf(string property) => (JArray)Schema[property][(string)Schema[property]["type"]]["options"];

	/// <summary>Removes choices.</summary>
	public void RemoveOptions(string property, params string[] names) {
		// The others keep their place.
		foreach (var option in OptionsOf(property).Where(option => names.Contains((string)option["name"])).ToArray())
			option.Remove();
	}

	/// <summary>Adds a choice that the template does not have.</summary>
	public void AddOption(string property, string name)
		=> OptionsOf(property).Insert(0, new JObject { ["id"] = NewID(), ["name"] = name, ["color"] = "brown" });

	/// <summary>Replaces a property by one of another type.</summary>
	public void SetProperty(string name, string type, JObject configuration = null)
		=> Schema[name] = new JObject { ["id"] = NewID(), ["name"] = name, ["type"] = type, [type] = configuration ?? new JObject() };

	/// <summary>A client that reaches this database.</summary>
	public INotionClient CreateClient()
		=> new NotionClient(this, null, new DatabasesClient(this), new PagesClient(this), null, null, null, null, null, new DataSourcesClient(this), null, null);

	/// <inheritdoc />
	public Task<T> GetAsync<T>(string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default)
		=> HandleAsync<T>("GET", uri, null, cancellationToken);

	/// <inheritdoc />
	public Task<T> PostAsync<T>(string uri, object body, IEnumerable<KeyValuePair<string, string>> queryParams = null,
		IDictionary<string, string> headers = null, JsonSerializerSettings serializerSettings = null,
		IBasicAuthenticationParameters basicAuthenticationParameters = null, CancellationToken cancellationToken = default)
		=> HandleAsync<T>("POST", uri, Serialize(body), cancellationToken);

	/// <inheritdoc />
	public Task<T> PostAsync<T>(string uri, ISendFileUploadFormDataParameters formData, IEnumerable<KeyValuePair<string, string>> queryParams = null,
		IDictionary<string, string> headers = null, JsonSerializerSettings serializerSettings = null,
		IBasicAuthenticationParameters basicAuthenticationParameters = null, CancellationToken cancellationToken = default)
		=> throw new InvalidOperationException("A repair uploads nothing.");

	/// <inheritdoc />
	public Task<T> PatchAsync<T>(string uri, object body, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default)
		=> HandleAsync<T>("PATCH", uri, Serialize(body), cancellationToken);

	/// <inheritdoc />
	public Task<T> DeleteAsync<T>(string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
		JsonSerializerSettings serializerSettings = null, CancellationToken cancellationToken = default)
		=> throw new InvalidOperationException("A repair deletes nothing.");

	/// <inheritdoc />
	public Task DeleteAsync(string uri, IDictionary<string, string> queryParams = null, IDictionary<string, string> headers = null,
		CancellationToken cancellationToken = default)
		=> throw new InvalidOperationException("A repair deletes nothing.");

	private static bool IsSameName(string left, string right) => string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

	private static JObject Serialize(object value)
		=> JObject.Parse(JsonConvert.SerializeObject(value, new JsonSerializerSettings {
			NullValueHandling = NullValueHandling.Ignore,
			ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy() }
		}));

	private async Task<T> HandleAsync<T>(string method, string uri, JObject body, CancellationToken cancellationToken) {
		// Answer like the real client, which does nothing after a cancellation.
		await Task.Yield();
		cancellationToken.ThrowIfCancellationRequested();
		RequestCount++;
		if (Fail(method + " " + uri) is { } error)
			throw error;
		object response = (method, uri) switch {
			("GET", var address) when address == "/v1/databases/" + DatabaseID => new Database { Id = DatabaseID.ToString(), DataSources = DataSources },
			("GET", "/v1/data_sources/" + DataSourceID) => Read(),
			("PATCH", "/v1/data_sources/" + DataSourceID) => Change(body),
			("POST", "/v1/pages") => CreateRow(body),
			("PATCH", "/v1/pages/" + SetupPageID) => ChangeRow(body),
			_ => throw new NotionApiException(HttpStatusCode.NotFound, null, "Unexpected request: " + method + " " + uri)
		};
		return (T)response;
	}

	private DataSource Read() => JsonConvert.DeserializeObject<DataSource>(new JObject { ["id"] = DataSourceID, ["properties"] = Schema }.ToString());

	private DataSource Change(JObject body) {
		// A schema request carries properties and nothing that could move the database.
		SchemaBodies.Add(body);
		if (body.Properties().Any(property => property.Name != "properties"))
			throw new NotionApiException(HttpStatusCode.BadRequest, null, "Only properties were expected.");
		foreach (var property in ((JObject)body["properties"]).Properties().Where(property => property.Name != IgnoredProperty)) {
			var type = (string)property.Value["type"];
			var requested = (JObject)property.Value[type].DeepClone();
			if (requested["options"] is JArray { Count: > 100 })
				throw new NotionApiException(HttpStatusCode.BadRequest, null, "At most 100 options.");
			if (Schema[property.Name] is not JObject existing) {
				if (type == "title")
					throw new NotionApiException(HttpStatusCode.BadRequest, null, "A database has one title.");
				if (Schema.Properties().Any(other => IsSameName(other.Name, property.Name)))
					throw new NotionApiException(HttpStatusCode.BadRequest, null, "The property exists.");
				foreach (var option in requested["options"] as JArray ?? [])
					option["id"] = NewID();
				Schema[property.Name] = new JObject { ["id"] = NewID(), ["name"] = property.Name, ["type"] = type, [type] = requested };
				continue;
			}

			// A list replaces the previous one. A choice named by its ID stays what it is.
			if ((string)existing["type"] != type)
				throw new NotionApiException(HttpStatusCode.BadRequest, null, "The type of a property cannot change.");
			var previous = OptionsOf(property.Name);
			var added = requested["options"].Where(option => option["id"] == null).Select(option => (string)option["name"]);
			if (added.Any(name => previous.Any(other => IsSameName((string)other["name"], name))))
				throw new NotionApiException(HttpStatusCode.BadRequest, null, "The choice exists.");
			existing[type]["options"] = new JArray(((JArray)requested["options"]).Select(option => option["id"] == null
				? new JObject { ["id"] = NewID(), ["name"] = option["name"], ["color"] = option["color"] ?? "default" }
				: previous.Single(candidate => (string)candidate["id"] == (string)option["id"]).DeepClone()
			));
		}
		return Read();
	}

	private Page CreateRow(JObject body) {
		// The row is an unpublished page of this database.
		_rowBodies.Add(body);
		var properties = (JObject)body["properties"];
		if (properties.Properties().Any(property => Schema[property.Name] == null))
			throw new NotionApiException(HttpStatusCode.BadRequest, null, "Unknown property.");
		if ((string)properties["Type"]["select"]["name"] != "Page" || (string)properties["Status"]["select"]["name"] != "Hidden")
			throw new NotionApiException(HttpStatusCode.BadRequest, null, "The row would be published.");
		Select(properties);
		HasActiveRow = true;
		return new Page { Id = SetupPageID };
	}

	private Page ChangeRow(JObject body) {
		// It ends in the trash.
		_rowBodies.Add(body);
		if ((bool?)body["in_trash"] == true) {
			HasActiveRow = false;
			return new Page { Id = SetupPageID, InTrash = true };
		}
		Select((JObject)body["properties"]);
		return new Page { Id = SetupPageID };
	}

	private void Select(JObject properties) {
		// A selected choice that the property lacks is added at its end.
		foreach (var property in properties.Properties().Where(property => property.Value["multi_select"] is JArray)) {
			var selected = (JArray)property.Value["multi_select"];
			if (selected.Count > 100)
				throw new NotionApiException(HttpStatusCode.BadRequest, null, "At most 100 selections.");
			foreach (var option in selected.Where(option => !Options(property.Name).Any(other => IsSameName(other, (string)option["name"]))))
				OptionsOf(property.Name).Add(new JObject { ["id"] = NewID(), ["name"] = option["name"], ["color"] = option["color"] });
		}
	}

	private string NewID() => "id" + _nextID++;
}
