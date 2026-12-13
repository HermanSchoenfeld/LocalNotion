// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LocalNotion.Core;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using Sphere10.Framework.Web.Notion.V1;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core.Tests;

/// <summary>
/// Covers how a sync poll reads the workspace through Search. With a cutoff, Search is asked for the most recently edited objects first and the
/// enumeration stops at the first object edited before the cutoff. Without one, every object is read in the order Search gives.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.Children)]
public class WorkspaceSearchCutoffTests {
	/// <summary>The cutoff of the poll, which the edit times of the pages are set around.</summary>
	private static readonly DateTime Now = new(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);

	/// <summary>A poll with a cutoff asks for the last edited objects first and reads only those edited at or after the cutoff.</summary>
	[Test]
	public async Task ASyncPollReadsOnlyObjectsEditedSinceItsCutoffNewestFirst() {
		// Search holds two pages edited after the cutoff and two edited before it, the newest first.
		var transport = new SearchTransport(
			Page("newest", Now.AddMinutes(5)), Page("recent", Now.AddMinutes(1)), Page("older", Now.AddMinutes(-30)), Page("oldest", Now.AddDays(-3))
		);

		// The poll reads the workspace with its cutoff.
		var found = await transport.CreateGateway().Workspace.FetchObjectsAsync(editedOnOrAfter: Now).Select(item => item.Id).ToArrayAsync();

		// Only the two newer pages are read, and the one request asks for the last edited objects first.
		Assert.That(found, Is.EqualTo(new[] { "newest", "recent" }), "Enumeration stops at the first object edited before the cutoff.");
		Assert.That(transport.Requests.Single().Sort, Is.Not.Null);
		Assert.That(
			(transport.Requests.Single().Sort.Direction, transport.Requests.Single().Sort.Timestamp),
			Is.EqualTo((V1.SearchDirection.Descending, "last_edited_time"))
		);
	}

	/// <summary>A read without a cutoff returns every object and asks Search for no order.</summary>
	[Test]
	public async Task WithoutACutoffEveryObjectIsReadInSearchOrder() {
		// Search holds three pages that are not ordered by their edit time.
		var transport = new SearchTransport(Page("a", Now.AddDays(-3)), Page("b", Now), Page("c", Now.AddDays(-1)));

		// The workspace is read without a cutoff.
		var found = await transport.CreateGateway().Workspace.FetchObjectsAsync().Select(item => item.Id).ToArrayAsync();

		// Every page comes back in the order Search gave, and the request carries no sort.
		Assert.That(found, Is.EqualTo(new[] { "a", "b", "c" }));
		Assert.That(transport.Requests.Single().Sort, Is.Null, "A full read keeps Search's own order.");
	}

	/// <summary>A page with the time of its last edit.</summary>
	private static Page Page(string id, DateTime edited) => new() { Id = id, LastEditedTime = edited };

	#region Inner Types
	/// <summary>A transport that answers every search with the pages it was given, in their order, and records the requests.</summary>
	private sealed class SearchTransport : NotionFixtureTransport {
		private readonly Page[] _pages;

		/// <summary>Creates a transport whose Search holds the given pages.</summary>
		public SearchTransport(params Page[] pages) => _pages = pages;

		/// <summary>The search requests received, in the order they came.</summary>
		public List<V1.SearchRequest> Requests { get; } = new();

		/// <summary>Answers a search with all the pages in one response.</summary>
		protected override Task<object> AnswerPostAsync(string uri, JObject body, CancellationToken cancellationToken) {
			// Nothing but a search may be posted, and its request is kept for the test.
			Assert.That(uri, Is.EqualTo("/v1/search"));
			Requests.Add(body.ToObject<V1.SearchRequest>());
			return Answer(new PaginatedList<ISearchResponseObject> { Results = _pages.Cast<ISearchResponseObject>().ToList(), HasMore = false });
		}
	}
	#endregion
}
