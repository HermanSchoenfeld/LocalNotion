// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;

namespace LocalNotion.Core;

public class CMSDatabase : ICMSDatabase {
	private readonly ICache<string, CMSContentNode> _contentHierarchy;

	public CMSDatabase(ILocalNotionRepository repository) {
		Guard.ArgumentNotNull(repository, nameof(repository));
		Guard.Ensure(repository.CMSDatabaseID != null, "Repository must have a CMS Database ID");
		Repository = repository;
		Repository.Changed += _ => FlushCache();
		_contentHierarchy = new BulkFetchActionCache<string, CMSContentNode>(() => BuildContentHierarchy(repository.CMSDatabaseID, true), keyComparer: StringComparer.InvariantCultureIgnoreCase);
	}

	public ILocalNotionRepository Repository { get; }

	public string CMSDatabaseID => Repository.CMSDatabaseID;

	public IEnumerable<CMSContentNode> CMSContent => _contentHierarchy.GetAllCachedValues();

	public bool ContainsSlug(string slug)
		=> _contentHierarchy.ContainsCachedItem(slug);

	public CMSContentNode GetContent(string slug)
		=> _contentHierarchy[slug];

	public bool TryGetContent(string slug, out CMSContentNode contentNode) {
		contentNode = _contentHierarchy[slug];
		return contentNode != null;
	}


	private void FlushCache() {
		_contentHierarchy?.Purge();
	}

	private Dictionary<string, CMSContentNode> BuildContentHierarchy(string cmsDatabaseID, bool publishedOnly) {
		var allNodes = new Dictionary<string, CMSContentNode>(StringComparer.InvariantCultureIgnoreCase);
		var cmsItems = Repository
						.Resources
						.Where(r => r is LocalNotionPage { 
CMSProperties: not null })
						.Cast<LocalNotionPage>()
						.Where(r => cmsDatabaseID.IsIn(Repository.Resources.GetAncestry(r).Select(a => a.ID)))
						// A header, menu, footer or Internal page frames the website only while it is published, as a page shows only then.
						.Where(x => !publishedOnly || CMSHelper.IsPublicContent(x) || CMSHelper.IsFramingContent(x) && CMSHelper.IsPublished(x))
						.ToArray();


		// Create nodes for all urls
		allNodes.Add(string.Empty, new CMSContentNode()); // root node is empty slug
		foreach (var item in cmsItems)
			foreach (var slug in Tools.Url.CalculateBreadcrumbFromPath(item.CMSProperties.CustomSlug))
				if (!allNodes.ContainsKey(slug))
					allNodes.Add(slug, new CMSContentNode() { Slug = slug });

		// Sort node ordering
		allNodes = allNodes.OrderBy(x => x.Key).ToDictionary();

		// Link all child nodes to parent nodes
		foreach(var (slug, child) in allNodes) {
			// root slug has not parent
			if (slug == string.Empty)
				continue;
			var parentSlug = Tools.Url.CalculateBreadcrumbFromPath(slug).Skip(1).FirstOrDefault() ?? string.Empty; // empty means root 
			var parentNode = allNodes[parentSlug];
			parentNode.Children.Add(child);
			child.Parent = parentNode;
		}
		
		// Add all content to corresponding node
		foreach(var item in cmsItems) {
			var pageSlug = Tools.Url.StripAnchorTag(item.CMSProperties.CustomSlug);
			var pageNode = allNodes[pageSlug];
			pageNode.Content.Add(item);

			// A row of a database that a page shows stands beneath the name of that database, which is no category of the website.
			if (pageNode.Parent != null && CMSHelper.TryGetShownDatabase(Repository, item, out var database, out _))
				pageNode.Parent.Database ??= database;
		}

		// Sort all node content
		foreach(var (_, node) in allNodes) {
			node.Content.Sort(ComparerBuilder.For<LocalNotionPage>().StartWith(x => x.Sequence ?? int.MaxValue));
		}

		// Sort all node children. A node takes the place of the first page it shows. A header, menu, footer or Internal page frames a
		// node without being its content, so a node that holds nothing else keeps its place by address, before the nodes that have pages.
		foreach(var (_, node) in allNodes) {
			node.Children.Sort(ComparerBuilder.For<CMSContentNode>().StartWith(x => x.NonFramingContent.FirstOrDefault()?.Sequence ?? 0));
		}

		return allNodes;
	}


}