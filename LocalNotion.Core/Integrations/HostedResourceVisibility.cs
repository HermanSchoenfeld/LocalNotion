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
using Sphere10.Framework;

namespace LocalNotion.Core;

/// <summary>
/// Tells which resources of a website's repository its host serves. The CMS database is not served, and neither is a row of it that is not Published and
/// due, nor any page or database beneath such a row. A pulled file belongs to no page, since several can name it, so it is not served when only such
/// rows and what they hold use it. Everything else is served, and so is every resource of a repository without a CMS database.
/// </summary>
internal sealed class HostedResourceVisibility {

	private readonly ILocalNotionRepository _repository;

	private readonly LocalNotionResource _cmsDatabase;

	private readonly Dictionary<string, bool> _served = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Reads which database is the CMS database of a repository. One that is no longer registered keeps its policy.</summary>
	public HostedResourceVisibility(ILocalNotionRepository repository) {
		Guard.ArgumentNotNull(repository, nameof(repository));
		_repository = repository;
		var cmsDatabaseID = repository.CMSDatabaseID ?? repository.UnregisteredCMS?.Database;
		if (!string.IsNullOrWhiteSpace(cmsDatabaseID) && repository.Resources.TryGet(cmsDatabaseID, out var database))
			_cmsDatabase = database;
	}

	/// <summary>Whether the host serves a resource as it is now. A row with a Publish On date in the future is served from the first call after that date.</summary>
	public bool IsServed(LocalNotionResource resource) {
		Guard.ArgumentNotNull(resource, nameof(resource));
		if (_cmsDatabase is null)
			return true;
		if (_served.TryGetValue(resource.ID, out var known))
			return known;
		var served = resource is LocalNotionFile file ? IsFileServed(file) : !IsCMSDatabase(resource) && !TryGetUnpublishedRow(resource, out _);
		_served[resource.ID] = served;
		return served;
	}

	/// <summary>Finds the row of the CMS database that a page or database is or stands beneath, when that row is not Published and due.</summary>
	public bool TryGetUnpublishedRow(LocalNotionResource resource, out LocalNotionPage row) {
		// A row names the data source of the CMS database as its parent, which the repository resolves to the database.
		Guard.ArgumentNotNull(resource, nameof(resource));
		row = null;
		if (_cmsDatabase is null)
			return false;
		LocalNotionResource below = null;
		foreach (var ancestor in _repository.Resources.GetAncestry(resource)) {
			if (IsCMSDatabase(ancestor)) {
				row = below as LocalNotionPage;
				break;
			}
			below = ancestor;
		}
		if (row is null || CMSHelper.IsPublished(row)) {
			row = null;
			return false;
		}
		return true;
	}

	/// <summary>
	/// The addresses below the served root at which the files of the resources that are not served are stored. An address that ends with a slash is a
	/// folder, which is not served with anything in it, and any other address is one file.
	/// </summary>
	public string[] CalculateWithheldPaths() {
		// A resource with a folder of its own is withheld by its folder, and any other by each of its files.
		if (_cmsDatabase is null)
			return [];
		var repositoryPath = _repository.Paths.GetRepositoryPath(FileSystemPathType.Absolute);
		var paths = new SortedSet<string>(StringComparer.Ordinal);
		foreach (var resource in _repository.Resources.Where(resource => !IsServed(resource)).ToArray())
			if (_repository.Paths.UsesObjectIDSubFolders(resource.Type))
				paths.Add(ToAddress(_repository.Paths.GetResourceFolderPath(resource.Type, resource.ID, FileSystemPathType.Absolute)) + "/");
			else
				foreach (var render in resource.Renders.Values.Where(render => !string.IsNullOrWhiteSpace(render.LocalPath)))
					paths.Add(ToAddress(Path.GetFullPath(render.LocalPath, repositoryPath)));
		return paths.Where(path => path.Length > 1 && !path.StartsWith("/../", StringComparison.Ordinal)).ToArray();

		string ToAddress(string absolutePath) => "/" + Path.GetRelativePath(repositoryPath, absolutePath).ToUnixPath().TrimStart('/');
	}

	// A file is withheld when pages or databases that the repository holds use it and every one of them is a row that is not served or stands beneath
	// one. The CMS database is not served either, but what it names is the icon and cover of the website, which every page shows.
	private bool IsFileServed(LocalNotionFile file) {
		var users = file.References
			.Select(id => _repository.Resources.TryGet(id, out var user) ? user : null)
			.Where(user => user is not null and not LocalNotionFile)
			.ToArray();
		return users.Length == 0 || users.Any(user => IsCMSDatabase(user) || !TryGetUnpublishedRow(user, out _));
	}

	private bool IsCMSDatabase(LocalNotionResource resource) => string.Equals(resource.ID, _cmsDatabase.ID, StringComparison.OrdinalIgnoreCase);
}
