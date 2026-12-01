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
/// Resolves URLs to resources used in online scenarios (webhosting, etc)
/// </summary>
public class OnlineLinkGenerator : LinkGeneratorBase {

	public OnlineLinkGenerator(ILocalNotionRepository repository) : base(repository) {
	}

	public override LocalNotionMode Mode => LocalNotionMode.Online;

	/// <summary>Generates the address on the hosted website of a resource, or of the resource that holds an object with the object as its anchor.</summary>
	public override bool TryGenerate(LocalNotionResource from, string toResourceID, RenderType? renderType, out string url, out LocalNotionResource toResource) {
		// A resource links itself with the empty address.
		url = default;
		if (from?.ID == toResourceID) {
			url = "";
			toResource = from;
			return true;
		}

		// The target is a resource or an object that a resource holds.
		if (!Repository.Resources.TryGet(toResourceID, out toResource)) {
			if (!Repository.Objects.Contains(toResourceID))
				return false;
			// Try to link to an object, so link to it's parent resource and try to attach anchor
			if (!Repository.Resources.TryGetParent(toResourceID, out var parentResource))
				return false;
			if (!TryGenerate(from, parentResource.ID, renderType, out url, out toResource))
				return false;
			if (!url.Contains('#'))
				url += $"#{toResourceID}";
			return true;
		}

		// A page with CMS properties is linked at its custom slug, and any other resource at the slug of its render.
		if (toResource is LocalNotionPage { CMSProperties: not null } lnp) {
			url = lnp.CMSProperties.CustomSlug;
		} else {
			if (!toResource.TryGetRender(renderType, out var render))
				if (renderType != null && Repository.Paths.UsesObjectIDSubFolders(toResource.Type)) {
					// Here we are trying to resolve a render that is likely to be  rendered later in the processing
					// pipeline.  We only attempt this if Render lives under a object-id folder as otherwise
					// it's filename may clash.  Search for 646870E8-FEDC-45F0-9CF5-B8945C4A2F9E in source code
					// for how this is dealt with when object-id folders are not used.
					var expectedRenderPath = Repository.Paths.CalculateResourceFilePath(
						toResource.Type, toResourceID, toResource.Title, renderType.Value, FileSystemPathType.Relative
					);
					render = new RenderEntry {
						LocalPath = expectedRenderPath,
						Slug = Repository.Resources.CalculateRenderSlug(toResource, renderType.Value, expectedRenderPath)
					};
				} else
					return false;
			url = render.Slug;
		}

		// The address is made absolute with the base address of the hosted site.
		url = $"{Repository.Paths.GetRemoteHostedBaseUrl().TrimEnd("/")}/{url.TrimStart("/")}";
		return true;
	}

	/// <summary>
	/// Replaces a link of the form "/p/{page}" or "/p/{page}#{object}" by the address of that page on the hosted website. Any other address, and a link
	/// whose page cannot be resolved, is returned as it is.
	/// </summary>
	public override string Process(string url) {
		// When link starts with "/p" it can be of forms:
		//  - /p/3b6f1a97ddeb80e6a155f247ff0c80e2#3b7f1a97ddeb80829bd1c2173655f6c5
		// - or /p/3b7f1a97ddeb80deb226d8d66b12789a
		// the first is a link to a page with an anchor to an object, the second is a link to a page.  In both cases we need to resolve the page and then
		// generate a link to the page render.
		if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("/p/"))
			return url;

		// Split into page ID and optional anchor
		var urlPart = url.Substring(3); // skip "/p/"
		var splits = urlPart.Split('#', StringSplitOptions.RemoveEmptyEntries);
		if (splits.Length == 0)
			return url;
		var pageID = LocalNotionHelper.SanitizeObjectID(splits[0]);
		var anchor = splits.Length > 1 ? splits[1] : null;

		// Resolve the page resource
		if (!Repository.Resources.TryGet(pageID, out var toResource))
			return url; // Unable to resolve, return original

		// Generate URL to the page
		if (!TryGenerate(null, pageID, RenderType.HTML, out var generatedUrl, out _))
			return url; // Unable to generate, return original

		// Append anchor if present
		if (!string.IsNullOrWhiteSpace(anchor))
			generatedUrl += $"#{anchor}";
		return generatedUrl;
	}

}
