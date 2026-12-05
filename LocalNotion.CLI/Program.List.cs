// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using LocalNotion.Core;
using Notion.Client;
using Sphere10.Framework;

namespace LocalNotion.CLI;

// The list command.
public static partial class Program {

	/// <summary>Lists the objects of the workspace that the integration can see, or the named pages and databases.</summary>
	public static async Task<int> ExecuteListCommand(ListContentsCommandArguments arguments, CancellationToken cancellationToken) {
		// The API key comes from the command, from the key file or from the repository.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		var apiKey = ResolveNotionApiKey(arguments.APIKey);
		if (string.IsNullOrWhiteSpace(apiKey) && LocalNotionRepository.Exists(arguments.Path)) {
			await using var repo = await OpenRepository(arguments.Path, consoleLogger);
			apiKey = repo.DefaultNotionApiKey;
		}
		if (string.IsNullOrWhiteSpace(apiKey)) {
			consoleLogger.Info("No API key was supplied by --key, NOTION_API_KEY_FILE, or the repository");
			return Constants.ERRORCODE_COMMANDLINE_ERROR;
		}

		// List the workspace when no object is named, and each named object otherwise.
		var client = CreateRetryingNotionClient(apiKey, consoleLogger);
		if (!arguments.Objects.Any()) {
			// List workspace level
			Console.WriteLine(
				$"Listing workspace {$"filtering by '{arguments.Filter}'".AsAmendmentIf(!string.IsNullOrWhiteSpace(arguments.Filter))}" +
				$"{"(use --all switch to include child objects)".AsAmendmentIf(!arguments.All)}"
			);
			var searchParameters = new SearchRequest { Query = arguments.Filter };
			var results = client.EnumerateAllWorkspaceObjectsAsync(searchParameters, cancellationToken: cancellationToken);
			if (!arguments.All)
				results = results.Where(IsWorkspaceRoot);
			await foreach (var obj in results.WithCancellation(cancellationToken))
				PrintObject(obj);
		} else {
			// Lists database contents
			foreach (var @obj in arguments.Objects.Select(x => x.ToString())) {
				switch (await client.QualifyObjectAsync(@obj, cancellationToken)) {
					case (LocalNotionResourceType.Database, _, _):
						PrintObject(await client.Databases.RetrieveAsync(@obj, cancellationToken));
						if (arguments.All) {
							var searchParameters = new QueryDataSourceRequest();
							var results = client.DataSources.EnumerateAsync(@obj, searchParameters, cancellationToken);
							await foreach (var dbPage in results)
								PrintObject(dbPage);
						}
						break;
					case (LocalNotionResourceType.Page, _, _):
						PrintObject(await client.Pages.RetrieveAsync(@obj, cancellationToken));
						break;
					default:
						Console.WriteLine($"Unrecognized object: {@obj}");
						break;
				}
				;
			}
		}

		// Whether an object sits directly in the workspace.
		bool IsWorkspaceRoot(IObject obj) {
			var parent = obj.GetParent();
			return parent.Type == ParentObject.ParentType.Workspace;
		}

		// Writes the line of one object, which holds its identifier, its kind, when it was last edited and its title.
		void PrintObject(IObject obj) {
			Console.WriteLine($"{obj.Id}   {ToAcronym(obj.Object).PadRight(2)}   {obj.GetLastEditedDate():yyyy-MM-dd HH:mm}   {obj.GetTitle()}");
		}

		// The letters that stand for a kind of object in the listing.
		string ToAcronym(ObjectType objectType)
			=> objectType.ToString() switch {
				ObjectType.PageValue => "P",
				ObjectType.DatabaseValue => "DB",
				ObjectType.DataSourceValue => "DS",
				ObjectType.BlockValue => "B",
				ObjectType.UserValue => "U",
				ObjectType.CommentValue => "C",
				ObjectType.FileUploadValue => "F",
				_ => throw new ArgumentOutOfRangeException(nameof(objectType), objectType, null)
			};

		// The listing is complete.
		return Constants.ERRORCODE_OK;
	}

}
