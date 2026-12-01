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
using System.Net;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>
/// Finds out which files of an online repository ask for a credential. A pulled file belongs to no page, since several can name it, so it is protected when a
/// protected page names it and no public page shows it. It accepts the credential of every protected page that names it or shows it.
/// </summary>
internal sealed class HostedFileProtection {

	// A protected file's address, without its encoding, and the credentials it accepts.
	private sealed record ProtectedFile(string Address, SortedSet<string> Credentials);

	private readonly Dictionary<string, ProtectedFile> _files = new(StringComparer.Ordinal);

	/// <summary>Reads what the protected pages of a repository name and, when that includes files, what its hosted pages show.</summary>
	public HostedFileProtection(ILocalNotionRepository repository) {
		// The files that protected pages name ask for their credentials.
		var pages = repository.Resources
			.OfType<LocalNotionEditableResource>()
			.Select(page => (Resource: page, Authentication: LocalNotionHelper.CalculateAuthentication(repository, page)))
			.ToArray();
		foreach (var (resource, authentication) in pages.Where(page => !string.IsNullOrWhiteSpace(page.Authentication)))
			foreach (var file in repository.Resources.GetLinkedFiles(resource.ID))
				if (_files.TryGetValue(file.ID, out var known))
					known.Credentials.Add(authentication);
				else if (file.TryGetRender(RenderType.File, out var render))
					_files.Add(file.ID, new ProtectedFile(Uri.UnescapeDataString(render.Slug), new SortedSet<string>(StringComparer.Ordinal) { authentication }));

		// The visitors of every page see what it shows. A page of the website is composed of other pages, so it shows the files of several.
		var renders = repository.CMSItems
			.Select(item => (Item: item, Authentication: LocalNotionHelper.NormalizeAuthentication(item.Auth)))
			.SelectMany(page => (page.Item.ListingRenderPaths ?? []).Append(page.Item.RenderPath).Select(path => (Path: path, page.Authentication)))
			.Concat(pages.Select(page => (Path: page.Resource.TryGetRender(RenderType.HTML, out var render) ? render.LocalPath : null, page.Authentication)))
			.Where(render => !string.IsNullOrWhiteSpace(render.Path))
			.Distinct();
		foreach (var (path, authentication) in renders.TakeWhile(_ => _files.Count > 0))
			foreach (var (id, file) in FindShownFiles(Path.GetFullPath(path, repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute))))
				if (string.IsNullOrWhiteSpace(authentication))
					_files.Remove(id);
				else
					file.Credentials.Add(authentication);
	}

	/// <summary>The credentials a file accepts, or none when it is public.</summary>
	public string[] GetCredentials(LocalNotionFile file) => _files.TryGetValue(file.ID, out var known) ? known.Credentials.ToArray() : [];

	// The protected files that a render shows. It encodes an address for its markup and for a link, or for a link within a link.
	private KeyValuePair<string, ProtectedFile>[] FindShownFiles(string renderFile) {
		if (!File.Exists(renderFile))
			return [];
		var content = Uri.UnescapeDataString(WebUtility.HtmlDecode(File.ReadAllText(renderFile)));
		return _files.Where(file => content.Contains(file.Value.Address, StringComparison.Ordinal)).ToArray();
	}
}
