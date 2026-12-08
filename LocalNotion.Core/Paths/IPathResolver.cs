// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

public interface IPathResolver {

	LocalNotionMode Mode { get; }

	bool ForceDownloadExternalContent { get; }

	/// <summary>
	/// Gets the path to the registry file. When <paramref name="pathType" /> is <see cref="FileSystemPathType.Relative"/> the path is relative to
	/// the repository folder.
	/// </summary>
	/// <param name="pathType">Absolute ore Relative</param>
	/// <returns>Path to the registry file</returns>
	string GetRegistryFilePath(FileSystemPathType pathType);

	/// <summary>
	/// Gets the path to the LASTSYNC file beside the registry, which records when each database was last pulled. When <paramref name="pathType" /> is
	/// <see cref="FileSystemPathType.Relative"/> the path is relative to the repository folder.
	/// </summary>
	/// <param name="pathType">Absolute or Relative</param>
	/// <returns>Path to the LASTSYNC file</returns>
	string GetLastSyncFilePath(FileSystemPathType pathType);

	/// <summary>
	/// Gets the path to the repository folder. When <paramref name="pathType" /> is <see cref="FileSystemPathType.Relative"/> the path is relative to
	/// the registry folder (i.e. typically a ".localnotion" subfolder within the repository).
	/// </summary>
	/// <param name="pathType">Absolute ore Relative</param>
	/// <returns>Path to the registry file</returns>
	string GetRepositoryPath(FileSystemPathType pathType);

	/// <summary>
	/// Gets the path to the folder which contains renders of resources of type <paramref name="resourceType"/>.
	/// When <paramref name="pathType" /> is <see cref="FileSystemPathType.Relative"/> the path is relative to
	/// the repository folder.
	/// </summary>
	/// <param name="resourceType">The type of resource being enquired /></param>
	/// <param name="pathType">Absolute ore Relative</param>
	/// <returns>Path to the registry file</returns>
	string GetResourceTypeFolderPath(LocalNotionResourceType resourceType, FileSystemPathType pathType);

	/// <summary>
	/// Gets the path to the repository folder. When <paramref name="pathType" /> is <see cref="FileSystemPathType.Relative"/> the path is relative to
	/// the repository folder.
	/// </summary>
	/// <param name="pathType">Absolute ore Relative</param>
	/// <returns>Path to the registry file</returns>
	string GetResourceFolderPath(LocalNotionResourceType resourceType, string resourceID, FileSystemPathType pathType);

	/// <summary>
	/// Gets the path to the object folder. When <paramref name="pathType" /> is <see cref="FileSystemPathType.Relative"/> the path is relative to
	/// the repository folder.
	/// </summary>
	/// <param name="pathType">Absolute ore Relative</param>
	/// <returns>Path to the internal resource folder</returns>
	string GetInternalResourceFolderPath(InternalResourceType internalResourceType, FileSystemPathType pathType);


	/// <summary>
	/// Gets the path to a theme.  When <paramref name="pathType" /> is <see cref="FileSystemPathType.Relative"/> the path is relative to
	/// the repository folder.
	/// </summary>
	/// <param name="pathType">Absolute ore Relative</param>
	/// <returns>Path to the theme</returns>
	string GetThemePath(string themeName, FileSystemPathType pathType);
	

	bool UsesObjectIDSubFolders(LocalNotionResourceType resourceType);

	/// <summary>
	/// Calculates the file path intended for a resource.
	/// </summary>
	/// <param name="resourceType"></param>
	/// <param name="resourceID"></param>
	/// <param name="resourceTitle"></param>
	/// <param name="renderType"></param>
	/// <param name="pathType"></param>
	/// <returns></returns>
	string CalculateResourceFilePath(LocalNotionResourceType resourceType, string resourceID, string resourceTitle, RenderType renderType, FileSystemPathType pathType);

	string ResolveConflictingFilePath(string filepath);

	string RemoveConflictResolutionFromFilePath(string filepath);

	string GetRemoteHostedBaseUrl();

}
