// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;


/// <summary>
/// Resolves URLs to local resources used in offline scenarios.
/// </summary>
public class OfflineLinkGenerator : LinkGeneratorBase {

	public OfflineLinkGenerator(ILocalNotionRepository repository) : base(repository) {
	}

	public override LocalNotionMode Mode => LocalNotionMode.Offline;

	public override bool TryGenerate(LocalNotionResource from, string toResourceID, RenderType? renderType, out string url, out LocalNotionResource toResource) {
		url = default;

		if (from.ID == toResourceID) {
			url = "";
			toResource = from;
			return true;
		}

		var fromPath = Repository.Paths.GetResourceFolderPath(from.Type, from.ID, FileSystemPathType.Absolute);

		if (!Repository.Resources.TryGet(toResourceID, out toResource)) {
			if (!Repository.Objects.Contains(toResourceID)) {
				return false;
			} 
			// Try to link to an object, so link to it's parent resource and try to attach anchor
			if (!Repository.Resources.TryGetParent(toResourceID, out var parentResource))
				return false;
			
			if (!TryGenerate(from, parentResource.ID, renderType, out url, out toResource)) 
				return false;

			if (!url.Contains('#'))
				url += $"#{toResourceID}";
			return true;
		}

		// A page that the website publishes is linked at its website page, which is the only render a website repository keeps current.
		var repositoryPath = Repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute);
		if (renderType is null or RenderType.HTML && toResource is LocalNotionPage { CMSProperties.CustomSlug: not null } published
			&& OfflineAddressResolver.TryFindWebsitePage(Repository, published.CMSProperties.CustomSlug.Trim('/'), out var item)) {
			url = OfflineAddressResolver.EscapePath(Path.GetRelativePath(fromPath, Path.GetFullPath(item.RenderPath, repositoryPath)).ToUnixPath());
			return true;
		}

		if (!toResource.TryGetRender(renderType, out var render))
			if (renderType != null && Repository.Paths.UsesObjectIDSubFolders(toResource.Type)) {
				// Here we are trying to resolve a render that is likely to be  rendered later in the processing
				// pipeline.  We only attempt this if Render lives under a object-id folder as otherwise
				// it's filename may clash.  Search for 646870E8-FEDC-45F0-9CF5-B8945C4A2F9E in source code
				// for how this is dealt with when object-id folders are not used.
				var expectedRenderPath = Repository.Paths.CalculateResourceFilePath(toResource.Type, toResourceID, toResource.Title, renderType.Value, FileSystemPathType.Relative);
				render = new RenderEntry {
					LocalPath = expectedRenderPath,
					Slug = Repository.Resources.CalculateRenderSlug(toResource, renderType.Value, expectedRenderPath)
				};
			} else return false;

		var toResourcePath = Path.GetFullPath(render.LocalPath, repositoryPath);

		// A file name can hold a character that would end the path in a browser, such as the hash of "C#".
		url = OfflineAddressResolver.EscapePath(Path.GetRelativePath(fromPath, toResourcePath).ToUnixPath());

		return true;
	}

}
