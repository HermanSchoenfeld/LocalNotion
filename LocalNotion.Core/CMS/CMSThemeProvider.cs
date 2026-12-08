// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Microsoft.Extensions.FileProviders;
using Sphere10.Framework;
using Sphere10.Framework.Web.VisualRenderer;

namespace LocalNotion.Core;

/// <summary>
/// Local Notion's website themes (the cms family, its sections, shapes and menu presets), embedded in this assembly. Its module puts it in front
/// of the renderer's built-in themes, which it passes every other name to.
/// </summary>
public sealed class CMSThemeProvider : ThemeProviderBase {

	private readonly ManifestEmbeddedFileProvider _themes = new(typeof(CMSThemeProvider).Assembly, "CMS/Themes");

	/// <summary>Creates the link that answers with the website themes and passes every other name to <paramref name="next"/>.</summary>
	public CMSThemeProvider(IThemeProvider next)
		: base(next) {
	}

	/// <summary>Reads every file below the theme's folder, or returns null when this assembly has no such theme.</summary>
	protected override IReadOnlyDictionary<string, byte[]> ReadOwnTheme(string name) {
		// A theme is a folder of the embedded tree; the files at its root, such as the license, are not themes.
		if (!_themes.GetDirectoryContents(name).Exists)
			return null;
		var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		Read(name, "");
		return new ReadOnlyDictionary<string, byte[]>(files);

		// Reads a folder of the theme, naming each file by its path inside the theme.
		void Read(string folder, string path) {
			foreach (var entry in _themes.GetDirectoryContents(folder)) {
				var entryPath = path.Length == 0 ? entry.Name : path + "/" + entry.Name;
				if (entry.IsDirectory)
					Read(folder + "/" + entry.Name, entryPath);
				else
					files.Add(entryPath, entry.CreateReadStream().ReadAllAndDispose());
			}
		}
	}

	/// <summary>Names the folders at the root of the embedded tree.</summary>
	protected override IEnumerable<string> GetOwnThemeNames()
		=> _themes.GetDirectoryContents("/").Where(entry => entry.IsDirectory).Select(entry => entry.Name).ToArray();
}
