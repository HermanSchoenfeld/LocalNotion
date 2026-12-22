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
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework.Web.VisualRenderer;
using Sphere10.Framework;

namespace LocalNotion.Core;

public sealed partial class NotionRenderModelBuilder {

	// The sign Notion writes before an amount of each currency format, and whether the amount shows its hundredths.
	private static readonly Dictionary<string, (string Sign, bool Hundredths)> Currencies = new(StringComparer.Ordinal) {
		["dollar"] = ("$", true), ["australian_dollar"] = ("A$", true), ["canadian_dollar"] = ("CA$", true), ["singapore_dollar"] = ("SGD ", true),
		["euro"] = ("\u20AC", true), ["pound"] = ("\u00A3", true), ["yen"] = ("\u00A5", false), ["ruble"] = ("RUB ", true), ["rupee"] = ("\u20B9", true),
		["won"] = ("\u20A9", false), ["yuan"] = ("CN\u00A5", true), ["real"] = ("R$", true), ["lira"] = ("TRY ", true), ["rupiah"] = ("IDR ", true),
		["franc"] = ("CHF ", true), ["hong_kong_dollar"] = ("HK$", true), ["new_zealand_dollar"] = ("NZ$", true), ["krona"] = ("SEK ", true),
		["norwegian_krone"] = ("NOK ", true), ["mexican_peso"] = ("MX$", true), ["rand"] = ("ZAR ", true), ["new_taiwan_dollar"] = ("NT$", true),
		["danish_krone"] = ("DKK ", true), ["zloty"] = ("PLN ", true), ["baht"] = ("THB ", true), ["forint"] = ("HUF ", true), ["koruna"] = ("CZK ", true),
		["shekel"] = ("\u20AA", true), ["chilean_peso"] = ("CLP ", false), ["philippine_peso"] = ("\u20B1", true), ["dirham"] = ("AED ", true),
		["colombian_peso"] = ("COP ", true), ["riyal"] = ("SAR ", true), ["ringgit"] = ("MYR ", true), ["leu"] = ("RON ", true),
		["argentine_peso"] = ("ARS ", true), ["uruguayan_peso"] = ("UYU ", true), ["peruvian_sol"] = ("PEN ", true)
	};

	private object[] MapRichText(ProjectionContext context, IEnumerable<RichTextBase> text) {
		// Every run of the text becomes a string or one inline element.
		return (text ?? []).Where(item => item is not null).Select(Map).ToArray();

		// The content of one run, which is an equation, a mention or text inside the elements of its link and style.
		object Map(RichTextBase item) {
			switch (item) {
				case RichTextEquation equation:
					return new Sphere10.Framework.Web.VisualRenderer.Equation { Expression = equation.Equation?.Expression ?? string.Empty };
				case RichTextMention mention:
					return MapMention(context, mention);
				case RichTextText run:
					var content = run.Text?.Content ?? run.PlainText ?? string.Empty;
					var rawUrl = run.Text?.Link?.Url;
					return Styled(content, run.Annotations, ResolveRichTextUrl(context, rawUrl), !string.IsNullOrWhiteSpace(rawUrl) ? rawUrl : null);
				default:
					return item.PlainText ?? string.Empty;
			}
		}
	}

	// A text inside the elements that its annotations and link need, the link outermost and the colour innermost. A text without any
	// is the string itself. The plain text of the run goes on the outermost element.
	private static object Styled(string text, Annotations annotations, string url, string plainText) {
		object content = text;
		var color = MapColor(annotations?.Color);
		if (color != Sphere10.Framework.Web.VisualRenderer.Color.Default)
			content = new Highlight { Color = color, Content = [content] };
		if (annotations?.IsCode ?? false)
			content = new Code { Content = [content] };
		if (annotations?.IsUnderline ?? false)
			content = new Underline { Content = [content] };
		if (annotations?.IsStrikeThrough ?? false)
			content = new Strikethrough { Content = [content] };
		if (annotations?.IsItalic ?? false)
			content = new Italic { Content = [content] };
		if (annotations?.IsBold ?? false)
			content = new Bold { Content = [content] };
		if (url is not null)
			content = new Sphere10.Framework.Web.VisualRenderer.Link { Url = url, Content = [content] };
		if (plainText is null)
			return content;
		// A string cannot carry plain text, so a run whose link was not resolved keeps its plain text on a highlight of the default
		// colour, which draws as the string does.
		return content is InlineContainer container
			? container with { PlainText = plainText }
			: new Highlight { Content = [content], PlainText = plainText };
	}

	private object MapMention(ProjectionContext context, RichTextMention text) {
		var mention = text.Mention;
		if (mention is null)
			return string.Empty;
		return mention.Type switch {
			"database" when mention.Database is not null => Reference(context, mention.Database.Id, false),
			"page" when mention.Page is not null => Reference(context, mention.Page.Id, false),
			"user" when mention.User is not null => MapPerson(mention.User),
			"date" when mention.Date is not null => MapDate(mention.Date) with { PlainText = DateText(mention.Date) },
			_ => text.PlainText ?? string.Empty
		};
	}

	// A database, with one column for every property that its pages have, one row for every page, and the views Notion shows it through.
	private Sphere10.Framework.Web.VisualRenderer.Database MapDatabase(ProjectionContext context, Database databaseValue, NotionObjectGraph graph, bool isInline) {
		// The graph that the repository stores for the database replaces the given one when there is one. The pages among its children are the rows.
		LocalNotionResource databaseResource = null;
		if (context.Purpose == ProjectionPurpose.Html && TryGetResource(databaseValue.Id, out databaseResource)
			&& _repository.Graphs.TryGet(databaseResource.ID, out var storedGraph))
			graph = storedGraph;

		// A linked database shows the rows of the database that holds them, as that database has them now and with its properties.
		var shownDatabase = databaseResource as LocalNotionDatabase;
		var holder = shownDatabase;
		if (shownDatabase is { IsLinked: true } && TryGetResource(shownDatabase.LinkedDataSourceID, out var holding) && holding is LocalNotionDatabase other) {
			holder = other;
			if (_repository.Graphs.TryGet(other.ID, out var holderGraph))
				graph = holderGraph;
		}
		var pages = (graph.Children ?? []).Where(node => node is not null).Select(node => FindObject(context, node.ObjectID)).OfType<Page>().ToArray();
		// CMS authentication is hosting policy, never a public database column. An unregistered CMS keeps its policy.
		var cmsDatabaseID = context.Purpose == ProjectionPurpose.Html ? _repository.CMSDatabaseID ?? _repository.UnregisteredCMS?.Database : null;
		var ofCmsDatabase = !string.IsNullOrWhiteSpace(cmsDatabaseID) && NormalizeID(holder?.ID ?? databaseValue.Id) == NormalizeID(cmsDatabaseID);
		var omitAuthentication = ofCmsDatabase;

		// A linked database of the website's own database stands on a page of the website, so it shows what a visitor of that page may
		// know of: the pages that are published, are not tagged private and ask for no other sign-in than the page itself.
		if (ofCmsDatabase && !ReferenceEquals(holder, shownDatabase)) {
			var signIn = LocalNotionHelper.CalculateAuthentication(_repository, context.Resource);
			pages = pages.Where(pageValue => TryGetResource(pageValue.Id, out var held) && held is LocalNotionPage { CMSProperties: not null } row &&
				CMSHelper.IsPublicContent(row) && !CMSHelper.IsFramingContent(row) && !(row.CMSProperties.Tags ?? []).Contains(Constants.TagPrivate) &&
				(string.IsNullOrWhiteSpace(row.CMSProperties.Authentication) ||
					LocalNotionHelper.NormalizeAuthentication(row.CMSProperties.Authentication) == signIn)).ToArray();
		}
		var columns = pages.SelectMany(pageValue => pageValue.Properties ?? new Dictionary<string, PropertyValue>())
			.Where(pair => !omitAuthentication || pair.Key != Constants.AuthenticationPropertyName)
			.DistinctBy(pair => pair.Key).Select(pair => new Sphere10.Framework.Web.VisualRenderer.Property {
				Key = pair.Key,
				Label = pair.Key,
				Type = pair.Value?.Type.ToString() ?? "empty",
				Title = pair.Value is TitlePropertyValue
			}).ToArray();

		// Views are drawn, so plain text has none. What a view decides, such as its rows and groups, is decided here from what the pull
		// recorded, and the schema of the data source gives the choices their order and colour.
		var views = context.Purpose == ProjectionPurpose.Html
			? MapViews(new ViewProjection(columns, pages, holder?.Properties), databaseValue)
			: [];
		var needsContentImage = views.Any(view => view.Card?.Cover == DatabaseCardCover.PageContent);

		// A number is written as its property says: as money, as a percentage or with its thousands apart.
		var numberFormats = (holder?.Properties ?? new Dictionary<string, DataSourcePropertyConfig>())
			.Where(pair => pair.Value is NumberDataSourcePropertyConfig { Number.Format: not null })
			.ToDictionary(pair => pair.Key, pair => ((NumberDataSourcePropertyConfig)pair.Value).Number.Format, StringComparer.Ordinal);
		var databasePage = databaseResource as LocalNotionEditableResource;

		// A linked database without an icon of its own shows the icon of the database that it shows, as it takes its name.
		var hasOwnIcon = (shownDatabase?.Thumbnail?.Type ?? ThumbnailType.None) != ThumbnailType.None;
		if (shownDatabase is { IsLinked: true } && !ReferenceEquals(holder, shownDatabase) && !hasOwnIcon)
			databasePage = holder;

		// A database inside a page carries its own title and icon, and one that is the page has them on the page.
		return new Sphere10.Framework.Web.VisualRenderer.Database {
			SourceId = databaseValue.Id,
			ObjectType = "database",
			SourceType = "database",
			// A linked database that was given no name of its own goes by the name of what it shows, which the pull gave its resource.
			Title = !isInline ? string.Empty : shownDatabase is { IsLinked: true } ? shownDatabase.Title : Plain(databaseValue.Title),
			Icon = isInline && databasePage is not null ? MapThumbnail(databasePage, databasePage.Thumbnail, context.OutputDirectory) : null,
			Properties = columns,
			Records = pages.Select(pageValue => MapRow(context, pageValue, columns, numberFormats, needsContentImage)).ToArray(),
			Views = views,
			PlainText = string.Empty
		};
	}

	// One row of a database: the page itself, for the layouts that show a page as a card, an entry or a bar, and its value for every
	// property, in the order of the properties.
	private Record MapRow(
		ProjectionContext context, Page pageValue, Sphere10.Framework.Web.VisualRenderer.Property[] columns, IReadOnlyDictionary<string, string> numberFormats,
		bool withContentImage
	) {
		// Plain text shows the values alone.
		var metadata = Metadata(context, pageValue, pageValue.Id);
		var row = new Record {
			Id = metadata.Id,
			SourceId = metadata.SourceId,
			SourceType = metadata.SourceType,
			ObjectType = metadata.ObjectType,
			Key = RowKey(pageValue),
			Title = Plain(pageValue.Properties?.Values.OfType<TitlePropertyValue>().FirstOrDefault()?.Title),
			Values = columns.Select(column => pageValue.Properties is not null && pageValue.Properties.TryGetValue(column.Key, out var property)
				? MapValue(context, pageValue, property, 0) switch {
					NumberValue number when numberFormats.TryGetValue(column.Key, out var format) => number with { Text = NumberText(number.Number, format) },
					var value => value
				}
				: new EmptyValue()).ToArray()
		};
		if (context.Purpose != ProjectionPurpose.Html
			|| !TryResolveResourceUrl(context.Resource, pageValue.Id, RenderType.HTML, context.OutputDirectory, out var url, out var target))
			return row;

		// A page that the repository holds has an address, and can have an icon, a cover and images in its content.
		var page = target as LocalNotionEditableResource;
		return row with {
			Url = url,
			Icon = page is null ? null : MapThumbnail(page, page.Thumbnail, context.OutputDirectory),
			Cover = string.IsNullOrWhiteSpace(page?.Cover) ? null : ResolveUrl(page, page.Cover, context.OutputDirectory).ToNullWhenWhitespace(),
			// Notion counts the position of a cover from the bottom of the image and the renderer from its top.
			CoverPosition = pageValue.Format?.CardCoverPosition is { } coverPosition ? (1 - coverPosition).ClipTo(0, 1) : double.NaN,
			ContentImage = withContentImage && page is not null ? FirstContentImage(page, context.OutputDirectory) : null
		};
	}

	// The address of the first image in the content of a page, in reading order, or null for a page without one.
	private string FirstContentImage(LocalNotionEditableResource page, string outputDirectory) {
		// The stored graph of the page is walked depth first, which is the order a reader meets its blocks in.
		if (!_repository.Graphs.TryGet(page.ID, out var graph))
			return null;
		var pending = new Stack<NotionObjectGraph>((graph.Children ?? []).Reverse());
		for (var visited = 0; visited < MaximumContentImageSearch && pending.TryPop(out var node); visited++) {
			if (node is null)
				continue;
			if (_repository.Objects.TryGet(node.ObjectID, out var source) && source is ImageBlock image)
				return ResolveMediaUrl(page, image.Image, outputDirectory).ToNullWhenWhitespace();
			foreach (var child in (node.Children ?? []).Reverse())
				pending.Push(child);
		}
		return null;
	}

	// The value of one property of a page, as the cell of a database row shows it.
	private VisualValue MapValue(ProjectionContext context, Page pageValue, PropertyValue property, int depth) {
		// A rollup can hold values inside values, which the depth bounds.
		if (depth > MaximumDepth)
			return new UnsupportedValue { Diagnostic = "Property nesting exceeds the projection depth." };
		return property switch {
			null => new EmptyValue(),
			CheckboxPropertyValue item => new BooleanValue { Value = item.Checkbox },
			CreatedByPropertyValue item => new PeopleValue { People = item.CreatedBy is null ? [] : [MapPerson(item.CreatedBy)] },
			LastEditedByPropertyValue item => new PeopleValue { People = item.LastEditedBy is null ? [] : [MapPerson(item.LastEditedBy)] },
			CreatedTimePropertyValue item => MapInstant(item.CreatedTime),
			LastEditedTimePropertyValue item => MapInstant(item.LastEditedTime),
			DatePropertyValue item => new DateValue { Date = MapDate(item.Date) },
			EmailPropertyValue item => new LinkValue { Url = string.IsNullOrWhiteSpace(item.Email) ? null : "mailto:" + item.Email, Label = item.Email ?? string.Empty },
			FilesPropertyValue item => new FilesValue { Files = (item.Files ?? []).Select(file => MapFileValue(context, file)).ToArray() },
			FormulaPropertyValue item => new ComputedValue { Value = MapFormula(item.Formula) },
			MultiSelectPropertyValue item => new ChoiceValue {
				Choices = (item.MultiSelect ?? []).Where(option => option is not null)
					.Select(option => new Choice { Label = option.Name ?? string.Empty, Color = MapColor(option.Color) })
					.ToArray()
			},
			NumberPropertyValue item => new NumberValue { Number = item.Number ?? double.NaN },
			PeoplePropertyValue item => new PeopleValue { People = (item.People ?? []).Select(MapPerson).ToArray() },
			PhoneNumberPropertyValue item => Literal(item.PhoneNumber),
			RelationPropertyValue item => new ReferenceValue {
				References = (item.Relation ?? []).Where(reference => reference is not null)
					.Select(reference => this.Reference(context, reference.Id, true))
					.ToArray()
			},
			RichTextPropertyValue item => new TextValue { Content = MapRichText(context, item.RichText) },
			RollupPropertyValue item => new ComputedValue {
				Value = item.Rollup?.Type switch {
					"number" => new NumberValue { Number = item.Rollup.Number ?? double.NaN },
					"date" => new DateValue { Date = MapDate(item.Rollup.Date) },
					"array" => new CompoundValue { Values = (item.Rollup.Array ?? []).Select(value => MapValue(context, pageValue, value, depth + 1)).ToArray() },
					_ => new UnsupportedValue { Diagnostic = Diagnostic(item.Rollup) }
				}
			},
			SelectPropertyValue item => item.Select is null
				? new EmptyValue()
				: new ChoiceValue { Choices = [new Choice { Label = item.Select.Name ?? string.Empty, Color = MapColor(item.Select.Color) }] },
			StatusPropertyValue item => item.Status is null
				? new EmptyValue()
				: new ChoiceValue { Choices = [new Choice { Label = item.Status.Name ?? string.Empty, Color = MapColor(item.Status.Color?.ToString()) }] },
			TitlePropertyValue => new ReferenceValue { Block = true, References = [Reference(context, pageValue.Id, true)] },
			UrlPropertyValue item => new LinkValue {
				Url = context.Purpose == ProjectionPurpose.Text ? item.Url : ResolveUrl(context.Resource, item.Url, context.OutputDirectory),
				Label = item.Url ?? string.Empty
			},
			PlacePropertyValue item => item.Place is null
				? new EmptyValue()
				: new PlaceValue {
					Name = item.Place.Name ?? string.Empty,
					Address = item.Place.Address ?? string.Empty,
					Latitude = item.Place.Lat,
					Longitude = item.Place.Lon
				},
			UniqueIdPropertyValue item => ValueTexts(item).FirstOrDefault() is { } uniqueID ? Literal(uniqueID) : new EmptyValue(),
			VerificationPropertyValue item => item.Verification is null ? new EmptyValue() : Literal(item.Verification.State.ToString()),

			// A button does something in Notion and shows nothing on a page that is read.
			ButtonPropertyValue => new EmptyValue(),
			_ => new UnsupportedValue { Diagnostic = Diagnostic(property) }
		};
	}

	// The value of a formula. A boolean that the formula did not give is no value.
	private static VisualValue MapFormula(FormulaValue formula) => formula?.Type switch {
		"string" or "array" => Literal(formula.String),
		"number" => new NumberValue { Number = formula.Number ?? double.NaN },
		"boolean" => formula.Boolean is { } boolean ? new BooleanValue { Value = boolean } : new EmptyValue(),
		"date" => new DateValue { Date = MapDate(formula.Date) },
		_ => new UnsupportedValue { Diagnostic = Diagnostic(formula) }
	};

	// The media node of a file that a property holds, under the name that the property gives it. A picture is told from that name, so
	// that a view can show it as a thumbnail or as the cover of a card.
	private Media MapFileValue(ProjectionContext context, FileObjectWithName file) {
		var fileName = file?.Name ?? string.Empty;
		var url = context.Purpose == ProjectionPurpose.Text ? string.Empty : ResolveMediaUrl(context.Resource, file, context.OutputDirectory);
		return IsImageName(file?.Name)
			? new Image { FileName = fileName, Url = url }
			: new Sphere10.Framework.Web.VisualRenderer.File { FileName = fileName, Url = url };
	}

	// Whether the name of a file, which can be an address, ends as the files of an image type do.
	private static bool IsImageName(string name) {
		if (string.IsNullOrWhiteSpace(name))
			return false;
		var path = Uri.TryCreate(name, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" ? address.AbsolutePath : name.Split('?', '#')[0];
		return Tools.FileSystem.TryGetMimeType(path, out var mimeType) && mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
	}

	// A number as Notion writes it under the format of its property, or null for one that is written plainly. Money has the sign of its
	// currency and its hundredths, a percentage counts hundredths, and both keep their thousands apart.
	private static string NumberText(double value, string format) {
		if (!double.IsFinite(value) || Math.Abs(value) >= 1e15)
			return null;
		var amount = (decimal)value;
		var culture = CultureInfo.InvariantCulture;
		var sign = amount < 0 ? "-" : string.Empty;
		return format switch {
			"number_with_commas" => amount.ToString("#,0.############", culture),
			"percent" => (amount * 100).ToString("0.############", culture) + "%",
			_ when Currencies.TryGetValue(format ?? string.Empty, out var currency)
				=> sign + currency.Sign + Math.Abs(amount).ToString(currency.Hundredths ? "#,0.00" : "#,0", culture),
			_ => null
		};
	}

	private static TextValue Literal(string text) => new() { Content = [text ?? string.Empty] };

	// The time that Notion stamps on a page, as a date with its time. Notion sends it in universal time. Text that is no time stays text.
	private static VisualValue MapInstant(string value)
		=> DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant)
			? new DateValue { Date = new() { Start = instant, Time = true } }
			: Literal(value);

	// The person of the renderer that has the name and the email address of a Notion user.
	private static Sphere10.Framework.Web.VisualRenderer.Person MapPerson(User userValue)
		=> new() { Name = userValue?.Name ?? string.Empty, Email = userValue?.Person?.Email };

	// The date of the renderer that has the start, the end, the time zone and the time flag of a Notion date. An end or a start that the
	// date does not have is the minimum, which the renderer reads as not set.
	private static Sphere10.Framework.Web.VisualRenderer.Date MapDate(Sphere10.Framework.Web.Notion.V1.Date dateValueValue)
		=> dateValueValue is null
			? null
			: new() {
				Start = dateValueValue.Start ?? DateTimeOffset.MinValue,
				End = dateValueValue.End ?? DateTimeOffset.MinValue,
				TimeZone = dateValueValue.TimeZone,
				Time = dateValueValue.IncludeTime
			};

	private static string PersonText(User userValue)
		=> !string.IsNullOrWhiteSpace(userValue?.Name) ? $"{userValue.Name} <{userValue.Person?.Email}>" : userValue?.Person?.Email ?? string.Empty;

	private static string PlainText(IEnumerable<RichTextBase> text) => string.Concat((text ?? []).Select(item => item switch {
		RichTextText run => !string.IsNullOrWhiteSpace(run.Text?.Link?.Url) ? run.Text.Link.Url : run.Text?.Content ?? run.PlainText ?? string.Empty,
		RichTextEquation equation => equation.Equation?.Expression ?? string.Empty,
		RichTextMention mention => mention.Mention?.Type switch {
			"page" when mention.Mention.Page is not null => Environment.NewLine,
			"database" when mention.Mention.Database is not null => Environment.NewLine,
			"user" when mention.Mention.User is not null => PersonText(mention.Mention.User),
			"date" when mention.Mention.Date is not null => DateText(mention.Mention.Date),
			null => string.Empty,
			_ => mention.PlainText ?? string.Empty
		},
		_ => item?.PlainText ?? string.Empty
	}));

	private static string DateText(Sphere10.Framework.Web.Notion.V1.Date dateValueValue) {
		if (dateValueValue is null)
			return string.Empty;
		var start = dateValueValue.Start is null ? "Empty" : $"{dateValueValue.Start:yyyy-MM-dd HH:mm zzz}";
		return dateValueValue.End is null ? start : $"{start} - {dateValueValue.End:yyyy-MM-dd HH:mm zzz}";
	}
}
