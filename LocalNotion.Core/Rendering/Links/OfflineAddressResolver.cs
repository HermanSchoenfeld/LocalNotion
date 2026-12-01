// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Net;
using System.Text.RegularExpressions;
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>
/// Makes a page that is rendered for viewing from disk load and link what the repository holds. A browser that opens a page from a folder resolves an
/// address that begins with a slash against the root of the drive, so such an address never reaches the repository. Themes that a site installs
/// write addresses of that kind for their own files, authors type them as links to other pages of the website, and a pull records the cover and icon
/// of a page with them. Each one that names a page of the website, a file the repository rendered or a file in the repository's folder becomes the
/// path from the page to that file. An address that names nothing in the repository stays as it is.
/// </summary>
public sealed class OfflineAddressResolver {

	// An attribute that holds one address, which begins with a single slash. Themes hand addresses to their scripts in data attributes, so every
	// data attribute counts. Attributes that hold text for a reader, such as alt and title, do not.
	private static readonly Regex _attribute = new(
		@"(?<lead>(?<![\w-])(?:href|src|poster|action|data-[\w-]+)\s*=\s*)(?<quote>[""'])(?<address>/(?!/)[^""'<>]*)\k<quote>",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled
	);

	// The address of a style value, bare, quoted, or quoted the way an attribute encodes its quotes.
	private static readonly Regex _styleAddress = new(
		@"(?<lead>\burl\(\s*(?:&quot;|&#39;|[""'])?)(?<address>/(?!/)[^""')\s&<>]*)",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled
	);

	private readonly ILocalNotionRepository _repository;

	private readonly string _repositoryPath;

	/// <summary>Creates a resolver for the pages of a repository.</summary>
	public OfflineAddressResolver(ILocalNotionRepository repository) {
		_repository = repository ?? throw new ArgumentNullException(nameof(repository));
		_repositoryPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute)));
	}

	/// <summary>Rewrites the addresses of a page, or of markup that a page loads, that begin with a slash and name something in the repository.</summary>
	/// <param name="markup">The rendered page.</param>
	/// <param name="pageDirectory">The folder that the page is written to, which its relative addresses start from.</param>
	public string Resolve(string markup, string pageDirectory) {
		// A page without such an address is returned as it is.
		Guard.ArgumentNotNull(markup, nameof(markup));
		Guard.ArgumentNotNullOrEmpty(pageDirectory, nameof(pageDirectory));
		if (!markup.Contains("\"/") && !markup.Contains("'/") && !markup.Contains("(/") && !markup.Contains(";/"))
			return markup;

		// Attributes first, then the addresses inside style values.
		var resolved = _attribute.Replace(markup, match => TryResolve(match.Groups["address"].Value, pageDirectory, out var address)
			? match.Groups["lead"].Value + match.Groups["quote"].Value + address + match.Groups["quote"].Value
			: match.Value);
		return _styleAddress.Replace(resolved, match => TryResolve(match.Groups["address"].Value, pageDirectory, out var address)
			? match.Groups["lead"].Value + address
			: match.Value);
	}

	/// <summary>Finds what an address that begins with a slash names in the repository and gives the path to it from a page's folder.</summary>
	/// <param name="address">The address as the markup holds it, with the query and fragment that travel with it.</param>
	/// <returns>False when the address names nothing in the repository.</returns>
	public bool TryResolve(string address, string pageDirectory, out string resolved) {
		// Split what names the target from the query and fragment, which are kept.
		resolved = null;
		if (string.IsNullOrEmpty(address) || address[0] != '/' || address.StartsWith("//", StringComparison.Ordinal))
			return false;
		var decoded = WebUtility.HtmlDecode(address);
		var end = decoded.IndexOfAny(['?', '#']);
		var name = Uri.UnescapeDataString(end < 0 ? decoded : decoded[..end]).Trim('/');
		var rest = end < 0 ? string.Empty : decoded[end..];
		if (!TryFindTarget(name, out var target))
			return false;

		// Address the target from the page, with the characters escaped that would end the path.
		var path = Path.GetRelativePath(Path.GetFullPath(pageDirectory), target).ToUnixPath();
		resolved = WebUtility.HtmlEncode(EscapePath(path) + rest);
		return true;
	}

	/// <summary>
	/// Finds the page that the website publishes at an address of the site. A repository that wraps the website's repository, as a render batch does, is
	/// searched through its list of pages.
	/// </summary>
	/// <param name="slug">The address without its leading and trailing slash. The home page has the empty one.</param>
	public static bool TryFindWebsitePage(ILocalNotionRepository repository, string slug, out CMSItem page) {
		// The website's own repository has a lookup.
		Guard.ArgumentNotNull(repository, nameof(repository));
		if (repository is ICmsLocalNotionRepository website)
			return website.TryGetCMSItem(slug, out page) && !string.IsNullOrWhiteSpace(page.RenderPath);
		page = repository.CMSDatabaseID is null ? null : repository.CMSItems.FirstOrDefault(item => item.Slug == slug && !string.IsNullOrWhiteSpace(item.RenderPath));
		return page != null;
	}

	/// <summary>Escapes the characters of a relative path that a browser would read as the start of a query or fragment, or as an escape.</summary>
	public static string EscapePath(string path) {
		// Spaces and other characters stay as authored, since browsers accept them in a path.
		Guard.ArgumentNotNull(path, nameof(path));
		return path.Replace("%", "%25").Replace("#", "%23").Replace("?", "%3F");
	}

	// The file that a site-relative name leads to: a page of the website, a render of a resource, or a file in the repository's folder.
	private bool TryFindTarget(string name, out string target) {
		// A page of the website is named by its address on the site.
		target = null;
		if (TryFindWebsitePage(_repository, name, out var item)) {
			target = Path.GetFullPath(item.RenderPath, _repositoryPath);
			return true;
		}

		// A downloaded file or a rendered page is named by the address its render has.
		if (name.Length > 0 && _repository.Resources.TryFindRenderBySlug(name, out var render) && _repository.Resources.TryGet(render.ResourceID, out var resource)
			&& resource.Renders.TryGetValue(render.RenderType, out var entry)) {
			target = Path.GetFullPath(entry.LocalPath, _repositoryPath);
			return true;
		}

		// Anything else must be a file inside the repository's folder, such as the resource of a theme that the site installed.
		if (name.Length == 0)
			return false;
		var candidate = Path.GetFullPath(name, _repositoryPath);
		var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		if (!candidate.StartsWith(_repositoryPath + Path.DirectorySeparatorChar, comparison) || !File.Exists(candidate))
			return false;
		target = candidate;
		return true;
	}
}
