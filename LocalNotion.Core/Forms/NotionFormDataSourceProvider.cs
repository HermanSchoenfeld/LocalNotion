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
using Sphere10.Framework;
using Sphere10.Framework.Forms;
using Sphere10.Framework.Web.VisualRenderer.Forms;
using FormDataSource = Sphere10.Framework.Web.VisualRenderer.Forms.DataSource;
using Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// The <c>notion</c> provider of a form's data source, whose rows are the rows of a database that the repository holds, so that a
/// drop-down lists rows its author keeps in Notion. The source names the database by its title or its identifier. A row's value is
/// the property that <c>valueField</c> names and its text the one <c>textField</c> names, each the row's title when it names none, and
/// every property of the row is a column a repeater's template can quote.
/// </summary>
/// <example>
/// <code>&lt;DataSource name="Services" provider="notion" source="Services" valueField="Slug" textField="Name" /&gt;</code>
/// </example>
public class NotionFormDataSourceProvider : IFormDataSourceProvider {

	/// <summary>The name a form's data source gives as its provider.</summary>
	public const string ProviderName = "notion";

	private readonly ILocalNotionRepository _repository;

	/// <summary>Creates the provider of the rows of a repository's databases.</summary>
	/// <param name="repository">The repository whose databases the forms name.</param>
	public NotionFormDataSourceProvider(ILocalNotionRepository repository) {
		Guard.ArgumentNotNull(repository, nameof(repository));
		_repository = repository;
	}

	/// <inheritdoc />
	public IDataSource<Option> CreateDataSource(FormDataSource declaration, FormValues values) => new ListDataSource<Option>(ReadRows(declaration));

	/// <summary>The rows of the database a declaration names, in the order the repository keeps them.</summary>
	/// <param name="declaration">The declaration, whose source names the database.</param>
	/// <exception cref="InvalidOperationException">The repository holds no database of that title or identifier.</exception>
	public Option[] ReadRows(FormDataSource declaration) {
		Guard.ArgumentNotNull(declaration, nameof(declaration));

		// A linked database has no rows of its own, so they come from the database that holds them.
		var database = FindDatabase(declaration.Source)
			?? throw new InvalidOperationException($"The form data source '{declaration.Name}' names the Notion database '{declaration.Source}', which the " +
				$"repository does not hold");
		if (database.IsLinked && _repository.Resources.TryGet(database.LinkedDataSourceID, out var holder) && holder is LocalNotionDatabase holding)
			database = holding;

		// The pages among the children of its graph are the rows.
		if (!_repository.Graphs.TryGet(database.ID, out var graph))
			return [];
		return (graph.Children ?? [])
			.Select(node => node is not null && _repository.Objects.TryGet(node.ObjectID, out var row) ? row as Page : null)
			.Where(page => page is not null)
			.Select(page => {
				var columns = (page.Properties ?? new Dictionary<string, PropertyValue>())
					.ToDictionary(pair => pair.Key, pair => pair.Value?.ToPlainText() ?? string.Empty);
				var title = page.GetTextTitle();
				return new Option(ReadColumn(columns, declaration.ValueField, title), ReadColumn(columns, declaration.TextField, title)) { Data = columns };
			})
			.ToArray();
	}

	// The column a declaration names, or the title for one that names none or a property the row does not have.
	private static string ReadColumn(Dictionary<string, string> columns, string name, string title)
		=> !string.IsNullOrWhiteSpace(name) && columns.TryGetValue(name, out var value) ? value : title;

	// The database of a title or an identifier, or null when the repository holds none.
	private LocalNotionDatabase FindDatabase(string source) {
		if (string.IsNullOrWhiteSpace(source))
			return null;
		var candidates = Guid.TryParse(source, out var id) ? new[] { source, id.ToString("D"), id.ToString("N") } : [source];
		foreach (var candidate in candidates)
			if (_repository.Resources.TryGet(candidate, out var resource) && resource is LocalNotionDatabase byId)
				return byId;
		return _repository.Resources.OfType<LocalNotionDatabase>()
			.FirstOrDefault(database => string.Equals(database.Title?.Trim(), source.Trim(), StringComparison.OrdinalIgnoreCase));
	}
}
