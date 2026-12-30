// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Sphere10.Framework.Web.Notion.V1;
using Sphere10.Framework;

namespace LocalNotion.Core;

public class LocalNotionHelper {
	
	public static bool TryCovertObjectIdToGuid(string objectID, out Guid guid)
		=> Guid.TryParse(objectID, out guid);

	public static bool IsValidObjectID(string objectID) => TryCovertObjectIdToGuid(objectID, out _);

	public static Guid ObjectIdToGuid(string objectID)
		=> TryCovertObjectIdToGuid(objectID, out var guid) ? guid : throw new ArgumentException($"Not a validly formatted object ID '{objectID}'", nameof(objectID));

	public static string ObjectGuidToId(Guid guid)
		=> guid.ToString().Trim("{}".ToCharArray());

	public static string SanitizeObjectID(string objectID) => ObjectGuidToId(ObjectIdToGuid(objectID));

	public static bool TryParseNotionFileUrl(string url, out string resourceID, out string filename) {
		resourceID = filename = null;
		if (!Tools.Url.TryParse(url, out var protocol, out var port, out var host, out var path, out var queryString))
			return false;

		if (!host.Contains("amazonaws") && !host.Contains("secure.notion-static.com"))
			return false;

		var splits = path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (splits.Length != 3)
			return false;

		if (!Guid.TryParse(splits[1], out _))
			return false;

		resourceID = splits[1];
		filename = Uri.UnescapeDataString(splits[2]);
		if (!Tools.FileSystem.IsWellFormedFileName(filename))
			filename = "LN_"+Guid.Parse(resourceID).ToStrictAlphaString();
		
		return true;
	}

	public static LocalNotionPage ParsePage(Page notionPage) {
		var result = new LocalNotionPage();
		ParsePage(notionPage, result);
		return result;
	}

	public static void ParsePage(Page notionPage, LocalNotionPage localNotionPage) {
		localNotionPage.ID = notionPage.Id;
		localNotionPage.LastSyncedOn = DateTime.UtcNow;
		localNotionPage.LastEditedOn = notionPage.LastEditedTime;
		localNotionPage.CreatedOn = notionPage.CreatedTime;
		localNotionPage.Title = notionPage.GetTextTitle().ToValueWhenNullOrEmpty(Constants.DefaultResourceTitle);
		localNotionPage.Name = CalculatePageName(notionPage.Id, localNotionPage.Title); // note: this is made unique by SyncOrchestratorBase
		localNotionPage.Cover = notionPage.Cover != null ? ParseCoverUrl(notionPage.Cover, out _) : null;
		localNotionPage.Keywords = Array.Empty<string>();
		if (notionPage.Icon != null) {
			localNotionPage.Thumbnail = new() {
				Type = notionPage.Icon switch {
					null => ThumbnailType.None,
					EmojiPageIcon => ThumbnailType.Emoji,
					FilePageIcon => ThumbnailType.Image,
					ExternalPageIcon => ThumbnailType.Image,
					CustomEmojiPageIcon => ThumbnailType.Image,
					IconPageIcon => ThumbnailType.Image,
					_ => throw new ArgumentOutOfRangeException()
				},

				Data = notionPage.Icon switch {
					EmojiPageIcon emojiPageIcon => emojiPageIcon.Emoji,
					FilePageIcon filePageIcon => filePageIcon.File.Url,
					ExternalPageIcon externalPageIcon => externalPageIcon.External.Url,
					CustomEmojiPageIcon customEmojiPageIcon => customEmojiPageIcon.CustomEmoji.Url,
					IconPageIcon iconPageIcon => iconPageIcon.GetIconUrl(),
					_ => throw new ArgumentOutOfRangeException()
				}
			};
		} else localNotionPage.Thumbnail = LocalNotionThumbnail.None;

	}
	
	public static LocalNotionDatabase ParseDatabase(Database notionDatabase, DataSource notionPrimaryDataSource) {
		var result = new LocalNotionDatabase();
		ParseDatabase(notionDatabase, notionPrimaryDataSource, result);
		return result;
	}

	public static void ParseDatabase(Database notionDatabase, DataSource notionPrimaryDataSource, LocalNotionDatabase localNotionDatabase) {
		localNotionDatabase.ID = notionDatabase.Id;
		localNotionDatabase.LastSyncedOn = DateTime.UtcNow;
		localNotionDatabase.LastEditedOn = notionDatabase.LastEditedTime;
		localNotionDatabase.CreatedOn = notionDatabase.CreatedTime;
		localNotionDatabase.Title = notionDatabase.GetTextTitle().ToValueWhenNullOrEmpty(Constants.DefaultResourceTitle);
		localNotionDatabase.Name = CalculatePageName(notionDatabase.Id, localNotionDatabase.Title); // note: this is made unique by SyncOrchestratorBase
		localNotionDatabase.Cover = notionDatabase.Cover != null ? ParseCoverUrl(notionDatabase.Cover, out _) : null;
		localNotionDatabase.Keywords = Array.Empty<string>();
		if (notionPrimaryDataSource.Icon != null) {
			localNotionDatabase.Thumbnail = new() {
				Type = notionDatabase.Icon switch {
					null => ThumbnailType.None,
					EmojiPageIcon => ThumbnailType.Emoji,
					FilePageIcon => ThumbnailType.Image,
					ExternalPageIcon => ThumbnailType.Image,
					CustomEmojiPageIcon => ThumbnailType.Image,
					IconPageIcon => ThumbnailType.Image,
					_ => throw new ArgumentOutOfRangeException()
				},

				Data = notionPrimaryDataSource.Icon switch {
					EmojiPageIcon emojiPageIcon => emojiPageIcon.Emoji,
					FilePageIcon filePageIcon => filePageIcon.File.Url,
					ExternalPageIcon externalPageIcon => externalPageIcon.External.Url,
					CustomEmojiPageIcon customEmojiPageIcon => customEmojiPageIcon.CustomEmoji.Url,
					IconPageIcon iconPageIcon => iconPageIcon.GetIconUrl(),
					_ => throw new ArgumentOutOfRangeException()
				}
			};
		} else localNotionDatabase.Thumbnail = LocalNotionThumbnail.None;
		localNotionDatabase.PrimaryDataSourceID = notionDatabase.DataSources?.FirstOrDefault()?.DataSourceId;
		localNotionDatabase.Description = notionPrimaryDataSource.Description.ToPlainText();
		var properties = notionPrimaryDataSource.Properties.Reverse().ToList();
		MoveToBeginning<TitleProperty>(properties);
		MoveToEnd<LastEditedByProperty>(properties);
		MoveToEnd<LastEditedTimeProperty>(properties);
		MoveToEnd<CreatedByProperty>(properties);
		MoveToEnd<CreatedTimeProperty>(properties);
		//notionDatabase.Properties = properties.ToDictionary();
		localNotionDatabase.Properties = properties.ToDictionary();

		void MoveToBeginning<T>(List<KeyValuePair<string, DataSourcePropertyConfig>> list) where T : Property {
			var ix = list.FindIndex(x => x.Value is T);
			if (ix >= 0) {
				var item = list[ix];
				list.RemoveAt(ix);
				list.Insert(0, item);
			}
		}

		void MoveToEnd<T>(List<KeyValuePair<string, DataSourcePropertyConfig>> list) where T : Property {
			var ix = list.FindIndex(x => x.Value is T);
			if (ix >= 0) {
				var item = list[ix];
				list.RemoveAt(ix);
				list.Add(item);
			}
		}
	}

	public static string ParseCoverUrl(IPageCover cover, out string fileName) {
		fileName = Constants.DefaultResourceTitle;
		return cover switch {
			FilePageCover fileCover => TryParseNotionFileUrl(fileCover.File.Url, out _, out fileName) ? fileCover.File.Url : fileCover.File.Url,
			ExternalPageCover externalCover => externalCover.External.Url,
			_ => throw new ArgumentOutOfRangeException(nameof(cover), cover, null)
		};
	}

	public static string ParseFileUrl(FileObject notionFile, out string fileName) {
		fileName = Constants.DefaultResourceTitle;
		return notionFile switch {
			UploadedFile uploadedFile => TryParseNotionFileUrl(uploadedFile.File.Url, out _, out fileName) ? uploadedFile.File.Url : uploadedFile.File.Url,
			ExternalFile externalFile => externalFile.External.Url,
			_ => throw new ArgumentOutOfRangeException(nameof(notionFile), notionFile, null)
		};
	}

	public static string ParseFileUrl(FileObjectWithName notionFile, out string fileName) {
		fileName = notionFile.Name;
		return notionFile switch {
			UploadedFileWithName uploadedFileWithName => TryParseNotionFileUrl(uploadedFileWithName.File.Url, out _, out _) ? uploadedFileWithName.File.Url : uploadedFileWithName.File.Url,
			ExternalFileWithName externalFileWithName => externalFileWithName.External.Url,
			_ => throw new ArgumentOutOfRangeException(nameof(notionFile), notionFile, null)
		};
	}

	public static string ExtractDefaultPageSummary(NotionObjectGraph pageGraph, IDictionary<string, IObject> pageObjects) {
		// Preserve native run adjacency and ignore blank paragraphs before selecting the introduction.
		var introduction =
			pageGraph
				.VisitAll()
				.Select(x => pageObjects[x.ObjectID])
				.OfType<ParagraphBlock>()
				.Select(x => NormalizeMetadataWhitespace(VisibleRichText(x.Paragraph?.RichText)))
				.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
		if (introduction == null)
			return null;

		// A dot in .NET, ASP.NET, Node.js or a version is not a sentence boundary.
		var summary = FirstMetadataSentence(introduction);
		return summary.Length > 280 ? summary.Truncate(279) : summary;
	}

	public static string[] ExtractDefaultPageKeywords(NotionObjectGraph pageGraph, IDictionary<string, IObject> pageObjects) {
		// SEO uses authored visible labels; the export text renderer deliberately retains link destinations.
		var text = pageGraph.VisitAll().Select(x => MetadataBlockText(pageObjects[x.ObjectID]))
			.Select(NormalizeMetadataWhitespace).Where(x => !string.IsNullOrWhiteSpace(x));
		return RakeAlgorithm.Run(text, minCharLength: 2).Select(x => x.Key).Take(10).ToArray();
	}

	public static void PopulateDefaultPageSummary(LocalNotionPage page, NotionObjectGraph pageGraph, IDictionary<string, IObject> pageObjects) {
		// A saved CMS summary, including the empty framing summary, takes precedence over derivation.
		if (page.CMSProperties is { Summary: null })
			page.CMSProperties.Summary = ExtractDefaultPageSummary(pageGraph, pageObjects);
	}

	public static string SanitizeSlug(string slug) {
		return
			slug
				.Trim()
				.TrimStart('/')
				.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Select(part => Tools.Url.ToUrlSlug(part, allowUnicode: true))
				.ToDelimittedString("/");
	}

	//public static string SanitizeSlug(string slug) {
	//	slug ??= string.Empty;
	//	if (!slug.StartsWith("/"))
	//		slug = "/" + slug;
	//	return slug;
	//}

	/// <summary>
	/// This calculates a UUID ID of a Page property so that it can be stored in the Local Notion Objects database. This is needed
	/// because Notion does not use UUID's for Page properties.
	/// </summary>
	/// <remarks>The algorithm used is: Guid.Parse( Blake2b_128( ToGuidBytes(PageID) ++ ToAsciiEncodedBytes(PropertyID) ) ) </remarks>
	/// <param name="pageID">The ID of the Page containing the property</param>
	/// <param name="propertyID">The Notion issued ID of the Page property (a string that is unique only to the Page)</param>
	/// <returns>A globally unique ID for the property.</returns>
	public string CalculatePagePropertyUUID(string pageID, string propertyID) {
		Guard.ArgumentNotNull(pageID, nameof(pageID));
		Guard.ArgumentNotNull(propertyID, nameof(propertyID));
		Guard.ArgumentParse<Guid>(pageID, nameof(pageID), out var pageGuid);
		var pageIDBytes = pageGuid.ToByteArray();
		var propIDBytes = Encoding.ASCII.GetBytes(propertyID);
		var result = LocalNotionHelper.ObjectGuidToId(new Guid(Hashers.JoinHash(CHF.Blake2b_128, pageIDBytes, propIDBytes)));
		return result;
	}

	public static string CalculatePageName(string id, string title) {
		var name = Tools.Url.ToUrlSlug(Tools.Text.ToCasing(TextCasing.KebabCase, title), allowUnicode: true);
		// Titles containing only punctuation or symbols still need a stable, nonempty resource name.
		return string.IsNullOrEmpty(name) ? SanitizeObjectID(id) : name;
	}

	public static string CalculateFeatureImageID(LocalNotionPage localPage, Page page, IDictionary<string, IObject> pageObjects, NotionObjectGraph objectGraph) {
		var firstImage = FindFirstImage(objectGraph);
		return firstImage?.Id;
		
		ImageBlock FindFirstImage(NotionObjectGraph node) {
			var block = pageObjects[node.ObjectID];
			if (block is ImageBlock imgBlock)
				return imgBlock;

			foreach(var childNode in node.Children) {
				var result = FindFirstImage(childNode);
				if (result is not null)
					return result;
			}
			
			return null;
		}
	}

	public static string CalculateFeatureImageID(LocalNotionDatabase localDatabase, Database database, NotionObjectGraph objectGraph) 
		=> null;

	public static bool IsNotionFileObject(object x)
		=> x is FileObject || x is FileObjectWithName || x is CustomEmojiPageIcon || x is FilePageIcon || x is ExternalPageIcon || x is IconPageIcon;
	
	public static IEnumerable<LocalNotionEditableResource> FilterRenderableResources(IEnumerable<LocalNotionResource> resources)
		=> resources.Where(x => x is LocalNotionEditableResource).Cast<LocalNotionEditableResource>().Distinct();

	/// <summary>
	/// An address that the host serves. A visitor needs one of the <paramref name="Credentials"/>, each a user name and a password, and none when there are none.
	/// </summary>
	public record WebHostableResource(string Slug, string RelPath, string MimeType, params string[] Credentials);

	/// <summary>
	/// The addresses that a host serves: the pages of the website and, of an online repository, its pages, databases and files. The CMS database of a
	/// website has no address, and neither has a row that is not Published and due nor what such a row holds (see <see cref="HostedResourceVisibility"/>).
	/// </summary>
	public static IEnumerable<WebHostableResource> EnumerateWebHostableResources(ILocalNotionRepository repo) {
		var visibility = new HostedResourceVisibility(repo);

		// All CMS items (note: @Private content is still hosted, it's only excluded from sitemap.xml). An item is composed of published rows
		// when it is made, so one whose rows have all left publication since is one that the next render removes.
		foreach(var item in repo.CMSItems.Where(x => !string.IsNullOrWhiteSpace(x.RenderPath))) {
			var parts = (item.Parts ?? []).Select(id => repo.Resources.TryGet(id, out var part) ? part : null).Where(part => part is not null).ToArray();
			if (parts.Length > 0 && !parts.Any(visibility.IsServed))
				continue;
			yield return new WebHostableResource(item.Slug, item.RenderPath, "text/html", ToCredentials(NormalizeAuthentication(item.Auth)));
		}

		// All normally rendered resources if online
		if (repo.Paths.Mode == LocalNotionMode.Online) {
			var fileProtection = new HostedFileProtection(repo);
			foreach (var resource in repo.Resources) {
				if (!visibility.IsServed(resource))
					continue;

				// Authentication is inherited from the ancestry
				// (note: @Private ancestry does not exclude hosting, only sitemap inclusion)
				var credentials = ToCredentials(CalculateAuthentication(repo, resource));

				var slug = string.Empty;
				RenderEntry render;
				string mimeType;
				switch (resource) {
					case LocalNotionDatabase db:
						if (!db.TryGetRender(RenderType.HTML, out render))
							continue;
						slug = render.Slug;
						mimeType = "text/html";
						break;
					case LocalNotionPage page:
						if (!page.TryGetRender(RenderType.HTML, out render))
							continue;
						slug = render.Slug ?? string.Empty;
						mimeType = "text/html";
						break;
					case LocalNotionFile file:
						if (!file.TryGetRender(RenderType.File, out render))
							continue;
						slug = render.Slug;
						mimeType = file.MimeType;
						// A pulled file has no ancestry, so the pages that name it and show it decide
						if (credentials.Length == 0)
							credentials = fileProtection.GetCredentials(file);
						break;
					default:
						throw new InternalErrorException("387FA12E-6E67-4C06-8ED2-DAFC83CCB161");
				}
				var repoPath = repo.Paths.GetRepositoryPath(FileSystemPathType.Absolute);
				var fullPath = Path.GetFullPath(render.LocalPath, repo.Paths.GetRepositoryPath(FileSystemPathType.Absolute));
				yield return new WebHostableResource(slug, Path.GetRelativePath(repoPath, fullPath), mimeType, credentials);

			}
		}
	}

	/// <summary>The credential that a resource asks for, combined from those of the pages it is part of, or an empty string when it is public.</summary>
	public static string CalculateAuthentication(ILocalNotionRepository repo, LocalNotionResource resource)
		=> CombineMultiPageAuthentication(repo.Resources.GetAncestry(resource).OfType<LocalNotionPage>().Select(page => page.CMSProperties?.Authentication));

	public static IEnumerable<string> CombineMultiPageKeyWords(IEnumerable<IEnumerable<string>> pageKeyWords)
		=> pageKeyWords.SelectMany(x => x).Distinct(StringComparer.InvariantCultureIgnoreCase).Take(50);

	/// <summary>The credential that an Authentication value stands for, as a user name and a password, or an empty string when it is blank.</summary>
	public static string NormalizeAuthentication(string authentication) => CombineMultiPageAuthentication([authentication]);

	public static string CombineMultiPageAuthentication(IEnumerable<string> enumerable) {

		// assume all are username:password formatted and aggergate into one gian username::password with ;  separator
		var usernames = new List<string>();
		var password = new List<string>();
		foreach (var authentication in enumerable) {
			if (TryExtractUsernamePasswordFromAuth(authentication, out var username, out var pwd)) {
				usernames.Add(username);
				password.Add(pwd);
			}
		}

		usernames = usernames.Distinct().ToList();
		password = password.Distinct().ToList();

		if (usernames.Count == 0 || password.Count == 0)
			return string.Empty;

		return $"{usernames.ToDelimittedString(";")}:{password.ToDelimittedString(";")}";
	}

	public static bool TryExtractUsernamePasswordFromAuth(string auth, out string username, out string password) {
		if (string.IsNullOrWhiteSpace(auth)) {
			username = password = string.Empty;
			return false;
		}

		// The first colon separates them, as in HTTP Basic, so a password can contain others. One word is both.
		auth = auth.Trim();
		var separator = auth.IndexOf(':');
		username = separator < 0 ? auth : auth[..separator].Trim();
		password = separator < 0 ? auth : auth[(separator + 1)..].Trim();
		return true;
	}

	private static string[] ToCredentials(string authentication) => string.IsNullOrWhiteSpace(authentication) ? [] : [authentication];

	private static string VisibleRichText(IEnumerable<RichTextBase> runs)
		=> string.Concat((runs ?? []).Select(x => x switch {
			RichTextText text => text.Text?.Content ?? text.PlainText ?? string.Empty,
			RichTextEquation equation => equation.Equation?.Expression ?? equation.PlainText ?? string.Empty,
			_ => x?.PlainText ?? string.Empty
		}));

	private static string MetadataBlockText(IObject value)
		=> value switch {
			ParagraphBlock block => VisibleRichText(block.Paragraph?.RichText),
			HeadingOneBlock block => VisibleRichText(block.Heading_1?.RichText),
			HeadingTwoBlock block => VisibleRichText(block.Heading_2?.RichText),
			HeadingThreeBlock block => VisibleRichText(block.Heading_3?.RichText),
			BulletedListItemBlock block => VisibleRichText(block.BulletedListItem?.RichText),
			NumberedListItemBlock block => VisibleRichText(block.NumberedListItem?.RichText),
			QuoteBlock block => VisibleRichText(block.Quote?.RichText),
			CalloutBlock block => VisibleRichText(block.Callout?.RichText),
			ToDoBlock block => VisibleRichText(block.ToDo?.RichText),
			ToggleBlock block => VisibleRichText(block.Toggle?.RichText),
			TemplateBlock block => VisibleRichText(block.Template?.RichText),
			CodeBlock block when block.Code?.Language == "html" && VisibleRichText(block.Code.Caption).Trim() == "{INJECT}" => string.Empty,
			CodeBlock block when block.Code?.Language is "json" or "xml" && VisibleRichText(block.Code.Caption).Trim() == NotionRenderModelBuilder.FormCaption => string.Empty,
			CodeBlock block => VisibleRichText(block.Code?.RichText) + " " + VisibleRichText(block.Code?.Caption),
			TableRowBlock block => string.Join(" ", (block.TableRow?.Cells ?? []).Select(VisibleRichText)),
			BookmarkBlock block => VisibleRichText(block.Bookmark?.Caption),
			EmbedBlock block => VisibleRichText(block.Embed?.Caption),
			ImageBlock block => VisibleRichText(block.Image?.Caption),
			AudioBlock block => VisibleRichText(block.Audio?.Caption),
			VideoBlock block => VisibleRichText(block.Video?.Caption),
			FileBlock block => VisibleRichText(block.File?.Caption),
			PDFBlock block => VisibleRichText(block.PDF?.Caption),
			EquationBlock block => block.Equation?.Expression ?? string.Empty,
			ChildPageBlock block => block.ChildPage?.Title ?? string.Empty,
			ChildDatabaseBlock block => block.ChildDatabase?.Title ?? string.Empty,
			_ => string.Empty
		};

	private static string NormalizeMetadataWhitespace(string text)
		=> Regex.Replace(text, @"\s+", " ").Trim();

	private static string FirstMetadataSentence(string text) {
		// Sentence punctuation terminates at whitespace/end, allowing a closing quote or bracket.
		for (var index = 0; index < text.Length; index++) {
			if (text[index] is not ('.' or '!' or '?' or ';'))
				continue;
			var end = index + 1;
			while (end < text.Length && "\"'’”)]}".Contains(text[end]))
				end++;
			if (end == text.Length || char.IsWhiteSpace(text[end]))
				return text[..end];
		}
		return text;
	}
}

