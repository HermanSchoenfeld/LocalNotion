// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;
using File = System.IO.File;

namespace LocalNotion.Core;

/// <summary>
/// Extracts the themes of the started Framework's theme provider chain (Local Notion's website themes and the renderer's built-in ones) into a
/// repository, which may hold changed or older copies of them.
/// </summary>
public static class RepositoryThemeDeployment {

	/// <summary>
	/// Names the stylesheets, scripts and other resources of the built-in themes that the repository has another version of. A website that hosts
	/// its theme files serves that version. Deleting a file restores the built-in one when the repository is opened again.
	/// </summary>
	public static string[] FindChangedResources(ILocalNotionRepository repository) {
		// The line endings of a text file do not make it another version.
		Guard.ArgumentNotNull(repository, nameof(repository));
		var themesDirectory = repository.Paths.GetInternalResourceFolderPath(InternalResourceType.Themes, FileSystemPathType.Absolute);
		return ReadResources()
			.Where(resource => resource.Name.Contains("/resources/", StringComparison.Ordinal) && File.Exists(Path.Combine(themesDirectory, resource.Name)))
			.Where(resource => !WithoutReturns(resource.Bytes).SequenceEqual(WithoutReturns(File.ReadAllBytes(Path.Combine(themesDirectory, resource.Name)))))
			.Select(resource => resource.Name)
			.Order(StringComparer.Ordinal)
			.ToArray();
	}

	internal static async Task DeployMissing(string themesDirectory, string repositoryDirectory) {
		// Every theme of the chain is extracted into the repository's themes folder, where the site's own files override it.
		var resources = ReadResources();
		foreach (var resource in resources)
			await DeployFile(resource.Bytes, Path.Combine(themesDirectory, resource.Name));

		// A theme whose online address is the site's own /themes/<name> is served by the site, so its resources are also placed there. Private
		// templates remain under the configured theme path.
		var siteHostedThemes = resources
			.Where(resource => resource.Path == ".config.json")
			.Where(resource => {
				// The configuration is read as the theme catalog reads it.
				var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
				using var json = JsonDocument.Parse(Encoding.UTF8.GetString(resource.Bytes).TrimStart('﻿'), options);
				return json.RootElement.TryGetProperty("online_url", out var onlineUrl) && onlineUrl.GetString() == "/themes/" + resource.Theme;
			})
			.Select(resource => resource.Theme)
			.ToHashSet(StringComparer.Ordinal);
		foreach (var resource in resources.Where(resource => siteHostedThemes.Contains(resource.Theme) && resource.Path.StartsWith("resources/", StringComparison.Ordinal)))
			await DeployFile(resource.Bytes, Path.Combine(repositoryDirectory, "themes", resource.Theme, resource.Path));
	}

	// Every file of every theme of the started Framework's theme provider chain, each theme as the first link that holds it supplies it.
	private static ThemeResource[] ReadResources() {
		var themes = ThemeCatalog.FrameworkThemes;
		return themes.GetThemeNames()
			.SelectMany(theme => themes.ReadTheme(theme).Select(file => new ThemeResource(theme, file.Key, file.Value)))
			.ToArray();
	}

	// The bytes of a file without its carriage returns.
	private static byte[] WithoutReturns(byte[] bytes) => bytes.Where(value => value != (byte)'\r').ToArray();

	private static async Task DeployFile(byte[] bytes, string destination) {
		if (File.Exists(destination))
			return;
		var directory = Path.GetDirectoryName(destination);
		Directory.CreateDirectory(directory);
		// Publish complete files atomically and preserve user overrides, including empty files.
		var temporaryFile = Path.Combine(directory, ".localnotion-theme-" + Guid.NewGuid().ToString("N") + ".tmp");
		using var cleanup = new ActionScope(() => File.Delete(temporaryFile));
		await File.WriteAllBytesAsync(temporaryFile, bytes);
		try {
			File.Move(temporaryFile, destination);
		} catch (IOException) when (File.Exists(destination)) {
			// Another opener or the user supplied the destination during extraction.
		}
	}

	#region Inner Types

	// A file of the theme provider chain, named by its theme and its path inside the theme.
	private sealed record ThemeResource(string Theme, string Path, byte[] Bytes) {

		// The name of the file below the themes folder.
		public string Name => Theme + "/" + Path;
	}

	#endregion
}
