// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using VisualColor = Sphere10.Framework.Web.VisualRenderer.Color;
using VisualProperty = Sphere10.Framework.Web.VisualRenderer.Property;
using VisualView = Sphere10.Framework.Web.VisualRenderer.View;

namespace LocalNotion.Core;

// The views of a database. Local Notion's model keeps a view as Notion describes it, with its filter, its sorts and the pages it
// shows. The renderer's model holds only what is drawn, so everything a view decides is decided here: which rows it shows and in
// which order, how they fall into groups, what a chart counts, and which column a layout reads its dates, places and covers from.
public sealed partial class NotionRenderModelBuilder {

	// How tall a chart is drawn for each of Notion's heights, in pixels.
	private static readonly Dictionary<string, int> ChartHeights = new() { ["small"] = 220, ["medium"] = 320, ["large"] = 420, ["extra_large"] = 540 };

	// The views of a database as the renderer draws them. A view of another data source than the one whose rows were pulled is left out.
	private VisualView[] MapViews(ViewProjection data, Database database) {
		// A dashboard has no data source, and every other view shows the pulled one.
		var sources = database.DataSources.ToEmptyIfNull().Select(source => NormalizeID(source.DataSourceId)).ToHashSet();
		var views = database.Views.ToEmptyIfNull()
			.Where(view => view is not null && (string.IsNullOrWhiteSpace(view.DataSourceId) || sources.Count == 0 || sources.Contains(NormalizeID(view.DataSourceId))))
			.Select(view => MapView(data, view))
			.ToArray();

		// A dashboard only places views that are drawn.
		var keys = views.Select(view => view.Key).ToHashSet();
		return views.Select(view => view.Dashboard.Length == 0 ? view : view with {
			Dashboard = view.Dashboard
				.Select(row => row with { Widgets = row.Widgets.Where(widget => keys.Contains(widget.View)).ToArray() })
				.Where(row => row.Widgets.Length > 0)
				.ToArray()
		}).ToArray();
	}

	// One view, with what its layout needs.
	private VisualView MapView(ViewProjection data, View view) {
		// Every layout has a key, a name and the rows it shows. A view whose pages were not read shows every row.
		var rows = ViewRows(data, view);
		var result = new VisualView {
			Key = NormalizeID(view.Id),
			Name = view.Name ?? string.Empty,
			Layout = MapLayout(view.Type),
			Widget = !string.IsNullOrWhiteSpace(view.DashboardViewId),
			Rows = view.Rows is null ? null : rows.Select(RowKey).ToArray()
		};

		// The configuration of the layout adds the rest. A view without one keeps the defaults of its layout. A form is filled in where
		// it was made, so it carries the address of its view.
		return view.Configuration switch {
			TableViewConfiguration table => result with {
				Columns = MapViewColumns(data, table.Properties, false),
				Groups = MapGroups(data, rows, table.GroupBy, view.Format),
				WrapCells = table.WrapCells ?? false
			},
			BoardViewConfiguration board => result with {
				Columns = MapViewColumns(data, board.Properties, true),
				Groups = MapGroups(data, rows, board.GroupBy, view.Format),
				Card = MapCard(data, board.Cover, board.CoverSize, board.CoverAspect, board.CardLayout)
			},
			GalleryViewConfiguration gallery => result with {
				Columns = MapViewColumns(data, gallery.Properties, true),
				Card = MapCard(data, gallery.Cover, gallery.CoverSize, gallery.CoverAspect, gallery.CardLayout)
			},
			ListViewConfiguration list => result with { Columns = MapViewColumns(data, list.Properties, true) },
			CalendarViewConfiguration calendar => result with {
				Columns = MapViewColumns(data, calendar.Properties, true),
				DateColumn = ColumnKey(data, calendar.DatePropertyId, calendar.DatePropertyName),
				WeekCalendar = calendar.ViewRange == "week",
				ShowWeekends = calendar.ShowWeekends ?? true
			},
			TimelineViewConfiguration timeline => result with {
				Columns = MapViewColumns(data, timeline.ShowTable == true ? timeline.TableProperties ?? timeline.Properties : timeline.Properties, true),
				DateColumn = ColumnKey(data, timeline.DatePropertyId, timeline.DatePropertyName),
				EndDateColumn = ColumnKey(data, timeline.EndDatePropertyId, timeline.EndDatePropertyName),
				TimelineScale = MapTimelineScale(timeline.Preference?.ZoomLevel),
				Groups = MapGroups(data, rows, timeline.GroupBy, view.Format)
			},
			MapViewConfiguration map => result with {
				Columns = MapViewColumns(data, map.Properties, true),
				PlaceColumn = ColumnKey(data, map.MapBy, map.MapByPropertyName)
			},
			ChartViewConfiguration chart => result with { Chart = MapChart(data, rows, chart) },
			FormViewConfiguration => result with { Url = view.Url.ToNullWhenWhitespace() },
			DashboardViewConfiguration dashboard => result with {
				Dashboard = dashboard.Rows.ToEmptyIfNull().Where(row => row is not null).Select(row => new DatabaseDashboardRow {
					Height = row.Height ?? 0,
					Widgets = row.Widgets.ToEmptyIfNull().Where(widget => widget is not null)
						.Select(widget => new DatabaseDashboardWidget { View = NormalizeID(widget.ViewId), Width = widget.Width ?? 0 })
						.ToArray()
				}).ToArray()
			},
			_ => result.Layout == ViewLayout.Form ? result with { Url = view.Url.ToNullWhenWhitespace() } : result
		};
	}

	// The pages a view shows, in its order. Pages the view names that were not pulled, such as ones in the trash, are left out.
	private static Page[] ViewRows(ViewProjection data, View view)
		=> view.Rows is null
			? data.Pages
			: view.Rows.Select(id => data.PagesByKey.TryGetValue(NormalizeID(id), out var page) ? page : null).Where(page => page is not null).ToArray();

	// The key by which a view names a row, which the row carries as well.
	private static string RowKey(Page page) => NormalizeID(page.Id);

	private static ViewLayout MapLayout(ViewType type) => type.ToString() switch {
		ViewType.BoardValue => ViewLayout.Board,
		ViewType.GalleryValue => ViewLayout.Gallery,
		ViewType.ListValue => ViewLayout.List,
		ViewType.CalendarValue => ViewLayout.Calendar,
		ViewType.TimelineValue => ViewLayout.Timeline,
		ViewType.ChartValue => ViewLayout.Chart,
		ViewType.MapValue => ViewLayout.Map,
		ViewType.FormValue => ViewLayout.Form,
		ViewType.DashboardValue => ViewLayout.Dashboard,
		_ => ViewLayout.Table
	};

	private static TimelineScale MapTimelineScale(string zoom) => zoom switch {
		"hours" => TimelineScale.Hours,
		"day" => TimelineScale.Day,
		"week" => TimelineScale.Week,
		"bi_week" => TimelineScale.BiWeek,
		"quarter" => TimelineScale.Quarter,
		"year" => TimelineScale.Year,
		"5_years" => TimelineScale.Years,
		_ => TimelineScale.Month
	};

	// The columns a view shows, in its order, with the width and wrapping it gives each. A view that lists none shows every column as
	// a table and the title alone as any other layout, as Notion does. A width the view does not give is 0.
	private static ViewColumn[] MapViewColumns(ViewProjection data, ViewPropertyConfiguration[] properties, bool titleWhenUnset) {
		// A property the view hides, and one that is no column here (such as the CMS authentication), is left out.
		if (properties is null)
			return titleWhenUnset ? data.Columns.Where(column => string.Equals(column.Type, "title", StringComparison.OrdinalIgnoreCase))
				.Select(column => new ViewColumn { Key = column.Key }).ToArray() : null;
		return properties
			.Where(property => property is not null && property.Visible != false)
			.Select(property => (Property: property, Key: ColumnKey(data, property.PropertyId, property.PropertyName)))
			.Where(item => item.Key is not null)
			.DistinctBy(item => item.Key)
			.Select(item => new ViewColumn { Key = item.Key, Width = item.Property.Width ?? 0, Wrap = item.Property.Wrap ?? false })
			.ToArray();
	}

	// The key of the column that shows a property, which Notion names by its ID and, in what it returns, by its name as well.
	private static string ColumnKey(ViewProjection data, string propertyID, string propertyName) {
		// A column's key is the name of its property.
		if (!string.IsNullOrEmpty(propertyName) && data.ColumnKeys.Contains(propertyName))
			return propertyName;
		if (string.IsNullOrEmpty(propertyID))
			return null;
		if (data.ColumnKeys.Contains(propertyID))
			return propertyID;

		// An ID is written with or without its URL escapes, so both forms are compared.
		return data.PropertyNames.TryGetValue(Uri.UnescapeDataString(propertyID), out var name) && data.ColumnKeys.Contains(name) ? name : null;
	}

	// How the cards of a gallery or board look.
	private static DatabaseCard MapCard(ViewProjection data, ViewCover cover, string size, string aspect, string layout) => new() {
		Cover = cover?.Type switch {
			"page_cover" => DatabaseCardCover.PageCover,
			"page_content" or "page_content_first" => DatabaseCardCover.PageContent,
			"property" => DatabaseCardCover.Column,
			_ => DatabaseCardCover.None
		},
		CoverColumn = cover?.Type == "property" ? ColumnKey(data, cover.PropertyId, null) : null,
		Size = size switch { "small" => DatabaseCardSize.Small, "large" => DatabaseCardSize.Large, _ => DatabaseCardSize.Medium },
		FitCover = aspect == "contain",
		Compact = layout == "compact"
	};

	// The groups a view divides its rows into, or none for a view that is not grouped or that groups by a property that is no column.
	private ViewGroup[] MapGroups(ViewProjection data, Page[] rows, ViewGroupBy groupBy, ViewFormat format) {
		// The view names the property it groups by, which has to be one of the columns.
		var key = groupBy is null ? null : ColumnKey(data, groupBy.PropertyId, groupBy.PropertyName);
		return key is null
			? []
			: ArrangeGroups(GroupRows(data, rows, key, groupBy), format?.Groups, "No " + key, groupBy.Sort?.Type is "ascending" or "descending")
				.Select(group => new ViewGroup { Label = group.Label, Color = group.Color, Rows = group.Rows.Select(RowKey).ToArray() })
				.ToArray();
	}

	// The author of a view may have dragged its groups into an order and hidden some, which only the private API tells. A hidden group is
	// left out, and the others follow the author's order unless the view sorts its groups. A group the author's arrangement does not name
	// keeps its place after those it names.
	private static IEnumerable<RowGroup> ArrangeGroups(List<RowGroup> groups, ViewGroupFormat[] arrangement, string withoutValueLabel, bool sorted) {
		// Without an arrangement the groups stand as the grouping ordered them.
		if (arrangement is not { Length: > 0 })
			return groups;

		// A group is named by the value its rows share, and the group of the rows without a value by having none.
		var places = arrangement
			.Where(group => group is not null)
			.Select((group, index) => (Label: group.Value ?? withoutValueLabel, group.Hidden, Index: index))
			.DistinctBy(place => place.Label, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(place => place.Label, StringComparer.OrdinalIgnoreCase);
		var shown = groups.Where(group => !places.TryGetValue(group.Label, out var place) || !place.Hidden);
		return sorted ? shown : shown.OrderBy(group => places.TryGetValue(group.Label, out var place) ? place.Index : int.MaxValue);
	}

	// The rows that share a value of a property, group by group. A row with several values, such as two tags, stands in each of their groups.
	private List<RowGroup> GroupRows(ViewProjection data, Page[] rows, string key, ViewGroupBy groupBy) {
		// The options of a choice give its groups their order and colour, and a group exists even when no row has its option.
		var groups = new List<RowGroup>();
		var byLabel = new Dictionary<string, RowGroup>(StringComparer.Ordinal);
		data.Schema.TryGetValue(key, out var schema);
		var mode = groupBy.GroupBy is { Type: JTokenType.String } text ? (string)text : null;
		foreach (var option in SchemaGroups(schema, mode))
			GroupOf(option);

		// Each row joins the group of each of its values. A row without a value joins the group of the rows that have none.
		var withoutValue = new RowGroup("No " + key, VisualColor.Default, string.Empty);
		foreach (var row in rows) {
			var values = GroupValues(row.Properties is not null && row.Properties.TryGetValue(key, out var property) ? property : null, schema, mode, groupBy).ToArray();
			if (values.Length == 0)
				withoutValue.Rows.Add(row);
			foreach (var value in values)
				GroupOf(value).Rows.Add(row);
		}

		// The groups stand in the order of the options or of first appearance, unless the view sorts them. Those without a value come first.
		var ordered = groupBy.Sort?.Type switch {
			"ascending" => groups.OrderBy(group => group.SortKey, StringComparer.OrdinalIgnoreCase).ToList(),
			"descending" => groups.OrderByDescending(group => group.SortKey, StringComparer.OrdinalIgnoreCase).ToList(),
			_ => groups
		};
		if (withoutValue.Rows.Count > 0)
			ordered.Insert(0, withoutValue);
		if (groupBy.HideEmptyGroups == true)
			ordered.RemoveAll(group => group.Rows.Count == 0);
		return ordered;

		// The group of a value, which is created at the first row that has the value.
		RowGroup GroupOf(RowGroup value) {
			if (byLabel.TryGetValue(value.Label, out var group))
				return group;
			byLabel[value.Label] = value;
			groups.Add(value);
			return value;
		}
	}

	// The groups that the schema of a property gives before any row is looked at: the options of a choice, or the groups of a status.
	private static IEnumerable<RowGroup> SchemaGroups(DataSourcePropertyConfig schema, string mode) => schema switch {
		SelectDataSourcePropertyConfig select => select.Select?.Options.ToEmptyIfNull().Select(option => Choice(option.Name, option.Color?.ToString())) ?? [],
		MultiSelectDataSourcePropertyConfig multi => multi.MultiSelect?.Options.ToEmptyIfNull().Select(option => Choice(option.Name, option.Color?.ToString())) ?? [],
		StatusDataSourcePropertyConfig status when mode == "group"
			=> status.Status?.Groups.ToEmptyIfNull().Select(group => Choice(group.Name, group.Color?.ToString())) ?? [],
		StatusDataSourcePropertyConfig status => status.Status?.Options.ToEmptyIfNull().Select(option => Choice(option.Name, option.Color?.ToString())) ?? [],
		_ => []
	};

	// The groups one value of a property puts its row in. Each kind of property is grouped as Notion groups it.
	private IEnumerable<RowGroup> GroupValues(PropertyValue property, DataSourcePropertyConfig schema, string mode, ViewGroupBy groupBy) {
		// A choice is its own group, a date and a number fall into the range the view asks for, and anything else is grouped by its text.
		switch (property) {
			case SelectPropertyValue { Select: not null } item:
				return [Choice(item.Select.Name, item.Select.Color?.ToString())];
			case MultiSelectPropertyValue item:
				return item.MultiSelect.ToEmptyIfNull().Where(option => option is not null).Select(option => Choice(option.Name, option.Color?.ToString()));
			case StatusPropertyValue { Status: not null } item:
				// A status is grouped by its option, or by the group of the schema that holds the option.
				var statusGroup = mode == "group"
					? (schema as StatusDataSourcePropertyConfig)?.Status?.Groups.ToEmptyIfNull()
						.FirstOrDefault(group => group.OptionIds.ToEmptyIfNull().Contains(item.Status.Id))
					: null;
				return [statusGroup is null ? Choice(item.Status.Name, item.Status.Color?.ToString()) : Choice(statusGroup.Name, statusGroup.Color?.ToString())];
			case CheckboxPropertyValue item:
				return [Choice(item.Checkbox ? "Checked" : "Unchecked", null)];
			case DatePropertyValue { Date.Start: not null } item:
				return [DateGroup(item.Date.Start.Value.DateTime, mode, groupBy.StartDayOfWeek)];
			case CreatedTimePropertyValue item when DateTime.TryParse(item.CreatedTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var created):
				return [DateGroup(created, mode, groupBy.StartDayOfWeek)];
			case LastEditedTimePropertyValue item when DateTime.TryParse(item.LastEditedTime, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var edited):
				return [DateGroup(edited, mode, groupBy.StartDayOfWeek)];
			case NumberPropertyValue { Number: not null } item:
				return [NumberGroup(item.Number.Value, groupBy)];
			case FormulaPropertyValue { Formula.Type: "number", Formula.Number: not null } item:
				return [NumberGroup(item.Formula.Number.Value, groupBy)];
			case FormulaPropertyValue { Formula.Type: "boolean", Formula.Boolean: not null } item:
				return [Choice(item.Formula.Boolean.Value ? "Checked" : "Unchecked", null)];
			case FormulaPropertyValue { Formula.Type: "date", Formula.Date.Start: not null } item:
				return [DateGroup(item.Formula.Date.Start.Value.DateTime, mode, groupBy.StartDayOfWeek)];
			default:
				// Everything else is grouped by its text, or by the first letter of it.
				return ValueTexts(property)
					.Select(value => mode == "alphabet_prefix" ? value[..1].ToUpperInvariant() : value)
					.Distinct()
					.Select(value => Choice(value, null));
		}
	}

	// The group of a choice, which sorts by its name.
	private static RowGroup Choice(string name, string color) => new(name ?? string.Empty, MapColor(color), name ?? string.Empty);

	// The group of a date: its day, its week, its month or its year. Notion's relative grouping (today, last week) depends on the day
	// the page is read, which a page written once cannot follow, so it is drawn by month.
	private static RowGroup DateGroup(DateTime date, string mode, int? startDayOfWeek) => mode switch {
		"day" => new RowGroup(date.ToString("d MMM yyyy", CultureInfo.InvariantCulture), VisualColor.Default, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
		"week" => WeekGroup(date.ToStartOfWeek(startDayOfWeek == 0 ? DayOfWeek.Sunday : DayOfWeek.Monday)),
		"year" => new RowGroup(date.ToString("yyyy", CultureInfo.InvariantCulture), VisualColor.Default, date.ToString("yyyy", CultureInfo.InvariantCulture)),
		_ => new RowGroup(date.ToString("MMM yyyy", CultureInfo.InvariantCulture), VisualColor.Default, date.ToString("yyyy-MM", CultureInfo.InvariantCulture))
	};

	private static RowGroup WeekGroup(DateTime start)
		=> new("Week of " + start.ToString("d MMM yyyy", CultureInfo.InvariantCulture), VisualColor.Default, start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

	// The group of a number: the number itself, or the range it falls in when the view groups by ranges. Groups of numbers sort as numbers.
	private static RowGroup NumberGroup(double number, ViewGroupBy groupBy) {
		// A range starts at a multiple of its size from the start the view gives.
		if (groupBy.RangeSize is > 0) {
			var size = groupBy.RangeSize.Value;
			var from = (groupBy.RangeStart ?? 0) + Math.Floor((number - (groupBy.RangeStart ?? 0)) / size) * size;
			return new RowGroup(FormatNumber(from) + " – " + FormatNumber(from + size), VisualColor.Default, SortableNumber(from));
		}
		return new RowGroup(FormatNumber(number), VisualColor.Default, SortableNumber(number));
	}

	// A number as text that sorts in the order of the numbers, for figures within a billion billions either side of zero.
	private static string SortableNumber(double number)
		=> (number + 1e18).ToString("0000000000000000000.000000", CultureInfo.InvariantCulture);

	private static string FormatNumber(double number) => number.ToString("#,0.##", CultureInfo.InvariantCulture);

	// The texts of a value, of which a value with several entries, such as people or relations, has several. An empty value has none.
	private IEnumerable<string> ValueTexts(PropertyValue property) {
		// Each kind of property tells its text in its own member. A relation is named by the title of the page it points to.
		IEnumerable<string> texts = property switch {
			TitlePropertyValue item => [Plain(item.Title)],
			RichTextPropertyValue item => [Plain(item.RichText)],
			UrlPropertyValue item => [item.Url],
			EmailPropertyValue item => [item.Email],
			PhoneNumberPropertyValue item => [item.PhoneNumber],
			SelectPropertyValue item => [item.Select?.Name],
			StatusPropertyValue item => [item.Status?.Name],
			MultiSelectPropertyValue item => item.MultiSelect.ToEmptyIfNull().Select(option => option?.Name),
			PeoplePropertyValue item => item.People.ToEmptyIfNull().Select(person => person?.Name),
			CreatedByPropertyValue item => [item.CreatedBy?.Name],
			LastEditedByPropertyValue item => [item.LastEditedBy?.Name],
			RelationPropertyValue item => item.Relation.ToEmptyIfNull().Where(reference => reference is not null)
				.Select(reference => TryGetResource(reference.Id, out var related) ? related.Title : reference.Id),
			FilesPropertyValue item => item.Files.ToEmptyIfNull().Select(file => file?.Name),
			NumberPropertyValue item => [item.Number is { } number ? FormatNumber(number) : null],
			CheckboxPropertyValue item => [item.Checkbox ? "Checked" : null],
			DatePropertyValue item => [item.Date?.Start?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)],
			CreatedTimePropertyValue item => [item.CreatedTime],
			LastEditedTimePropertyValue item => [item.LastEditedTime],
			UniqueIdPropertyValue item
				=> [item.UniqueId?.Number is { } id ? (string.IsNullOrEmpty(item.UniqueId.Prefix) ? string.Empty : item.UniqueId.Prefix + "-") + FormatNumber(id) : null],
			PlacePropertyValue item => [item.Place?.Name.ToNullWhenWhitespace() ?? item.Place?.Address],
			FormulaPropertyValue item => [item.Formula?.Type switch {
				"string" => item.Formula.String,
				"number" => item.Formula.Number is { } number ? FormatNumber(number) : null,
				"boolean" => item.Formula.Boolean == true ? "Checked" : null,
				"date" => item.Formula.Date?.Start?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
				_ => null
			}],
			RollupPropertyValue item => item.Rollup?.Type switch {
				"number" => [item.Rollup.Number is { } number ? FormatNumber(number) : null],
				"date" => [item.Rollup.Date?.Start?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)],
				"array" => item.Rollup.Array.ToEmptyIfNull().SelectMany(ValueTexts),
				_ => []
			},
			_ => []
		};
		return texts.Where(value => !string.IsNullOrWhiteSpace(value));
	}

	// The number of a value, for the kinds of property that hold one.
	private static double? ValueNumber(PropertyValue property) => property switch {
		NumberPropertyValue item => item.Number,
		FormulaPropertyValue { Formula.Type: "number" } item => item.Formula.Number,
		RollupPropertyValue { Rollup.Type: "number" } item => item.Rollup.Number,
		UniqueIdPropertyValue item => item.UniqueId?.Number,
		_ => null
	};

	// What a chart draws: its categories, and the figure of each series for each of them.
	private Chart MapChart(ViewProjection data, Page[] rows, ChartViewConfiguration chart) {
		// A number chart shows one figure for all the rows. A height, minimum or maximum the view does not give is not set.
		var type = chart.ChartType switch {
			"bar" => ChartType.Bar,
			"line" => ChartType.Line,
			"donut" => ChartType.Donut,
			"number" => ChartType.Number,
			_ => ChartType.Column
		};
		var measure = chart.YAxis ?? chart.Value ?? new ViewChartAggregation { Aggregator = "count" };
		var result = new Chart {
			Type = type,
			Caption = chart.Caption.ToNullWhenWhitespace(),
			Height = chart.Height is not null && ChartHeights.TryGetValue(chart.Height, out var height) ? height : 0,
			ShowDataLabels = chart.ShowDataLabels ?? false,
			ValueAxisMinimum = chart.YAxisMin ?? double.NaN,
			ValueAxisMaximum = chart.YAxisMax ?? double.NaN,
			Smooth = chart.SmoothLine ?? false,
			FillArea = chart.HideLineFillArea != true
		};
		if (type == ChartType.Number) {
			var figure = Aggregate(data, rows, chart.Value ?? measure);
			return result with { Figure = figure is { } value ? FormatNumber(value) + (IsPercentage(chart.Value ?? measure) ? "%" : string.Empty) : string.Empty };
		}

		// The categories are the groups of the property on the category axis. A category without rows is left out unless the view keeps it.
		var categoryKey = ColumnKey(data, chart.XAxis?.PropertyId ?? chart.XAxisPropertyId, chart.XAxis?.PropertyName);
		var categories = categoryKey is null
			? [new RowGroup("All", VisualColor.Default, string.Empty, rows)]
			: GroupRows(data, rows, categoryKey, chart.XAxis ?? new ViewGroupBy { PropertyId = chart.XAxisPropertyId });
		if (chart.HideEmptyGroups != false)
			categories.RemoveAll(category => category.Rows.Count == 0);

		// A chart that is split by another property has one series for each of that property's groups, and otherwise one series.
		var stackKey = chart.StackBy is null ? null : ColumnKey(data, chart.StackBy.PropertyId, chart.StackBy.PropertyName);
		var measureLabel = MeasureLabel(data, measure);
		var series = stackKey is null
			? [(Label: measureLabel, Color: MapColor(chart.ColorTheme), Rows: (Func<RowGroup, IEnumerable<Page>>)(category => category.Rows))]
			: GroupRows(data, rows, stackKey, chart.StackBy).Where(stack => stack.Rows.Count > 0).Select(stack => {
				var members = stack.Rows.ToHashSet();
				return (stack.Label, stack.Color, Rows: (Func<RowGroup, IEnumerable<Page>>)(category => category.Rows.Where(members.Contains)));
			}).ToList();
		var figures = series.Select(item => categories.Select(category => Aggregate(data, item.Rows(category).ToArray(), measure)).ToArray()).ToArray();

		// The view can order the categories by their names or by their totals.
		var order = Enumerable.Range(0, categories.Count);
		double Total(int category) => figures.Sum(values => values[category] ?? 0);
		order = chart.Sort switch {
			"x_ascending" => order.OrderBy(index => categories[index].SortKey, StringComparer.OrdinalIgnoreCase),
			"x_descending" => order.OrderByDescending(index => categories[index].SortKey, StringComparer.OrdinalIgnoreCase),
			"y_ascending" => order.OrderBy(Total),
			"y_descending" => order.OrderByDescending(Total),
			_ => order
		};
		var ordered = order.ToArray();
		figures = figures.Select(values => ordered.Select(index => values[index]).ToArray()).ToArray();

		// A cumulative line adds each figure to those before it.
		if (chart.Cumulative == true)
			foreach (var values in figures)
				for (var index = 1; index < values.Length; index++)
					values[index] = (values[index - 1] ?? 0) + (values[index] ?? 0);
		var titles = chart.AxisLabels ?? "none";
		return result with {
			Categories = ordered.Select(index => categories[index].Label).ToArray(),
			// A category without a figure has no number.
			Series = series.Select((item, index) => new Series {
				Label = item.Label,
				Color = item.Color,
				Values = figures[index].Select(figure => figure ?? double.NaN).ToArray()
			}).ToArray(),
			Stacked = stackKey is not null && chart.GroupStyle != "side_by_side",
			ShowLegend = stackKey is not null && chart.LegendPosition != "off" || type == ChartType.Donut && chart.LegendPosition != "off",
			CategoryAxisTitle = titles is "x_axis" or "both" ? categoryKey : null,
			ValueAxisTitle = titles is "y_axis" or "both" ? measureLabel : null
		};
	}

	// What an aggregation is called on an axis and in a legend, such as "Count" or "Sum of Hours".
	private static string MeasureLabel(ViewProjection data, ViewChartAggregation measure) {
		// Notion names an aggregation in lower case with underscores, such as percent_checked.
		var key = ColumnKey(data, measure.PropertyId, null);
		var name = (measure.Aggregator ?? "count").Replace('_', ' ');
		name = char.ToUpperInvariant(name[0]) + name[1..];
		return key is null ? name : name + " of " + key;
	}

	private static bool IsPercentage(ViewChartAggregation measure) => measure.Aggregator?.StartsWith("percent_", StringComparison.Ordinal) == true;

	// The figure an aggregation gives for some rows, or null when it has none, such as the average of no numbers.
	private double? Aggregate(ViewProjection data, Page[] rows, ViewChartAggregation measure) {
		// Counting the rows needs no property.
		var aggregator = measure.Aggregator ?? "count";
		var key = ColumnKey(data, measure.PropertyId, null);
		if (aggregator == "count" || key is null)
			return rows.Length;
		var values = rows.Select(row => row.Properties is not null && row.Properties.TryGetValue(key, out var property) ? property : null).ToArray();

		// The counts look at whether a value is there, and the calculations at its numbers.
		var texts = values.Select(value => ValueTexts(value).ToArray()).ToArray();
		var filled = texts.Count(value => value.Length > 0);
		var numbers = values.Select(ValueNumber).Where(number => number.HasValue).Select(number => number.Value).OrderBy(number => number).ToArray();
		var dates = values.Select(ValueDate).Where(date => date.HasValue).Select(date => date.Value).ToArray();
		return aggregator switch {
			"count_values" => texts.Sum(value => value.Length),
			"unique" => texts.SelectMany(value => value).Distinct().Count(),
			"empty" or "unchecked" => rows.Length - filled,
			"not_empty" or "checked" => filled,
			"percent_empty" or "percent_unchecked" => rows.Length == 0 ? null : Math.Round(100.0 * (rows.Length - filled) / rows.Length, 2),
			"percent_not_empty" or "percent_checked" => rows.Length == 0 ? null : Math.Round(100.0 * filled / rows.Length, 2),
			"sum" => numbers.Sum(),
			"average" => numbers.Length == 0 ? null : numbers.Average(),
			"median" => numbers.Length == 0 ? null : (numbers[(numbers.Length - 1) / 2] + numbers[numbers.Length / 2]) / 2,
			"min" => numbers.Length == 0 ? null : numbers[0],
			"max" => numbers.Length == 0 ? null : numbers[^1],
			"range" => numbers.Length == 0 ? null : numbers[^1] - numbers[0],
			"date_range" => dates.Length == 0 ? null : Math.Round((dates.Max() - dates.Min()).TotalDays, 2),
			_ => null
		};
	}

	// The date of a value, for the kinds of property that hold one.
	private static DateTimeOffset? ValueDate(PropertyValue property) => property switch {
		DatePropertyValue item => item.Date?.Start,
		FormulaPropertyValue { Formula.Type: "date" } item => item.Formula.Date?.Start,
		RollupPropertyValue { Rollup.Type: "date" } item => item.Rollup.Date?.Start,
		_ => null
	};

	#region Inner Types

	// What the views of one database are projected from: its columns, its pulled rows and the schema of its data source.
	private sealed class ViewProjection {

		public ViewProjection(VisualProperty[] columns, Page[] pages, IDictionary<string, DataSourcePropertyConfig> schema) {
			// A property is found by its name, and by its ID through the schema and through the values of the rows, which carry it as well.
			Columns = columns;
			Pages = pages;
			Schema = schema ?? new Dictionary<string, DataSourcePropertyConfig>();
			ColumnKeys = columns.Select(column => column.Key).ToHashSet(StringComparer.Ordinal);
			PagesByKey = pages.DistinctBy(RowKey).ToDictionary(RowKey);
			PropertyNames = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (var (name, id) in Schema.Select(pair => (pair.Key, pair.Value?.Id))
				.Concat(pages.SelectMany(page => page.Properties.ToEmptyIfNull()).Select(pair => (pair.Key, pair.Value?.Id))))
				if (!string.IsNullOrEmpty(id))
					PropertyNames.TryAdd(Uri.UnescapeDataString(id), name);
		}

		public VisualProperty[] Columns { get; }

		public HashSet<string> ColumnKeys { get; }

		public Page[] Pages { get; }

		public Dictionary<string, Page> PagesByKey { get; }

		public IDictionary<string, DataSourcePropertyConfig> Schema { get; }

		// The name of each property by its ID, written without URL escapes.
		public Dictionary<string, string> PropertyNames { get; }
	}

	// The rows that share a value, under the heading and colour of that value. The sort key orders groups whose headings do not.
	private sealed class RowGroup(string label, VisualColor color, string sortKey, IEnumerable<Page> rows = null) {

		public string Label { get; } = label;

		public VisualColor Color { get; } = color;

		public string SortKey { get; } = sortKey;

		public List<Page> Rows { get; } = rows?.ToList() ?? [];
	}

	#endregion
}
