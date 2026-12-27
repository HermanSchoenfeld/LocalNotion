// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Diagnostics;
using LocalNotion.Core;
using Sphere10.Framework;

namespace LocalNotion.CLI;

// The pull command.
public static partial class Program {

	/// <summary>Pulls objects through a gateway that sends a failed request again, as the retry policy of a pull decides.</summary>
	public static Task<int> ExecutePullCommandAsync(PullRepositoryCommandArguments arguments, CancellationToken cancellationToken)
		=> ExecutePullCommandAsync(arguments, cancellationToken, CreateNotionGateway);

	/// <summary>Pulls objects, and reports at the end what could not be pulled.</summary>
	/// <param name="arguments">The arguments. <see cref="PullRepositoryCommandArguments.FailedObjects" /> holds the objects that failed afterwards.</param>
	/// <param name="cancellationToken">Cancels the pull.</param>
	/// <param name="gatewayFactory">Creates the gateway to Notion for an API key and the token of the private API, which is null when there is none.</param>
	public static async Task<int> ExecutePullCommandAsync(
		PullRepositoryCommandArguments arguments,
		CancellationToken cancellationToken,
		Func<string, string, ILogger, INotionGateway> gatewayFactory
	) {
		// Open the repository that the objects are pulled into.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		await using var repo = await OpenRepository(arguments.Path, consoleLogger);

		// The whole pull is one batch of changes, which the repository saves once at its end.
		var failures = Array.Empty<PullFailure>();
		await using (repo.Resources.EnterUpdateScope()) {
			// A registry of an earlier release gives its credentials to the user's secrets, and the save at the end of the pull forgets them.
			MoveRepositorySecrets(repo, consoleLogger);
			var apiKey = ResolveNotionApiKey(arguments.APIKey, repo.DefaultNotionApiKey);
			if (string.IsNullOrWhiteSpace(apiKey)) {
				consoleLogger.Info($"No API key was supplied by {ApiKeySources}");
				return -1;
			}

			// The private API is read as well when the line, the token file, the user's secrets or the repository gives its token. A pull
			// without one says what it will miss and asks for the token when someone is there to answer.
			var tokenV2 = ResolveNotionTokenV2(arguments.TokenV2, repo.DefaultNotionTokenV2);
			if (string.IsNullOrWhiteSpace(tokenV2))
				tokenV2 = RequestNotionTokenV2(consoleLogger, TokenV2Console);
			using var notion = gatewayFactory(apiKey, tokenV2, consoleLogger);
			if (notion.UsesPrivateApi)
				consoleLogger.Debug("Reading Notion's private API as well as the official one");

			// One pull session spans every object of the command, so that they share the bookmark metadata it fetches. A fast pull visits only what
			// changed in a database since its last pull.
			SyncOrchestratorBase syncOrchestrator = arguments.Fast ? new FastSyncOrchestrator(notion, repo) : new StandardSyncOrchestrator(notion, repo);
			using var pullSession = syncOrchestrator.BeginPull();

			// The arguments keep only what was asked for. A sync uses them again for its next poll, which finds its own objects.
			var objects = arguments.Objects.Union(arguments.FailedObjects).ToArray();

			// If pulling all, add all objects into list of objects to pull
			if (arguments.PullAll) {
				if (repo.CMSDatabaseID is null) {
					consoleLogger.Info("Querying Notion for objects to pull");
					// Under API version 2025-09-03 Search returns Page and DataSource objects and never a
					// Database, so a database sitting directly at the workspace root would never be seen.
					// The workspace listing resolves each DataSource back to its parent Database
					// and yields both, which restores those roots.
					var visibleObjects = await notion.Workspace
						.FetchObjectsAsync(null, arguments.EditedSince, cancellationToken)
						.Where(x => x is Database or Page)
						.ToArrayAsync(cancellationToken);

					// Whether an object sits directly in the workspace.
					bool IsWorkspaceRoot(IObject obj)
						=> obj.TryGetParent(out var parent) && parent.Type == ParentObject.ParentType.Workspace;

					// Workspace roots first, so page trees are pulled parent-before-child.
					var rootItems = visibleObjects.Where(IsWorkspaceRoot).Select(x => Guid.Parse(x.Id));

					// Then everything else Search can see. Recursion through the block tree cannot be
					// relied on to reach every page: Notion reports some pages as having a block parent
					// while that block returns has_children=false and lists no children, so the page is
					// unreachable by any tree walk. Those pages are only discoverable through Search.
					// Objects already pulled by recursion are unchanged by the time their own turn comes,
					// so this sweep is cheap rather than duplicated work.
					var nestedItems = visibleObjects.Where(x => !IsWorkspaceRoot(x)).Select(x => Guid.Parse(x.Id));

					// What the command names stays in front, then come the roots and then the rest.
					objects = objects.Union(rootItems).Union(nestedItems).ToArray();
				} else {
					consoleLogger.Info($"Pulling from CMS database: {repo.CMSDatabaseID} ");
					objects = objects.Union([Guid.Parse(repo.CMSDatabaseID)]).ToArray();
				}
			}

			// Pull explicitly specified objects if applicable
			var itemsDownloaded = 0L;
			var failedObjects = new List<Guid>();
			foreach (var objectID in objects) {
				var @obj = objectID.ToString();
				var failuresBefore = syncOrchestrator.Failures.Length;
				var downloads = Array.Empty<LocalNotionResource>();
				// One unusable root must not cost the whole mirror. The download phase reaches into
				// parsing, CMS, rendering and repository code, each of which throws on data shapes
				// Notion introduces without notice; the handlers inside the orchestrator cover the
				// objects *within* a root, never the root itself. Without this, one bad root aborts
				// every root after it.
				try {
					var objType = await notion.Workspace.QualifyObjectAsync(@obj, cancellationToken);
					switch (objType) {
						case (null, _, _):
							consoleLogger.Info($"Unrecognized object: {@obj}");
							break;
						case (_, _, true):
							if (repo.Resources.Contains(obj))
								repo.Resources.Delete(@obj, true);
							break;
						case (LocalNotionResourceType.Database, var lastEditedTime, _):
							downloads = await syncOrchestrator.DownloadDatabaseAsync(
								@obj,
								lastEditedTime,
								new DownloadOptions {
									Render = arguments.Render,
									RenderType = arguments.RenderOutput,
									RenderMode = arguments.RenderMode,
									ForceRefresh = arguments.Force,
									FaultTolerant = arguments.FaultTolerant
								},
								cancellationToken
							);
							break;
						case (LocalNotionResourceType.Page, var lastEditTimeNotion, _):
							downloads = await syncOrchestrator.DownloadPageAsync(
								@obj,
								lastEditTimeNotion,
								new DownloadOptions() {
									Render = arguments.Render,
									RenderType = arguments.RenderOutput,
									RenderMode = arguments.RenderMode,
									ForceRefresh = arguments.Force,
									FaultTolerant = arguments.FaultTolerant
								},
								cancellationToken
							);
							break;
						default:
							consoleLogger.Info($"Synchronizing objects of type {objType} is not supported yet");
							break; ;
					}
				} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
					throw;
				} catch (Exception error) {
					syncOrchestrator.ReportFailure($"Failed to pull object '{@obj}'.", error);
					if (!arguments.FaultTolerant)
						throw;
				}
				itemsDownloaded += downloads.Length;

				// Something within the object may have failed and left the rest of it pulled.
				if (syncOrchestrator.Failures.Length > failuresBefore)
					failedObjects.Add(objectID);
			}
			arguments.FailedObjects = failedObjects.ToArray();
			failures = syncOrchestrator.Failures;
			consoleLogger.Info($"Updated {itemsDownloaded} items");

			// Generate nginx mapping if applicable
			if (repo.NGinxSettings.Enabled) {
				try {
					var nginxMappingFilePath = NginxMappingsGenerator.CalculateMappingFile(repo);
					var specifiesNginxReload = arguments.NginxReload || arguments.NginxReloadForce;
					var shouldReloadNGinx = arguments.NginxReloadForce || (arguments.NginxReload && !File.Exists(nginxMappingFilePath) || itemsDownloaded > 0);
					if (shouldReloadNGinx) {
						var folderPath = await NginxMappingsGenerator.GenerateNGinxFiles(repo);
						consoleLogger.Info($"Generated NGINX hosting files: {folderPath}");

						// Run the repository's reload command in the folder of the hosting files.
						if (arguments.NginxReload) {
							var reloadCmd = repo.NGinxSettings.ReloadCommand;
							consoleLogger.Info($"Reloading NGINX configuration: {reloadCmd}");
							var (executable, args) = Tools.Runtime.ParseCommandLine(reloadCmd);
							var process = Process.Start(new ProcessStartInfo(executable, args) { UseShellExecute = true, WorkingDirectory = folderPath });
							await process.WaitForExitAsync(cancellationToken);
							consoleLogger.Info($"NGINX reload exited with code {process.ExitCode}");
						}
					} else {
						consoleLogger.Info("NGINX configurations not changed as no changes detected");
					}
				} catch (Exception error) {
					consoleLogger.Exception(error);
				}
			}

			// Save what changed.
			if (repo.RequiresSave)
				await repo.SaveAsync();

			// Do git processing if available
			if (repo.GitSettings.Enabled)
				await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken);
		}

		// The failures come last, where they are not lost among the objects that were pulled.
		if (failures.Length == 0)
			return Constants.ERRORCODE_OK;
		consoleLogger.Error($"Not everything could be pulled. {failures.Length} failed in {arguments.FailedObjects.Length} of the requested objects:");
		foreach (var failure in failures)
			consoleLogger.Error($"  {failure.Description} {failure.Error.Message}");
		return Constants.ERRORCODE_INCOMPLETE;
	}

}
