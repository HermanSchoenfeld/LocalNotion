// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Runtime.CompilerServices;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core;

public class CMSHelper {



	public static bool IsCMSDatabase(LocalNotionDatabase database)
		=> database.Properties != null &&
		   database.Properties.ContainsKey(Constants.PageTypePropertyName) &&
		   database.Properties.ContainsKey(Constants.TitlePropertyName) &&
		   database.Properties.ContainsKey(Constants.PublishOnPropertyName) &&
		   database.Properties.ContainsKey(Constants.StatusPropertyName) &&
		   database.Properties.ContainsKey(Constants.ThemesPropertyName) &&
		   database.Properties.ContainsKey(Constants.SlugPropertyName) &&
		   database.Properties.ContainsKey(Constants.RootCategoryPropertyName) &&
		   database.Properties.ContainsKey(Constants.Category1PropertyName) &&
		   database.Properties.ContainsKey(Constants.Category2PropertyName) &&
		   database.Properties.ContainsKey(Constants.Category3PropertyName) &&
		   database.Properties.ContainsKey(Constants.Category4PropertyName) &&
		   database.Properties.ContainsKey(Constants.Category5PropertyName) &&
		   database.Properties.ContainsKey(Constants.TagsPropertyName) &&
		   database.Properties.ContainsKey(Constants.SummaryPropertyName) &&
		   database.Properties.ContainsKey(Constants.CreatedByPropertyName) &&
		   database.Properties.ContainsKey(Constants.CreatedOnPropertyName) &&
		   database.Properties.ContainsKey(Constants.EditedByPropertyName) &&
		   database.Properties.ContainsKey(Constants.EditedOnPropertyName) &&
		   database.Properties[Constants.ThemesPropertyName] is MultiSelectDataSourcePropertyConfig;

	public static bool IsCMSDatabase(DataSource dataSource)
		=> dataSource.Properties != null &&
		   dataSource.Properties.ContainsKey(Constants.PageTypePropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.TitlePropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.PublishOnPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.StatusPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.ThemesPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.SlugPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.RootCategoryPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.Category1PropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.Category2PropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.Category3PropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.Category4PropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.Category5PropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.TagsPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.SummaryPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.CreatedByPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.CreatedOnPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.EditedByPropertyName) &&
		   dataSource.Properties.ContainsKey(Constants.EditedOnPropertyName) &&
		   dataSource.Properties[Constants.ThemesPropertyName] is MultiSelectDataSourcePropertyConfig;

	public static bool IsCMSPage(Page page)
		=> page.Properties != null &&
		   page.Properties.ContainsKey(Constants.PageTypePropertyName) &&
		   page.Properties.ContainsKey(Constants.TitlePropertyName) &&
		   page.Properties.ContainsKey(Constants.PublishOnPropertyName) &&
		   page.Properties.ContainsKey(Constants.StatusPropertyName) &&
		   page.Properties.ContainsKey(Constants.ThemesPropertyName) &&
		   page.Properties.ContainsKey(Constants.SlugPropertyName) &&
		   page.Properties.ContainsKey(Constants.RootCategoryPropertyName) &&
		   page.Properties.ContainsKey(Constants.Category1PropertyName) &&
		   page.Properties.ContainsKey(Constants.Category2PropertyName) &&
		   page.Properties.ContainsKey(Constants.Category3PropertyName) &&
		   page.Properties.ContainsKey(Constants.Category4PropertyName) &&
		   page.Properties.ContainsKey(Constants.Category5PropertyName) &&
		   page.Properties.ContainsKey(Constants.TagsPropertyName) &&
		   page.Properties.ContainsKey(Constants.SummaryPropertyName) &&
		   page.Properties.ContainsKey(Constants.CreatedByPropertyName) &&
		   page.Properties.ContainsKey(Constants.CreatedOnPropertyName) &&
		   page.Properties.ContainsKey(Constants.EditedByPropertyName) &&
		   page.Properties.ContainsKey(Constants.EditedOnPropertyName) &&
		   page.Properties[Constants.ThemesPropertyName] is MultiSelectPropertyValue;

	public static bool IsPublicContent(LocalNotionPage page) 
		=> IsPublished(page) && page.CMSProperties.PageType != CMSPageType.Internal;

	/// <summary>Whether the page is Published and due, which a header, menu, footer or Internal page must be before the website uses it.</summary>
	public static bool IsPublished(LocalNotionPage page)
		=> page.CMSProperties != null 
			&& page.CMSProperties.Status == CMSPageStatus.Published 
			&& (page.CMSProperties.PublishOn == null || page.CMSProperties.PublishOn <= DateTime.UtcNow);

	public static bool IsFramingContent(LocalNotionPage page) 
		=> page.CMSProperties != null && IsFramingContent(page.CMSProperties.PageType);

	public static bool IsFramingContent(CMSPageType pageType) 
		=> pageType.IsIn(CMSPageType.Header, CMSPageType.NavBar, CMSPageType.Footer, CMSPageType.Internal);

	public static CMSProperties ParseCMSProperties(string pageName, Page page) {
		Guard.ArgumentNotNull(page, nameof(page));
		var result = new CMSProperties();
		ParseCMSProperties(pageName, page, result);
		return result;
	}

	public static CMSProperties ParseCMSPropertiesAsChildPage(string childPageName, Page childPage, LocalNotionPage parentPage) { 
		Guard.ArgumentNotNull(childPage, nameof(childPage));
		Guard.ArgumentNotNull(parentPage, nameof(parentPage));
		var result = new CMSProperties();
		ParseCMSPropertiesAsChildPage(childPageName, childPage, parentPage, result);
		return result;
	}

	public static CMSProperties ParseCMSProperties(string pageName, Page page, CMSProperties result) {
		Guard.ArgumentNotNull(page, nameof(page));

		page.ValidatePropertiesExist(
			Constants.PageTypePropertyName,
			Constants.TitlePropertyName,
			Constants.PublishOnPropertyName,
			Constants.StatusPropertyName,
			Constants.ThemesPropertyName,
			Constants.SlugPropertyName,
			Constants.RootCategoryPropertyName,
			Constants.Category1PropertyName,
			Constants.Category2PropertyName,
			Constants.Category3PropertyName,
			Constants.Category4PropertyName,
			Constants.Category5PropertyName,
			Constants.TagsPropertyName,
			Constants.SummaryPropertyName,
			Constants.CreatedByPropertyName,
			Constants.CreatedOnPropertyName,
			Constants.EditedByPropertyName,
			Constants.EditedOnPropertyName
		);

		result.PageType = Tools.Enums.ParseEnum<CMSPageType>(page.GetPropertyDisplayValue(Constants.PageTypePropertyName).ToValueWhenNullOrWhitespace(Tools.Enums.GetSerializableOrientedName(CMSPageType.Page)), false);
		result.PublishOn = page.GetPropertyDate(Constants.PublishOnPropertyName);
		result.Status = Tools.Parser.SafeParse(page.GetPropertyDisplayValue(Constants.StatusPropertyName), CMSPageStatus.Hidden);
		result.Themes = ((MultiSelectPropertyValue)page.Properties[Constants.ThemesPropertyName]).ToPlainTextValues().ToArray();
	
		var userCustomSlug= page.GetPropertyDisplayValue(Constants.SlugPropertyName);
		result.CustomSlug = !string.IsNullOrWhiteSpace(userCustomSlug) ? LocalNotionHelper.SanitizeSlug(userCustomSlug).TrimStart('/') : null;
		result.Root = page.GetPropertyDisplayValue(Constants.RootCategoryPropertyName)?.Trim().ToNullWhenWhitespace();
		result.Category1 = page.GetPropertyDisplayValue(Constants.Category1PropertyName)?.Trim().ToNullWhenWhitespace();
		result.Category2 = page.GetPropertyDisplayValue(Constants.Category2PropertyName)?.Trim().ToNullWhenWhitespace();
		result.Category3 = page.GetPropertyDisplayValue(Constants.Category3PropertyName)?.Trim().ToNullWhenWhitespace();
		result.Category4 = page.GetPropertyDisplayValue(Constants.Category4PropertyName)?.Trim().ToNullWhenWhitespace();
		result.Category5 = page.GetPropertyDisplayValue(Constants.Category5PropertyName)?.Trim().ToNullWhenWhitespace();
		result.Summary = !IsFramingContent(result.PageType) ? page.GetPropertyDisplayValue(Constants.SummaryPropertyName)?.Trim().ToNullWhenWhitespace() : string.Empty;
		// Keywords is optional so existing CMS databases keep their automatic metadata behavior.
		result.Keywords = ParseAuthoredKeywords(page);
		result.Tags = ((MultiSelectPropertyValue)page.Properties[Constants.TagsPropertyName]).MultiSelect.Select(x => x.Name).Select(x => x.Trim()).ToArray();
		result.Authentication = page.GetPropertyDisplayValue(Constants.AuthenticationPropertyName)?.Trim().ToNullWhenWhitespace();
		var pageTitle =page.GetTextTitle().ToValueWhenNullOrEmpty(Constants.DefaultResourceTitle);
			

		result.CustomSlug = CalculatePageSlug(pageTitle, result);
		
		// Process slug tokens if any
		if (result.CustomSlug != null)
			result.CustomSlug = ProcessSlugTokens(result.CustomSlug, page.Id, pageName, result);

		return result;
	}

	public static CMSProperties ParseCMSPropertiesAsChildPage(string childPageName, Page childPage, LocalNotionPage parentPage, CMSProperties result) {
		Guard.ArgumentNotNull(childPage, nameof(childPage));
		return InheritCMSProperties(childPage.Id, childPageName, childPage.GetTextTitle(), parentPage, result);
	}

	/// <summary>
	/// The website properties of a page that stands inside a page of the website, as its native child page does. It is a page of its own at the
	/// address of the page that holds it followed by its own name, and is published, categorised and protected as that page is.
	/// </summary>
	/// <param name="childPageID">The ID of the page inside.</param>
	/// <param name="childPageName">The name of the page inside, which the tokens of an address may name.</param>
	/// <param name="childPageTitle">The title of the page inside.</param>
	/// <param name="parentPage">The page of the website that holds it.</param>
	/// <param name="result">The properties to fill, or null for new ones.</param>
	public static CMSProperties InheritCMSProperties(string childPageID, string childPageName, string childPageTitle, LocalNotionPage parentPage, CMSProperties result = null) {
		Guard.ArgumentNotNull(parentPage, nameof(parentPage));
		Guard.Argument(parentPage.CMSProperties != null, nameof(parentPage), "No CMS properties were defined on parent page");

		result ??= new CMSProperties();
		var parentCMSProps = parentPage.CMSProperties;
		var pageTitle = childPageTitle.ToValueWhenNullOrEmpty(Constants.DefaultResourceTitle);
		result.PageType = CMSPageType.Page;
		result.PublishOn = parentCMSProps.PublishOn;
		result.Status = parentCMSProps.Status;
		//result.Themes = parentCMSProps.Themes; // NOTE: child pages from CMS pages should render using default template, since they are stand-alone pages (not sections, etc)
		result.CustomSlug = CalculateNestedPageSlug(parentCMSProps.PageType, parentCMSProps.CustomSlug, pageTitle);
		result.Root = parentCMSProps.Root;
		result.Category1 = parentCMSProps.Category1;
		result.Category2 = parentCMSProps.Category2;
		result.Category3 = parentCMSProps.Category3;
		result.Category4 = parentCMSProps.Category4;
		result.Category5 = parentCMSProps.Category5;
		result.Summary = null;
		result.Tags = parentCMSProps.Tags; // child pages inherit parent page tags
		result.Authentication = parentCMSProps.Authentication; // child pages inherit parent page authentication

		// Process slug tokens if any
		result.CustomSlug = ProcessSlugTokens(result.CustomSlug, childPageID, childPageName, result);
		return result;
	}

	/// <summary>
	/// The website properties of a row of a database that a page of the website shows. The row is a page of its own at the address of the page
	/// that shows the database, followed by the name of the database and the name of the row, and is published, categorised and protected as
	/// that page is.
	/// </summary>
	/// <param name="rowID">The ID of the row.</param>
	/// <param name="rowName">The name of the row, which the tokens of an address may name.</param>
	/// <param name="rowTitle">The title of the row.</param>
	/// <param name="databaseTitle">The title of the database.</param>
	/// <param name="holderPage">The page of the website that shows the database.</param>
	public static CMSProperties InheritCMSPropertiesAsDatabaseRow(string rowID, string rowName, string rowTitle, string databaseTitle, LocalNotionPage holderPage) {
		// Everything but the address is what a page inside the page has.
		var result = InheritCMSProperties(rowID, rowName, rowTitle, holderPage);
		var holder = holderPage.CMSProperties;
		var databaseSlug = CalculateNestedPageSlug(holder.PageType, holder.CustomSlug, databaseTitle.ToValueWhenNullOrEmpty(Constants.DefaultResourceTitle));
		result.CustomSlug = CalculateNestedPageSlug(CMSPageType.Page, databaseSlug, rowTitle.ToValueWhenNullOrEmpty(Constants.DefaultResourceTitle));
		result.CustomSlug = ProcessSlugTokens(result.CustomSlug, rowID, rowName, result);
		return result;
	}

	/// <summary>
	/// Finds the database whose row a page is, when a page of the website shows that database. The CMS database itself is no such database, and
	/// neither is one that a header, menu, footer or Internal page shows, because those pages frame the website and are no place on it.
	/// </summary>
	/// <param name="repository">The repository that holds the page.</param>
	/// <param name="row">The page.</param>
	/// <param name="database">The database whose row the page is.</param>
	/// <param name="holderPage">The page of the website that shows the database.</param>
	public static bool TryGetShownDatabase(ILocalNotionRepository repository, LocalNotionPage row, out LocalNotionDatabase database, out LocalNotionPage holderPage) {
		// A row names its data source as its parent, which the repository resolves to the database.
		database = null;
		holderPage = null;
		if (row.ParentResourceID == null || !repository.Resources.TryGet(row.ParentResourceID, out var parent) || parent is not LocalNotionDatabase found)
			return false;
		if (string.Equals(found.ID, repository.CMSDatabaseID, StringComparison.OrdinalIgnoreCase) || found.ParentResourceID == null)
			return false;
		if (!repository.Resources.TryGetPage(found.ParentResourceID, out var holder) || holder.CMSProperties == null || IsFramingContent(holder))
			return false;
		database = found;
		holderPage = holder;
		return true;
	}

	/// <summary>
	/// The website properties that a page takes from what holds it: a page inside a page of the website takes them from that page, and a row of
	/// a database that a page of the website shows takes them from that page and the name of the database.
	/// </summary>
	/// <param name="repository">The repository that holds the page and what holds it.</param>
	/// <param name="page">The page, with its parent, name and title.</param>
	/// <returns>The properties, or null for a page that neither stands inside a page of the website nor is such a row.</returns>
	public static CMSProperties InheritCMSProperties(ILocalNotionRepository repository, LocalNotionPage page) {
		if (page.ParentResourceID == null || !repository.Resources.TryGet(page.ParentResourceID, out var parent))
			return null;
		if (parent is LocalNotionPage { CMSProperties: not null } parentPage)
			return InheritCMSProperties(page.ID, page.Name, page.Title, parentPage);
		return TryGetShownDatabase(repository, page, out var database, out var holderPage)
			? InheritCMSPropertiesAsDatabaseRow(page.ID, page.Name, page.Title, database.Title, holderPage)
			: null;
	}

	public static string CalculatePageSlug(string pageTitle, CMSProperties cmsProperties)  {
		var calculatedSlug = cmsProperties.CustomSlug ?? CalculateSlug(cmsProperties.Categories);
		return cmsProperties.PageType switch {
			CMSPageType.Section => calculatedSlug + (calculatedSlug.Contains("#") == false ? "#{page_name}": string.Empty),
			CMSPageType.Header => calculatedSlug,
			CMSPageType.NavBar => calculatedSlug,
			CMSPageType.Footer => calculatedSlug,
			CMSPageType.Internal => calculatedSlug,
			_ => cmsProperties.CustomSlug ?? CalculateSlug(cmsProperties.Categories.Concat(pageTitle))
		};
	}

	public static string CalculateNestedPageSlug(CMSPageType pageType, string parentPageSlug, string childPageTitle) 
		// if parent is NOT a section and has anchor tag we treat it is an implicit "category" by simply replacing '#' with '/' 
		// if parent is a section and has anchor tag we ignore anchor tag
		// example: parent slug = /services#development   child slug = /services/development/mobile
		=> pageType switch  {
			CMSPageType.Section => $"{new string(parentPageSlug.TakeUntil(c => c == '#').ToArray())}/{Tools.Url.ToUrlSlug(childPageTitle, allowUnicode: true)}".TrimStart("/"),
			_ => $"{parentPageSlug.Replace("###", "#").Replace("##", "#").Replace('#', '/')}/{Tools.Url.ToUrlSlug(childPageTitle, allowUnicode: true)}".TrimStart("/")
		};

	/// <summary>
	/// Calculates a slug composed of the given component parts (will skip null or empty parts).
	/// </summary>
	/// <param name="parts"></param>
	/// <returns></returns>
	public static string CalculateSlug(IEnumerable<string> parts)
		=> LocalNotionHelper.SanitizeSlug(
		  	 parts
			 .Where(x => !string.IsNullOrEmpty(x))
			 .Select(part => Tools.Url.ToUrlSlug(part, allowUnicode: true))
			 .ToDelimittedString("/")
		);

	public static string ProcessSlugTokens(string slug, string pageID, string pageName, CMSProperties properties) 
		=> Tools.Text.FormatWithDictionary(
			slug,
			new Dictionary<string, object>() {
				["id"] = pageID,
				["page_name"] = pageName ?? string.Empty,
				["publish_on"] = properties.PublishOn,
				["status"] = Tools.Enums.GetSerializableOrientedName(properties.Status) ?? string.Empty,
				["custom_slug"] = properties.CustomSlug ?? string.Empty,
				["themes"] = (properties.Themes ?? Array.Empty<string>()).ToDelimittedString(", "),
				["root"] = properties.Root ?? string.Empty,
				["category1"] = properties.Category1 ?? string.Empty,
				["category2"] = properties.Category2 ?? string.Empty,
				["category3"] = properties.Category3 ?? string.Empty,
				["category4"] = properties.Category4 ?? string.Empty,
				["category5"] = properties.Category5 ?? string.Empty
			},
			true
		);

	internal static string[] ParseAuthoredKeywords(Page page) {
		return page.Properties.TryGetValue(Constants.KeywordsPropertyName, out var keywordProperty) && keywordProperty is RichTextPropertyValue keywords
			? (keywords.RichText?.ToPlainText() ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
			: null;
	}

}

