// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// Finds what changed since a pull by searching Notion, through its official API, for the pages and data sources edited since then,
/// most recently edited first.
/// </summary>
/// <remarks>
/// Notion stamps an edit to the minute, so the search goes back to the minute of the pull, less <see cref="SearchMargin"/> for the
/// delay of its index. The search can report neither a removed object nor one whose edit the index has not taken in yet.
/// </remarks>
public class V1ChangeFinder : INotionChangeFinder {

	/// <summary>How far before the last pull the search starts, which covers the delay of Notion's search index and the clocks of the two sides.</summary>
	public static readonly TimeSpan SearchMargin = TimeSpan.FromMinutes(2);

	private readonly V1.INotionClient _client;
	private readonly ILogger _logger;

	/// <summary>Creates the finder.</summary>
	/// <param name="client">The client of the official API.</param>
	/// <param name="logger">Receives the time the search goes back to, or null for no logging.</param>
	public V1ChangeFinder(V1.INotionClient client, ILogger logger = null) {
		Guard.ArgumentNotNull(client, nameof(client));
		_client = client;
		_logger = logger ?? new NoOpLogger();
	}

	/// <inheritdoc />
	public async Task<NotionChangeSet> FindChangesAsync(IEnumerable<NotionKnownObject> known, DateTime since, CancellationToken cancellationToken = default) {
		// The search goes back to the minute of the pull, less the margin.
		var utcSince = ToUtc(since);
		var cutoff = new DateTime(utcSince.Year, utcSince.Month, utcSince.Day, utcSince.Hour, utcSince.Minute, 0, DateTimeKind.Utc) - SearchMargin;
		_logger.Info($"Searching Notion for objects edited since {cutoff:yyyy-MM-dd HH:mm} UTC");

		// The results come newest first, so the first one edited before the cutoff ends the search.
		var changes = new List<NotionChange>();
		await foreach (var found in V1Search.EnumerateAsync(_client, V1Search.NewestFirst(), cancellationToken)) {
			if (found.GetLastEditedDate() is not { } edited)
				continue;
			if (ToUtc(edited) < cutoff)
				break;
			changes.Add(new NotionChange(found.Id, NotionChangeKind.Edited, found, null));
		}
		return new NotionChangeSet { Changes = changes.ToArray() };
	}

	private static DateTime ToUtc(DateTime time)
		=> time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time.ToUniversalTime();
}
