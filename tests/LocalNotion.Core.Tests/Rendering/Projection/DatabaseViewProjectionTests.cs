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
using LocalNotion.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using File = System.IO.File;
using VisualColor = Sphere10.Framework.Web.VisualRenderer.Color;
using VisualDatabase = Sphere10.Framework.Web.VisualRenderer.Database;
using VisualFile = Sphere10.Framework.Web.VisualRenderer.File;
using VisualImage = Sphere10.Framework.Web.VisualRenderer.Image;
using VisualPage = Sphere10.Framework.Web.VisualRenderer.Page;

namespace LocalNotion.Core.Tests;

/// <summary>
/// The views of a database as the renderer's model holds them. Local Notion keeps a view as Notion describes it, and the projection decides what is drawn:
/// the rows of a view and their order, its columns, its groups, the figures of a chart and the views a dashboard places.
/// </summary>
[TestFixture]
[Category("Unit")]
[Parallelizable(ParallelScope.Children)]
public class DatabaseViewProjectionTests {

	/// <summary>A table shows the columns its view lists, in the view's order and with its widths, and leaves out the ones the view hides.</summary>
	[Test]
	public void ATableShowsTheColumnsOfItsViewWithTheirWidths() {
		// The view names one property by its name and one by its escaped ID, and hides a third.
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "All tasks", Type = ViewType.Table,
			Configuration = new TableViewConfiguration {
				WrapCells = true,
				Properties = [
					new ViewPropertyConfiguration { PropertyName = "Hours", Width = 90 },
					new ViewPropertyConfiguration { PropertyId = "%3AsId", Wrap = true },
					new ViewPropertyConfiguration { PropertyName = "Due", Visible = false },
					new ViewPropertyConfiguration { PropertyName = "Task", Width = 320 }
				]
			}
		});
		var view = fixture.Project().Views.Single();
		Assert.That(view.Layout, Is.EqualTo(ViewLayout.Table));
		Assert.That(view.Name, Is.EqualTo("All tasks"));
		Assert.That(view.WrapCells, Is.True);
		Assert.That(view.Columns.Select(column => column.Key), Is.EqualTo(new[] { "Hours", "Status", "Task" }));
		Assert.That(view.Columns.Select(column => column.Width), Is.EqualTo(new[] { 90, 0, 320 }));
		Assert.That(view.Columns.Select(column => column.Wrap), Is.EqualTo(new[] { false, true, false }));
		Assert.That(view.Rows, Is.Null, "A view whose pages were not read shows every row.");
	}

	/// <summary>A view shows the pages Notion returned for it, in that order, which is how its filter and its sorts reach the page.</summary>
	[Test]
	public void AViewShowsItsPagesInItsOrder() {
		// The view names its pages with dashes and one page that was never pulled.
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Open", Type = ViewType.Table,
			Rows = [fixture.Pages[2].Id, Guid.NewGuid().ToString(), fixture.Pages[0].Id]
		});
		var database = fixture.Project();
		var view = database.Views.Single();
		Assert.That(view.Rows, Is.EqualTo(new[] { Key(fixture.Pages[2]), Key(fixture.Pages[0]) }));
		Assert.That(database.Records.Select(row => row.Key), Is.EqualTo(fixture.Pages.Select(Key)), "The database keeps every row, and a view selects among them.");
		Assert.That(view.Columns, Is.Null, "A table that lists no columns shows them all.");
	}

	/// <summary>The column of the titles is marked, so that a card or a list line does not show the title of its row twice.</summary>
	[Test]
	public void TheTitleColumnIsMarked()
		=> Assert.That(new Fixture().Project().Properties.Where(column => column.Title).Select(column => column.Key), Is.EqualTo(new[] { "Task" }));

	/// <summary>A row carries what a card, an entry or a bar shows of its page: its title, its address and its cover.</summary>
	[Test]
	public void ARowCarriesItsPage() {
		var fixture = new Fixture();
		var row = fixture.Project().Records[0];
		Assert.That(row.Title, Is.EqualTo("Design"));
		Assert.That(row.Url, Is.Not.Empty);
		Assert.That(row.Cover, Is.EqualTo("https://example.com/cover-0.png"));
		Assert.That(row.Values, Has.Length.EqualTo(4));
	}

	/// <summary>A file of a property is a picture when its name ends as images do, which lets a view show it as a thumbnail or a cover.</summary>
	[Test]
	public void AFileOfAPropertyIsAPictureByItsName() {
		// One row holds a picture, a document, a picture named by its address and a file without a name.
		var fixture = new Fixture();
		fixture.Pages[0].Properties["Files"] = new FilesPropertyValue {
			Id = "fls",
			Files = [
				new ExternalFileWithName { Name = "Cover.WEBP", External = new() { Url = "https://example.com/a" } },
				new ExternalFileWithName { Name = "notes.txt", External = new() { Url = "https://example.com/b.png" } },
				new ExternalFileWithName { Name = "https://example.com/photo.jpg?size=2", External = new() { Url = "https://example.com/photo.jpg?size=2" } },
				new ExternalFileWithName { Name = null, External = new() { Url = "https://example.com/c.png" } }
			]
		};
		var database = fixture.Project();
		var files = (FilesValue)database.Records[0].Values[Array.FindIndex(database.Properties, column => column.Key == "Files")];

		// The name decides, not the address behind it.
		Assert.That(files.Files.Select(file => file.GetType()), Is.EqualTo(new[] { typeof(VisualImage), typeof(VisualFile), typeof(VisualImage), typeof(VisualFile) }));
		Assert.That(files.Files[0].FileName, Is.EqualTo("Cover.WEBP"));
	}

	/// <summary>The time Notion stamps on a row is a date with its time, in universal time as Notion sends it, and text that is no time stays text.</summary>
	[Test]
	public void TheTimeARowWasCreatedOrEditedIsADate() {
		// One row carries its creation time, the time of its last edit and an edit time that is no time.
		var fixture = new Fixture();
		fixture.Pages[0].Properties["Created"] = new CreatedTimePropertyValue { Id = "crt", CreatedTime = "2026-12-12T03:53:00.000Z" };
		fixture.Pages[0].Properties["Edited"] = new LastEditedTimePropertyValue { Id = "edt", LastEditedTime = "2026-12-12T14:14:00.000+10:00" };
		fixture.Pages[1].Properties["Edited"] = new LastEditedTimePropertyValue { Id = "edt", LastEditedTime = "soon" };
		var database = fixture.Project();
		VisualValue Cell(int row, string column) => database.Records[row].Values[Array.FindIndex(database.Properties, item => item.Key == column)];

		// Both times are dates that show their time, and the one written with an offset is the same moment in universal time.
		var created = ((DateValue)Cell(0, "Created")).Date;
		Assert.That(created.Start, Is.EqualTo(new DateTimeOffset(2026, 12, 12, 3, 53, 0, TimeSpan.Zero)));
		Assert.That(created.Time, Is.True);
		var edited = ((DateValue)Cell(0, "Edited")).Date;
		Assert.That(edited.Start, Is.EqualTo(new DateTimeOffset(2026, 12, 12, 4, 14, 0, TimeSpan.Zero)));
		Assert.That(edited.Start.Offset, Is.EqualTo(TimeSpan.Zero));
		Assert.That(Cell(1, "Edited"), Is.InstanceOf<TextValue>());
	}

	/// <summary>A number is written as its property says, and a chart or a sum still has the number itself.</summary>
	[TestCase("dollar", 1250.5, "$1,250.50")]
	[TestCase("dollar", -3d, "-$3.00")]
	[TestCase("euro", 8d, "€8.00")]
	[TestCase("yen", 1250.4, "¥1,250")]
	[TestCase("percent", 0.15, "15%")]
	[TestCase("percent", 0.125, "12.5%")]
	[TestCase("number_with_commas", 1234567.5, "1,234,567.5")]
	[TestCase("number", 1250.5, null)]
	[TestCase("a_format_of_tomorrow", 1250.5, null)]
	public void ANumberIsWrittenAsItsPropertySays(string format, double number, string expected) {
		var fixture = new Fixture();
		((NumberDataSourcePropertyConfig)fixture.Resource.Properties["Hours"]).Number = new NumberResponse { Format = format };
		((NumberPropertyValue)fixture.Pages[0].Properties["Hours"]).Number = number;
		var database = fixture.Project();
		var cells = database.Records.Select(row => (NumberValue)row.Values[Array.FindIndex(database.Properties, column => column.Key == "Hours")]).ToArray();
		Assert.That(cells[0].Number, Is.EqualTo(number));
		Assert.That(cells[0].Text, Is.EqualTo(expected));

		// A row without a number has no text.
		Assert.That(cells[3].Number, Is.NaN);
		Assert.That(cells[3].Text, Is.Null);
	}

	/// <summary>The card of a row keeps in view the part of its cover that the author chose on a card, counted from the top of the image.</summary>
	[Test]
	public void ARowCarriesThePositionOfItsCoverOnACard() {
		// Notion counts from the bottom of the image, and the banner of the page has a position of its own.
		var fixture = new Fixture();
		fixture.Pages[0].Format = new PageFormat { CoverPosition = 0.5, CardCoverPosition = 0.8 };
		fixture.Pages[1].Format = new PageFormat { CoverPosition = 0.3 };
		var rows = fixture.Project().Records;
		Assert.That(rows[0].CoverPosition, Is.EqualTo(0.2).Within(1e-9));
		Assert.That(rows[1].CoverPosition, Is.NaN);
		Assert.That(rows[2].CoverPosition, Is.NaN);
	}

	/// <summary>A board has a group for every option of the property it groups by, in the order and colour of the schema, before the rows without a value.</summary>
	[Test]
	public void ABoardGroupsItsRowsByTheOptionsOfTheSchema() {
		// The schema lists three options, of which no row has the last.
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Board", Type = ViewType.Board,
			Configuration = new BoardViewConfiguration {
				GroupBy = new ViewGroupBy { PropertyName = "Status" },
				Cover = new ViewCover { Type = "page_cover" }, CoverSize = "large", CoverAspect = "contain"
			}
		});
		var view = fixture.Project().Views.Single();
		Assert.That(view.Layout, Is.EqualTo(ViewLayout.Board));
		Assert.That(view.Groups.Select(group => group.Label), Is.EqualTo(new[] { "No Status", "To do", "Doing", "Done" }));
		Assert.That(view.Groups.Select(group => group.Color), Is.EqualTo(new[] { VisualColor.Default, VisualColor.Red, VisualColor.Blue, VisualColor.Green }));
		Assert.That(view.Groups[1].Rows, Is.EqualTo(new[] { Key(fixture.Pages[0]), Key(fixture.Pages[2]) }));
		Assert.That(view.Groups[2].Rows, Is.EqualTo(new[] { Key(fixture.Pages[1]) }));
		Assert.That(view.Groups[3].Rows, Is.Empty);
		Assert.That(view.Groups[0].Rows, Is.EqualTo(new[] { Key(fixture.Pages[3]) }));
		Assert.That(view.Card.Cover, Is.EqualTo(DatabaseCardCover.PageCover));
		Assert.That(view.Card.Size, Is.EqualTo(DatabaseCardSize.Large));
		Assert.That(view.Card.FitCover, Is.True);
		Assert.That(view.Columns.Select(column => column.Key), Is.EqualTo(new[] { "Task" }), "A card shows the title when its view lists no properties.");
	}

	/// <summary>A view can hide its empty groups and sort the rest.</summary>
	[Test]
	public void GroupsCanBeSortedAndEmptyOnesHidden() {
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Board", Type = ViewType.Board, Rows = fixture.Pages.Take(3).Select(page => page.Id).ToArray(),
			Configuration = new BoardViewConfiguration {
				GroupBy = new ViewGroupBy { PropertyName = "Status", HideEmptyGroups = true, Sort = new ViewGroupSort { Type = "descending" } }
			}
		});
		var view = fixture.Project().Views.Single();
		Assert.That(view.Groups.Select(group => group.Label), Is.EqualTo(new[] { "To do", "Doing" }));
	}

	/// <summary>
	/// The author of a board can drag its columns into an order and hide some, which only the private API tells. The groups follow
	/// that order, a hidden one is left out, and a group the arrangement does not name comes after those it names.
	/// </summary>
	[Test]
	public void GroupsFollowTheArrangementOfTheirAuthor() {
		// The author put "Done" first, hid the rows without a status and never touched "To do".
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Board", Type = ViewType.Board,
			Configuration = new BoardViewConfiguration { GroupBy = new ViewGroupBy { PropertyName = "Status" } },
			Format = new ViewFormat {
				Groups = [
					new ViewGroupFormat { Type = "select", Value = "Done" },
					new ViewGroupFormat { Type = "select", Hidden = true },
					new ViewGroupFormat { Type = "select", Value = "doing" }
				]
			}
		});
		var view = fixture.Project().Views.Single();
		Assert.That(view.Groups.Select(group => group.Label), Is.EqualTo(new[] { "Done", "Doing", "To do" }));
		Assert.That(view.Groups[1].Rows, Is.EqualTo(new[] { Key(fixture.Pages[1]) }));
	}

	/// <summary>A view that sorts its groups keeps that order, and still leaves out the groups its author hid.</summary>
	[Test]
	public void SortedGroupsKeepTheirSortAndStillHideWhatTheAuthorHid() {
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Board", Type = ViewType.Board,
			Configuration = new BoardViewConfiguration { GroupBy = new ViewGroupBy { PropertyName = "Status", Sort = new ViewGroupSort { Type = "ascending" } } },
			Format = new ViewFormat { Groups = [new ViewGroupFormat { Value = "To do" }, new ViewGroupFormat { Value = "Doing", Hidden = true }] }
		});
		var view = fixture.Project().Views.Single();
		Assert.That(view.Groups.Select(group => group.Label), Is.EqualTo(new[] { "No Status", "Done", "To do" }));
	}

	/// <summary>A gallery says where its cards take their cover from, and a cover from a files property names its column.</summary>
	[Test]
	public void AGalleryDescribesItsCards() {
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Cards", Type = ViewType.Gallery,
			Configuration = new GalleryViewConfiguration {
				Cover = new ViewCover { Type = "property", PropertyId = "hrs" }, CoverSize = "small", CardLayout = "compact",
				Properties = [new ViewPropertyConfiguration { PropertyName = "Task" }, new ViewPropertyConfiguration { PropertyName = "Status" }]
			}
		});
		var view = fixture.Project().Views.Single();
		Assert.That(view.Layout, Is.EqualTo(ViewLayout.Gallery));
		Assert.That(view.Card.Cover, Is.EqualTo(DatabaseCardCover.Column));
		Assert.That(view.Card.CoverColumn, Is.EqualTo("Hours"));
		Assert.That(view.Card.Size, Is.EqualTo(DatabaseCardSize.Small));
		Assert.That(view.Card.Compact, Is.True);
		Assert.That(view.Columns.Select(column => column.Key), Is.EqualTo(new[] { "Task", "Status" }));
	}

	/// <summary>A calendar and a timeline name the columns their dates come from, and a timeline its scale.</summary>
	[Test]
	public void ACalendarAndATimelineNameTheirDateColumns() {
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Calendar", Type = ViewType.Calendar,
			Configuration = new CalendarViewConfiguration { DatePropertyId = "due", ViewRange = "week", ShowWeekends = false }
		});
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Plan", Type = ViewType.Timeline,
			Configuration = new TimelineViewConfiguration {
				DatePropertyName = "Due", EndDatePropertyName = "Due", Preference = new ViewTimelinePreference { ZoomLevel = "quarter" },
				GroupBy = new ViewGroupBy { PropertyName = "Status", HideEmptyGroups = true }
			}
		});
		var views = fixture.Project().Views;
		Assert.That(views[0].Layout, Is.EqualTo(ViewLayout.Calendar));
		Assert.That(views[0].DateColumn, Is.EqualTo("Due"));
		Assert.That(views[0].WeekCalendar, Is.True);
		Assert.That(views[0].ShowWeekends, Is.False);
		Assert.That(views[1].Layout, Is.EqualTo(ViewLayout.Timeline));
		Assert.That(views[1].DateColumn, Is.EqualTo("Due"));
		Assert.That(views[1].EndDateColumn, Is.EqualTo("Due"));
		Assert.That(views[1].TimelineScale, Is.EqualTo(TimelineScale.Quarter));
		Assert.That(views[1].Groups.Select(group => group.Label), Is.EqualTo(new[] { "No Status", "To do", "Doing" }));
	}

	/// <summary>A chart is given its figures, which are counted here and not by the renderer.</summary>
	[Test]
	public void AChartCountsItsRowsByCategory() {
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "By status", Type = ViewType.Chart,
			Configuration = new ChartViewConfiguration {
				ChartType = "column", XAxis = new ViewGroupBy { PropertyName = "Status" }, YAxis = new ViewChartAggregation { Aggregator = "count" },
				AxisLabels = "both", Height = "large", ShowDataLabels = true, Caption = "Tasks by status"
			}
		});
		var chart = fixture.Project().Views.Single().Chart;
		Assert.That(chart.Type, Is.EqualTo(ChartType.Column));
		Assert.That(chart.Categories, Is.EqualTo(new[] { "No Status", "To do", "Doing" }), "A chart leaves out the categories without rows unless its view keeps them.");
		Assert.That(chart.Series.Single().Values, Is.EqualTo(new double[] { 1, 2, 1 }));
		Assert.That(chart.Series.Single().Label, Is.EqualTo("Count"));
		Assert.That(chart.CategoryAxisTitle, Is.EqualTo("Status"));
		Assert.That(chart.ValueAxisTitle, Is.EqualTo("Count"));
		Assert.That(chart.Caption, Is.EqualTo("Tasks by status"));
		Assert.That(chart.Height, Is.EqualTo(420));
		Assert.That(chart.ShowDataLabels, Is.True);
	}

	/// <summary>A chart can add up a number, split its bars by a second property, order its categories by their totals and run a cumulative total.</summary>
	[Test]
	public void AChartSumsStacksSortsAndAccumulates() {
		// Hours by status: To do has 3 + 5, Doing has 8 and the row without a status has none.
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Hours", Type = ViewType.Chart,
			Configuration = new ChartViewConfiguration {
				ChartType = "bar", XAxis = new ViewGroupBy { PropertyName = "Status" }, YAxis = new ViewChartAggregation { Aggregator = "sum", PropertyId = "hrs" },
				Sort = "y_descending"
			}
		});
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Running", Type = ViewType.Chart,
			Configuration = new ChartViewConfiguration {
				ChartType = "line", XAxis = new ViewGroupBy { PropertyName = "Task", Sort = new ViewGroupSort { Type = "ascending" } },
				YAxis = new ViewChartAggregation { Aggregator = "sum", PropertyId = "hrs" }, Cumulative = true, StackBy = new ViewGroupBy { PropertyName = "Status" }
			}
		});
		var views = fixture.Project().Views;
		var sum = views[0].Chart;
		Assert.That(sum.Type, Is.EqualTo(ChartType.Bar));
		Assert.That(sum.Categories, Is.EqualTo(new[] { "To do", "Doing", "No Status" }));
		Assert.That(sum.Series.Single().Values, Is.EqualTo(new double[] { 8, 8, 0 }));
		Assert.That(sum.Series.Single().Label, Is.EqualTo("Sum of Hours"));
		var running = views[1].Chart;
		Assert.That(running.Type, Is.EqualTo(ChartType.Line));
		Assert.That(running.Categories, Is.EqualTo(new[] { "Build", "Design", "Plan", "Test" }));
		Assert.That(running.Series.Select(series => series.Label), Is.EqualTo(new[] { "No Status", "To do", "Doing" }));
		Assert.That(running.Series[1].Values, Is.EqualTo(new double[] { 0, 3, 3, 8 }), "To do: Design has 3 hours and Test 5.");
		Assert.That(running.Stacked, Is.True);
		Assert.That(running.ShowLegend, Is.True);
	}

	/// <summary>A number chart shows one figure for all its rows.</summary>
	[Test]
	public void ANumberChartShowsOneFigure() {
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Total", Type = ViewType.Chart,
			Configuration = new ChartViewConfiguration { ChartType = "number", Value = new ViewChartAggregation { Aggregator = "average", PropertyId = "hrs" } }
		});
		var chart = fixture.Project().Views.Single().Chart;
		Assert.That(chart.Type, Is.EqualTo(ChartType.Number));
		Assert.That(chart.Figure, Is.EqualTo("5.33"), "The average of 3, 8 and 5.");
	}

	/// <summary>A dashboard places the views that are its widgets, and those views are marked so that they are not tabs of their own.</summary>
	[Test]
	public void ADashboardPlacesItsWidgets() {
		// One widget names a view that the database does not hold, which leaves its place out.
		var fixture = new Fixture();
		var dashboardID = Guid.NewGuid().ToString();
		var widgetID = Guid.NewGuid().ToString();
		fixture.AddView(new View {
			Id = dashboardID, Name = "Overview", Type = ViewType.Dashboard, DataSourceId = null,
			Configuration = new DashboardViewConfiguration {
				Rows = [
					new ViewDashboardRow {
						Height = 300,
						Widgets = [new ViewDashboardWidget { ViewId = widgetID, Width = 2 }, new ViewDashboardWidget { ViewId = Guid.NewGuid().ToString() }]
					},
					new ViewDashboardRow { Widgets = [new ViewDashboardWidget { ViewId = Guid.NewGuid().ToString() }] }
				]
			}
		});
		fixture.AddView(new View {
			Id = widgetID, Name = "Count", Type = ViewType.Chart, DashboardViewId = dashboardID,
			Configuration = new ChartViewConfiguration { ChartType = "number" }
		});
		var views = fixture.Project().Views;
		Assert.That(views[0].Layout, Is.EqualTo(ViewLayout.Dashboard));
		Assert.That(views[0].Dashboard, Has.Length.EqualTo(1));
		Assert.That(views[0].Dashboard[0].Height, Is.EqualTo(300));
		Assert.That(views[0].Dashboard[0].Widgets.Single().View, Is.EqualTo(views[1].Key));
		Assert.That(views[0].Dashboard[0].Widgets.Single().Width, Is.EqualTo(2));
		Assert.That(views[1].Widget, Is.True);
		Assert.That(views[1].Chart.Figure, Is.EqualTo("4"));
	}

	/// <summary>A view of a data source whose rows were not pulled is left out, since it has nothing to show.</summary>
	[Test]
	public void AViewOfAnotherDataSourceIsLeftOut() {
		var fixture = new Fixture();
		var primary = Guid.NewGuid().ToString();
		fixture.Database.DataSources = [new DataSourceReferenceResponse { DataSourceId = primary }];
		fixture.AddView(new View { Id = Guid.NewGuid().ToString(), Name = "Mine", Type = ViewType.Table, DataSourceId = primary.Replace("-", string.Empty) });
		fixture.AddView(new View { Id = Guid.NewGuid().ToString(), Name = "Other", Type = ViewType.Table, DataSourceId = Guid.NewGuid().ToString() });
		Assert.That(fixture.Project().Views.Select(view => view.Name), Is.EqualTo(new[] { "Mine" }));
	}

	/// <summary>A linked database holds no rows. It is drawn from the rows and the properties of the database that holds them, in the order of its own views.</summary>
	[Test]
	public void ALinkedDatabaseShowsTheRowsOfTheDatabaseThatHoldsThem() {
		var fixture = new Fixture();
		var linked = fixture.ProjectLinked(fixture.Pages[2].Id, fixture.Pages[0].Id);

		// Every row is known to the block, the view shows its two in its order, and the status has the options of the holder's schema.
		Assert.That(linked.Records.Select(row => row.Key), Is.EquivalentTo(fixture.Pages.Select(page => page.Id.Replace("-", ""))));
		Assert.That(linked.Views.Single().Rows, Is.EqualTo(new[] { fixture.Pages[2].Id.Replace("-", ""), fixture.Pages[0].Id.Replace("-", "") }));
		Assert.That(linked.Properties.Select(column => column.Key), Is.EqualTo(fixture.Project().Properties.Select(column => column.Key)));
	}

	/// <summary>
	/// A linked database of the website's own database stands on a page that visitors read, so it shows the pages that they may know of:
	/// no draft, no page tagged private and no page behind another sign-in, and never a credential.
	/// </summary>
	[Test]
	public void ALinkedDatabaseOfTheWebsiteShowsPublicPagesAlone() {
		// The rows are pages of the website: one public, one draft, one private and one behind a sign-in.
		var fixture = new Fixture();
		fixture.Repository.CMSDatabaseIdentifier = fixture.Resource.ID;
		CMSProperties Properties(CMSPageStatus status, string[] tags, string authentication)
			=> new() { PageType = CMSPageType.Page, Status = status, Tags = tags, Themes = [], Authentication = authentication };
		((LocalNotionPage)fixture.Repository.ResourceMap[fixture.Pages[0].Id]).CMSProperties = Properties(CMSPageStatus.Published, [], null);
		((LocalNotionPage)fixture.Repository.ResourceMap[fixture.Pages[1].Id]).CMSProperties = Properties(CMSPageStatus.Draft, [], null);
		((LocalNotionPage)fixture.Repository.ResourceMap[fixture.Pages[2].Id]).CMSProperties = Properties(CMSPageStatus.Published, [Constants.TagPrivate], null);
		((LocalNotionPage)fixture.Repository.ResourceMap[fixture.Pages[3].Id]).CMSProperties = Properties(CMSPageStatus.Published, [], "user:password");
		foreach (var page in fixture.Pages)
			page.Properties[Constants.AuthenticationPropertyName] = new RichTextPropertyValue { RichText = [Text("user:password")] };
		var linked = fixture.ProjectLinked(fixture.Pages.Select(page => page.Id).ToArray());

		Assert.That(linked.Records.Select(row => row.Key), Is.EqualTo(new[] { fixture.Pages[0].Id.Replace("-", "") }));
		Assert.That(linked.Views.Single().Rows, Is.EqualTo(new[] { fixture.Pages[0].Id.Replace("-", "") }));
		Assert.That(VisualMarkup.WriteContent([linked]), Does.Not.Contain("user:password"));
	}

	/// <summary>A view never shows the credentials of a CMS database, whatever its configuration lists.</summary>
	[Test]
	public void AViewOfACmsDatabaseOmitsAuthentication() {
		var fixture = new Fixture();
		fixture.Repository.CMSDatabaseIdentifier = fixture.Resource.ID;
		foreach (var page in fixture.Pages)
			page.Properties[Constants.AuthenticationPropertyName] = new RichTextPropertyValue { RichText = [Text("user:password")] };
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "All", Type = ViewType.Table,
			Configuration = new TableViewConfiguration {
				Properties = [
					new ViewPropertyConfiguration { PropertyName = "Task" }, new ViewPropertyConfiguration { PropertyName = Constants.AuthenticationPropertyName }
				],
				GroupBy = new ViewGroupBy { PropertyName = Constants.AuthenticationPropertyName }
			}
		});
		var database = fixture.Project();
		Assert.That(database.Views.Single().Columns.Select(column => column.Key), Is.EqualTo(new[] { "Task" }));
		Assert.That(database.Views.Single().Groups, Is.Empty);
		Assert.That(VisualMarkup.WriteContent([database]), Does.Not.Contain("user:password"));
	}

	/// <summary>A place is projected with its coordinates, which a map view marks.</summary>
	[Test]
	public void AMapNamesItsPlaceColumn() {
		var fixture = new Fixture();
		fixture.Pages[0].Properties["Where"] = new PlacePropertyValue {
			Id = "plc", Place = new PlacePropertyValue.PlaceInfo { Name = "Office", Address = "1 Main Street", Lat = -27.47, Lon = 153.02 }
		};
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Map", Type = ViewType.Map, Configuration = new MapViewConfiguration { MapBy = "plc" }
		});
		var database = fixture.Project();
		var view = database.Views.Single();
		Assert.That(view.Layout, Is.EqualTo(ViewLayout.Map));
		Assert.That(view.PlaceColumn, Is.EqualTo("Where"));
		var place = (PlaceValue)database.Records[0].Values[Array.FindIndex(database.Properties, column => column.Key == "Where")];
		Assert.That(place.Name, Is.EqualTo("Office"));
		Assert.That(place.Latitude, Is.EqualTo(-27.47));
		Assert.That(place.Longitude, Is.EqualTo(153.02));
	}

	/// <summary>A form is filled in where it was made, so it carries the address of its view. No other layout does.</summary>
	[Test]
	public void AFormCarriesTheAddressOfItsView() {
		var fixture = new Fixture();
		fixture.AddView(new View {
			Id = Guid.NewGuid().ToString(), Name = "Request", Type = ViewType.Form, Url = "https://www.notion.so/example/request",
			Configuration = new FormViewConfiguration()
		});
		fixture.AddView(new View { Id = Guid.NewGuid().ToString(), Name = "Unconfigured", Type = ViewType.Form, Url = "https://www.notion.so/example/plain" });
		fixture.AddView(new View { Id = Guid.NewGuid().ToString(), Name = "Grid", Type = ViewType.Table, Url = "https://www.notion.so/example/grid" });
		var views = fixture.Project().Views;
		Assert.That(views.Select(view => view.Layout), Is.EqualTo(new[] { ViewLayout.Form, ViewLayout.Form, ViewLayout.Table }));
		Assert.That(views.Select(view => view.Url), Is.EqualTo(new[] { "https://www.notion.so/example/request", "https://www.notion.so/example/plain", null }));
	}

	/// <summary>Every layout is drawn to HTML, with a tab for each view that is not a widget.</summary>
	[Test]
	public void EveryLayoutRendersToHtml() {
		// One view of each layout, of which the chart is a widget of the dashboard.
		var fixture = new Fixture();
		fixture.AddAViewOfEveryLayout();
		var html = new HtmlRenderer().Render(fixture.Document() with { Frame = false, ShowTitle = false }).Html;
		foreach (var name in new[] { "Grid view", "Kanban view", "Card view", "Plain list", "Month view", "Gantt view", "Request form", "Summary board" })
			Assert.That(html, Does.Contain(name));
		Assert.That(html, Does.Contain("Design").And.Contain("To do"));
	}

	/// <summary>A database without recorded views is drawn as the one table it always was.</summary>
	[Test]
	public void ADatabaseWithoutViewsIsOneTable() {
		var fixture = new Fixture();
		var database = fixture.Project();
		Assert.That(database.Views, Is.Empty);
		Assert.That(new HtmlRenderer().Render(fixture.Document() with { Frame = false, ShowTitle = false }).Html,
			Does.Contain("Design").And.Contain("<table"));
	}

	/// <summary>Writes the page of a database with a view of every layout, in the given theme, for review in a browser.</summary>
	[Test]
	[Explicit("Writes demonstration pages to disk for review in a browser.")]
	public void WriteTheDemonstrationPage([Values("default", "cms")] string theme) {
		// The page is written with its assets beside it, so that it opens from a folder.
		var fixture = new Fixture();
		fixture.AddAViewOfEveryLayout();
		var root = Environment.GetEnvironmentVariable("LOCALNOTION_DEMO_DIRECTORY")
			.ToNullWhenWhitespace() ?? Path.Combine(TestContext.CurrentContext.WorkDirectory, "render-demo");
		var directory = Path.Combine(root, "views-" + theme);
		var result = new HtmlRenderer().Render(
			fixture.Document() with { Themes = [theme] },
			new RenderOptions { Environment = RenderEnvironment.Offline, AssetBaseUrl = "assets", ThemeHosting = ThemeHosting.Local }
		);
		foreach (var asset in result.Assets) {
			var path = Path.Combine(directory, "assets", asset.RelativePath.Replace('/', Path.DirectorySeparatorChar));
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, asset.Content.ToArray());
		}
		Directory.CreateDirectory(directory);
		File.WriteAllText(Path.Combine(directory, "index.html"), result.Html);
		Assert.That(result.Html, Does.Contain("Kanban view"));
	}

	private static string Key(Page page) => Guid.Parse(page.Id).ToString("N");

	private static RichTextText Text(string value) => new() { PlainText = value, Text = new() { Content = value } };

	#region Inner Types

	/// <summary>A database of four tasks with a status, hours and a due date, held by a repository in memory.</summary>
	private sealed class Fixture {

		public Fixture() {
			// The schema lists the options of the status in the order of the board, and gives every property its ID.
			Repository = new FixtureRepository(new PathResolver(Path.GetTempPath(), new LocalNotionPathProfile()));
			Resource = new LocalNotionDatabase {
				ID = Guid.NewGuid().ToString(), Title = "Tasks", Name = "tasks",
				Properties = new Dictionary<string, DataSourcePropertyConfig> {
					["Task"] = new TitleDataSourcePropertyConfig { Id = "title", Name = "Task" },
					["Status"] = new SelectDataSourcePropertyConfig {
						Id = ":sId", Name = "Status",
						Select = new OptionWrapper<SelectOptionResponse> {
							Options = [
								new SelectOptionResponse { Id = "a", Name = "To do", Color = Sphere10.Framework.Web.Notion.V1.Color.Red },
								new SelectOptionResponse { Id = "b", Name = "Doing", Color = Sphere10.Framework.Web.Notion.V1.Color.Blue },
								new SelectOptionResponse { Id = "c", Name = "Done", Color = Sphere10.Framework.Web.Notion.V1.Color.Green }
							]
						}
					},
					["Hours"] = new NumberDataSourcePropertyConfig { Id = "hrs", Name = "Hours" },
					["Due"] = new DateDataSourcePropertyConfig { Id = "due", Name = "Due" }
				}
			};
			Database = new Database { Id = Resource.ID, Title = [Text("Tasks")] };
			Pages = [
				Task("Design", "To do", 3, new DateTimeOffset(2026, 3, 2, 0, 0, 0, TimeSpan.Zero)),
				Task("Build", "Doing", 8, new DateTimeOffset(2026, 3, 9, 0, 0, 0, TimeSpan.Zero)),
				Task("Test", "To do", 5, new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero)),
				Task("Plan", null, null, null)
			];

			// The repository holds the database, its rows as a graph and a rendered page for every row.
			Graph = new NotionObjectGraph { ObjectID = Database.Id, Children = Pages.Select(page => new NotionObjectGraph { ObjectID = page.Id }).ToArray() };
			Repository.ResourceMap[Resource.ID] = Resource;
			Repository.GraphMap[Resource.ID] = Graph;
			Repository.ObjectMap[Database.Id] = Database;
			foreach (var (row, index) in Pages.Select((row, index) => (row, index))) {
				var title = ((TitlePropertyValue)row.Properties["Task"]).Title.First().PlainText;
				var page = new LocalNotionPage { ID = row.Id, Title = title, Name = title.ToLowerInvariant(), Cover = $"https://example.com/cover-{index}.png" };
				page.Renders[RenderType.HTML] = new() { LocalPath = $"pages/{row.Id}/row.html", Slug = "row-" + row.Id };
				Repository.ResourceMap[row.Id] = page;
				Repository.ObjectMap[row.Id] = row;
			}
		}

		public FixtureRepository Repository { get; }

		public LocalNotionDatabase Resource { get; }

		public Database Database { get; }

		public Page[] Pages { get; }

		public NotionObjectGraph Graph { get; }

		/// <summary>Adds a view to the database, after the ones it has.</summary>
		public void AddView(View view) => Database.Views = [.. Database.Views ?? [], view];

		/// <summary>Adds one view of each layout, of which the chart is a widget of the dashboard.</summary>
		public void AddAViewOfEveryLayout() {
			// The dashboard and its chart name each other.
			var dashboardID = Guid.NewGuid().ToString();
			var chartID = Guid.NewGuid().ToString();
			AddView(new View { Id = Guid.NewGuid().ToString(), Name = "Grid view", Type = ViewType.Table });
			AddView(new View {
				Id = Guid.NewGuid().ToString(), Name = "Kanban view", Type = ViewType.Board,
				Configuration = new BoardViewConfiguration { GroupBy = new ViewGroupBy { PropertyName = "Status" } }
			});
			AddView(new View {
				Id = Guid.NewGuid().ToString(), Name = "Card view", Type = ViewType.Gallery,
				Configuration = new GalleryViewConfiguration {
					Cover = new ViewCover { Type = "page_cover" },
					Properties = [
						new ViewPropertyConfiguration { PropertyName = "Task" }, new ViewPropertyConfiguration { PropertyName = "Status" },
						new ViewPropertyConfiguration { PropertyName = "Hours" }
					]
				}
			});
			AddView(new View { Id = Guid.NewGuid().ToString(), Name = "Plain list", Type = ViewType.List, Configuration = new ListViewConfiguration() });
			AddView(new View {
				Id = Guid.NewGuid().ToString(), Name = "Month view", Type = ViewType.Calendar, Configuration = new CalendarViewConfiguration { DatePropertyName = "Due" }
			});
			AddView(new View {
				Id = Guid.NewGuid().ToString(), Name = "Gantt view", Type = ViewType.Timeline, Configuration = new TimelineViewConfiguration { DatePropertyName = "Due" }
			});
			AddView(new View {
				Id = Guid.NewGuid().ToString(), Name = "Request form", Type = ViewType.Form, Url = "https://www.notion.so/example/request",
				Configuration = new FormViewConfiguration()
			});
			AddView(new View {
				Id = dashboardID, Name = "Summary board", Type = ViewType.Dashboard,
				Configuration = new DashboardViewConfiguration { Rows = [new ViewDashboardRow { Widgets = [new ViewDashboardWidget { ViewId = chartID }] }] }
			});
			AddView(new View {
				Id = chartID, Name = "Status chart", Type = ViewType.Chart, DashboardViewId = dashboardID,
				Configuration = new ChartViewConfiguration { ChartType = "donut", XAxis = new ViewGroupBy { PropertyName = "Status" } }
			});
		}

		/// <summary>The page of the database as the renderer's model.</summary>
		public VisualPage Document() => new NotionRenderModelBuilder(Repository).Build(Resource, Graph, Repository.ObjectMap, Path.GetTempPath());

		/// <summary>The database as the renderer's model.</summary>
		public VisualDatabase Project() => (VisualDatabase)Document().Children.Single();

		/// <summary>A linked database of this database as the renderer's model. Its one view shows the given rows in their order.</summary>
		public VisualDatabase ProjectLinked(params string[] viewRows) {
			// The repository resolves the data source to the database that holds its rows, and the linked database has no rows of its own.
			var dataSourceID = Guid.NewGuid().ToString();
			Resource.PrimaryDataSourceID = dataSourceID;
			Repository.ResourceMap[dataSourceID] = Resource;
			var linked = new LocalNotionDatabase { ID = Guid.NewGuid().ToString(), Title = "Tasks", Name = "tasks-linked", LinkedDataSourceID = dataSourceID };
			var database = new Database {
				Id = linked.ID, Title = [Text("Untitled")], DataSources = [new DataSourceReferenceResponse { DataSourceId = dataSourceID }],
				Views = [new View { Id = Guid.NewGuid().ToString(), Name = "Linked", Type = ViewType.Table, DataSourceId = dataSourceID, Rows = viewRows }]
			};
			var graph = new NotionObjectGraph { ObjectID = linked.ID, Children = [] };
			Repository.ResourceMap[linked.ID] = linked;
			Repository.GraphMap[linked.ID] = graph;
			Repository.ObjectMap[linked.ID] = database;
			return (VisualDatabase)new NotionRenderModelBuilder(Repository).Build(linked, graph, Repository.ObjectMap, Path.GetTempPath()).Children.Single();
		}

		private static Page Task(string title, string status, double? hours, DateTimeOffset? due) {
			// A property without a value is still on the page, as Notion returns it.
			var options = new Dictionary<string, Sphere10.Framework.Web.Notion.V1.Color> {
				["To do"] = Sphere10.Framework.Web.Notion.V1.Color.Red, ["Doing"] = Sphere10.Framework.Web.Notion.V1.Color.Blue, ["Done"] = Sphere10.Framework.Web.Notion.V1.Color.Green
			};
			return new Page {
				Id = Guid.NewGuid().ToString(),
				Properties = new Dictionary<string, PropertyValue> {
					["Task"] = new TitlePropertyValue { Id = "title", Title = [Text(title)] },
					["Status"] = new SelectPropertyValue { Id = "%3AsId", Select = status is null ? null : new SelectOption { Name = status, Color = options[status] } },
					["Hours"] = new NumberPropertyValue { Id = "hrs", Number = hours },
					["Due"] = new DatePropertyValue { Id = "due", Date = due is null ? null : new Sphere10.Framework.Web.Notion.V1.Date { Start = due, IncludeTime = false } }
				}
			};
		}
	}

	#endregion
}
