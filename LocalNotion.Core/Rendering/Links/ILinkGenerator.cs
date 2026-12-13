// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.


using Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

public interface ILinkGenerator {

	LocalNotionMode Mode { get; }

	bool TryResolveResourceRender(string url, out LocalNotionResource resource, out RenderEntry entry);

	/// <summary>
	/// Generates a URL to resource <see cref="toResourceID"/> that is served by a rendering of resource <see cref="from"/>.
	/// </summary>
	bool TryGenerate(LocalNotionResource from, string toResourceID, RenderType? renderType, out string url, out LocalNotionResource toResource);

	string Process(string url);
}

public static class ILinkGeneratorExtensions {

	public static string Generate(
		this ILinkGenerator localResourceResolver, LocalNotionResource from, string toResourceID, RenderType? renderType, out LocalNotionResource toResource
	) => localResourceResolver.TryGenerate(from, toResourceID, renderType, out var url, out toResource)
		? url
		: throw new InvalidOperationException($"Unable to resolve URL for Resource ({toResourceID})");

	public static string GenerateOrDefault(
		this ILinkGenerator localResourceResolver, LocalNotionResource from, string toResourceID, RenderType? renderType,
		out LocalNotionResource toResource, string defaultValue
	) => localResourceResolver.TryGenerate(from, toResourceID, renderType, out var url, out toResource) ? url : defaultValue;

	public static bool TryGenerateUploadedFileLink(
		this ILinkGenerator localResourceResolver, LocalNotionResource from, UploadedFile file, out string url, out LocalNotionResource toResource
	) {
		// The file is linked when the repository holds it and a link to its file render can be generated.
		if (localResourceResolver.TryResolveResourceRender(file.File.Url, out toResource, out _))
			if (localResourceResolver.TryGenerate(from, toResource.ID, RenderType.File, out url, out toResource))
				return true;

		// Otherwise there is no link.
		url = default;
		toResource = default;
		return false;
	}

	public static bool TryGenerateUploadedFileLink(
		this ILinkGenerator localResourceResolver, LocalNotionResource from, UploadedFileWithName file, out string url, out LocalNotionResource toResource
	) {
		// The file is linked when the repository holds it and a link to its file render can be generated.
		if (localResourceResolver.TryResolveResourceRender(file.File.Url, out toResource, out _))
			if (localResourceResolver.TryGenerate(from, toResource.ID, RenderType.File, out url, out toResource))
				return true;

		// Otherwise there is no link.
		url = default;
		toResource = default;
		return false;
	}

	public static string GenerateUploadedFileLink(
		this ILinkGenerator localResourceResolver, LocalNotionResource from, UploadedFile file, out LocalNotionResource toResource
	) {
		if (!localResourceResolver.TryGenerateUploadedFileLink(from, file, out var url, out toResource))
			throw new InvalidOperationException($"Uploaded file '{file.File.Url}' was not found as a local resource");
		return url;
	}

	public static string GenerateUploadedFileLink(
		this ILinkGenerator localResourceResolver, LocalNotionResource from, UploadedFileWithName file, out LocalNotionResource toResource
	) {
		if (!localResourceResolver.TryGenerateUploadedFileLink(from, file, out var url, out toResource))
			throw new InvalidOperationException($"Uploaded file '{file.File.Url}' was not found as a local resource");
		return url;
	}
}