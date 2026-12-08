// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using LocalNotion.Core;
using Sphere10.Framework;

namespace LocalNotion.CLI;

// The render command.
public static partial class Program {

	/// <summary>Renders the named resources and the pages of the website that refer to them, or everything, from what the repository already holds.</summary>
	public static async Task<int> ExecuteRenderCommandAsync(RenderCommandArguments arguments, CancellationToken cancellationToken) {
		// Work out which resources and which pages of the website to render.
		var consoleLogger = new ConsoleLogger { Options = arguments.Verbose ? LogOptions.VerboseProfile : LogOptions.UserDisplayProfile };
		await using var repo = await OpenRepository(arguments.Path, consoleLogger);
		var hadRenderFailures = false;
		await using (repo.Resources.EnterUpdateScope()) {
			var renderer = new RenderingManager(repo, repo.Logger);
			using var renderBatch = renderer.BeginBatch();
			var toRender = (arguments.RenderAll
				? LocalNotionHelper.FilterRenderableResources(repo.Resources).Select(x => x.ID)
				: arguments.Objects.Select(x => x.ToString())
			).ToHashSet();
			var cmsItemsToRender = (arguments.RenderAll ? repo.CMSItems : repo.CMSItems.Where(x => x.Dirty || x.ReferencesAnyResources(toRender))).ToArray();
			// CMS sites host cms/ output. --all should re-render those pages, not every source resource.
			if (arguments.RenderAll && cmsItemsToRender.Length > 0)
				toRender.Clear();
			if (toRender.Count == 0 && cmsItemsToRender.Length == 0) {
				consoleLogger.Warning("Nothing to render");
				return Constants.ERRORCODE_OK;
			}

			// Prepare the paths of everything that will be rendered, then render the resources.
			renderer.PrepareRenderPaths(toRender, arguments.RenderOutput, cmsItemsToRender, arguments.FaultTolerant, cancellationToken);
			foreach (var resource in toRender) {
				try {
					cancellationToken.ThrowIfCancellationRequested();
					renderer.RenderLocalResource(resource, arguments.RenderOutput, arguments.RenderMode);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					hadRenderFailures = true;
					consoleLogger.Exception(error);
					if (!arguments.FaultTolerant)
						throw;
				}
			}

			// Then the pages of the website.
			foreach (var cmsItem in cmsItemsToRender) {
				try {
					cancellationToken.ThrowIfCancellationRequested();
					renderer.RenderCMSItem(cmsItem);
				} catch (OperationCanceledException) {
					throw;
				} catch (Exception error) {
					hadRenderFailures = true;
					consoleLogger.Exception(error);
					if (!arguments.FaultTolerant)
						throw;
				}
			}
		}

		// Save what changed.
		if (repo.RequiresSave)
			await repo.SaveAsync();

		// Publish hosting only after a full batch has finalized every CMS destination.
		if (repo.NGinxSettings.Enabled && arguments.RenderAll) {
			if (hadRenderFailures) {
				consoleLogger.Warning("Skipped NGINX hosting generation and CMS cleanup because one or more renders failed.");
			} else {
				var folderPath = await NginxMappingsGenerator.GenerateNGinxFiles(repo);
				consoleLogger.Info($"Generated NGINX hosting files: {folderPath}");
			}
		}

		// Do git processing if available
		if (repo.GitSettings.Enabled)
			await GitHelper.CommitChangesAsync(repo, consoleLogger, cancellationToken);
		return Constants.ERRORCODE_OK;
	}

}
