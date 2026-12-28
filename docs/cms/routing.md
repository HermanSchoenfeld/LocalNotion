# Addresses and hierarchy

A slug is the path after the domain. `guides/cms/writing` becomes `/guides/cms/writing`. The website hierarchy comes from these paths, not a Notion relation column or database-view row order.

## Default Page routes

Local Notion combines consecutive nonblank Root, Category1–Category5, then the item title. Category traversal stops at the first blank. Values are normalized for URLs.

| Item | Root | Category1 | Category2 | Path |
| --- | --- | --- | --- | --- |
| About Us | blank | blank | blank | `/about-us` |
| Writing | Guides | CMS | blank | `/guides/cms/writing` |
| Writing | Guides | blank | CMS | `/guides/writing` |
| Writing | blank | CMS | blank | `/writing` |

Fill components consecutively. Category2 cannot skip Category1; Category1 cannot skip Root.

Categories create intermediate hierarchy nodes. Documentation can become an inferred book/article listing without a dedicated row for each category. Adding a Page at a category route can change that listing structure; inspect the full result.

## Unicode names and URLs

Local Notion 1.7.0 and later preserves Unicode letters, decimal digits and combining marks in resource names and CMS paths. For example, a Page titled `توجيه` beneath Root `مقالات` and Category1 `تشفير` becomes `/مقالات/تشفير/توجيه`. Accents are retained: `Café` becomes `/café`.

Names are lowercased with invariant casing and normalized to Unicode form C, so equivalent composed and decomposed spellings produce the same slug. Spaces and supported word separators become hyphens. Reserved syntax, control characters and unsupported symbols are removed. A resource title containing only punctuation or symbols uses its Notion ID as a fallback name; that fallback does not replace a readable Arabic or other Unicode title. Keep CMS page/category paths meaningful and unique.

The language name `C#` becomes `c-sharp` in CMS titles and categories. For example, `How to write a custom binary serializer in C#` becomes `how-to-write-a-custom-binary-serializer-in-c-sharp`. Nested-page routes use the same conversion. Refreshing metadata for an older page can therefore replace its previous `...-in-c` address; Local Notion keeps the old address as a [redirect](#redirects-from-old-addresses), but update authored links to the new one.

Generated HTML and Nginx mappings use readable Unicode paths. Browsers encode non-ASCII characters when sending HTTP requests; do not paste percent-encoded browser addresses into title or category fields. The same naming rules apply to new and existing content when its source metadata is refreshed. There is no legacy ASCII mode in Local Notion.

### Upgrading an existing website

Earlier versions removed non-ASCII letters and accents. Refreshing an existing `Café` page therefore changes its generated route from `/cafe` to `/café`; mixed-script titles and category names can also change. Builds that keep [redirects](#redirects-from-old-addresses) record each changed address during the refresh; earlier builds did not. Review Item titles, Root, Category1–Category5, nested-page titles and any Custom Slug values before upgrading. Ordinary article prose can contain Unicode without affecting its URL.

To retain an established address, use a title/category spelling that produces that address. Use Custom Slug only for an intentional exception; normally let Local Notion derive the hierarchy. Check for collisions with existing pages and category routes before publishing.

After installing a build with Unicode support, refresh stored metadata and regenerate the site:

```bash
localnotion pull --all --force
localnotion render --all
```

Run these commands in the intended repository. Pull follows its configured Git commit/push settings; disable automatic publication while reviewing a migration. Rendering alone reuses stored metadata and does not replace old CMS paths obtained during an earlier pull. Inspect generated links, sitemap and Nginx mappings, then publish the refreshed output and mappings together.

## Custom routes and home

Custom Slug overrides the default. Enter a path such as `guides/cms`, not a complete hostname. Local Notion normalizes it and removes its leading slash internally.

Enter the **page path only**, without a `#` fragment. The inspected slug sanitizer removes a literal hash rather than preserving an anchor: an input such as `studio#contact` becomes `studiocontact`, changing the page path. A link to a Section is a separate visitor-facing address; do not paste that full anchored link into Custom Slug.

A simple Page homepage should use Custom Slug `/`, which becomes the empty internal home slug. A Page merely titled Home with no override normally becomes `/home`.

Moving a route can change descendant structure, inherited framing and links. Regenerate and inspect affected navigation and bookmarks.

## Redirects from old addresses

When Local Notion changes an address, it keeps the old one in the repository registry (`redirects` in `.localnotion/registry.json`) with the date it was retired. Nginx hosting serves it as a redirect, so links and search results that still use it reach the page.

An address is recorded when:

- a Page's or Gallery card's title, categories or Custom Slug change, including when a pull refreshes the page;
- the last Section leaves a page address, or the last page leaves a category;
- a page's raw export (`/pages/<id>/<title>`) is retitled, or a downloaded file is renamed.

A deleted page keeps no redirect. When a page, file or category takes an address again, any redirect from it is removed, so a redirect never hides content. A chain of moves leads straight to the current address, and moving back removes the reverse redirect.

Recorded redirects are **hard** (HTTP 301, permanent). A **soft** redirect (302, temporary) suits a move you may undo; add one by hand. The `redirects` command lists, adds and removes them:

```bash
localnotion redirects --path "./website"
localnotion redirects --path "./website" --add old/address new/address --soft
localnotion redirects --path "./website" --remove old/address
```

Generating hosting files writes `.localnotion/nginx/conf/ln-redirects.conf` beside `ln-urls.conf`, which includes it. Only redirects to an address the site serves are written; the others stay in the registry until they are removed. Query strings, including a listing's `?page=`, carry over. See [publishing](publishing.md#redirects-file) for the hosting mount.

## Sections

A Section uses categories as its page path and adds a title-based anchor. A Contact Section with Root Company contributes to `/company#contact`; blank categories contribute to `/#contact`.

Sections at the same base path compose one route, in the order of their rows in the CMS database's first view. For a custom location, put only that base path in Custom Slug, such as `studio`; Local Notion adds a title-derived fragment during parsing. Fragments identify content within one HTML page, not separate Nginx routes.

For the older installed renderer, verify the actual rendered anchor before sharing a precise section link. Its outer Section element uses the compact Notion page UUID, and its inner title anchor is derived separately from the resource name. An invented Custom Slug fragment does not create either ID.

## Sitemap URLs

Local Notion writes `cms/sitemap.xml` when it generates Nginx hosting files. Every entry uses a fully qualified HTTP or HTTPS URL, including the homepage. Google cannot accept relative paths such as `/cases/telstra` in a sitemap.

An absolute `paths.base_url` in `.localnotion/registry.json` supplies the public origin and optional path prefix. If the base URL is relative (normally `/`), the CMS database title supplies the domain, for example `sphere10.com`; HTTPS is assumed unless the title includes `http://` or `https://`. The sanitized database filesystem name is not a domain. A relative prefix such as `/Docs/` is retained, including its case.

Unicode paths are UTF-8 percent-encoded in sitemap URLs. Private routes and descendants remain excluded, and each entry retains the latest modification date of its source pages. This fixes sitemap addresses without changing article slugs or website links.

Run `localnotion render --all --path <repository>` to regenerate the sitemap from stored content when Nginx hosting is enabled. This also renders pages and regenerates hosting mappings, and can commit or push according to the repository's Git settings. For a sitemap-only correction, render an isolated copy with Git disabled, validate the XML, and publish only `cms/sitemap.xml`. Compare its route set with the previous sitemap before deployment, then verify the public `/sitemap.xml` response and resubmit it in Search Console.

## Libraries

A Library row has the address of a Page row with the same values: Root, the consecutive categories and its title. The library's own page is at the Root's address and each topic's page is at its category path, with the `?page=N` addresses of an article listing. Changing the Type of the rows of an article collection from Page to Library therefore changes no address. See [libraries](libraries.md).

## Galleries

Each Gallery row supplies a card and the page it opens. Root groups the cards into a gallery, and the Item title supplies the card page's path. Category1–Category5 become badges/filter values, not nested path segments.

| Item | Type | Root | Category1 | Role |
| --- | --- | --- | --- | --- |
| Orchard App | Gallery | Cards | Mobile | `/cards/orchard-app`, Mobile badge |
| River Dashboard | Gallery | Cards | Web | `/cards/river-dashboard`, Web badge |

Their parent `/cards` can become the gallery of cards. Keep Root consistent for cards in one gallery. The location name is an example; the cards could just as readily introduce products, photographs, articles or team members.

## Framing and child pages

Header, NavBar, Footer and Internal use their category/custom path without appending the row title. A root framing row can be named Shared Footer without creating `/shared-footer`. Root Guides places a more specific Footer at that branch.

Inheritance follows route ancestors. Moving content or framing can therefore change selected navigation/customization.

A Notion child page appends its title to the owning page route. For a Section parent, its fragment is discarded first: a Details child of `/company#services` becomes `/company/details`. A non-Section parent's fragment is instead treated as a path component. Verify complex anchor/child combinations before relying on them.

Native Breadcrumb rendering in installed 1.5.0.12 has a depth limit: more than six ancestor-category positions can fail rendering. Use a short explicit linked trail for those deep entries, with links back to the collection and chapter home. This restores the tested deep Gallery detail pages; the ordinary manual chapters can use the native widget.

## Databases on a page

A database that a Page or Section shows is drawn on that page with its views. Each of its rows is a page of the website, as a native child page is. Its address is the address of the page that shows the database, then the name of the database, then the name of the row. A row *Atlas* of the database *Projects* on `/portfolio` is `/portfolio/projects/atlas`, and every view of the database links there. A database inside such a row continues the address: `/portfolio/projects/atlas/tasks/write-the-brief`.

The row inherits publication, scheduling, Tags, authentication and category context from the page that shows the database, like a native child page. The name of the database is a step of the address and no page of its own: `/portfolio/projects` redirects to the database on `/portfolio`. Renaming the row, the database or the page changes the addresses below it with the next pull, and the old address of each page redirects to the new one. Two rows of one name in one database cannot share an address, so the second ends in the last six characters of its ID.

Rows of the CMS database itself are the pages of the website and keep the addresses that their own properties give. A database on a Header, NavBar, Footer or Internal row gives its rows no address.

### Linked databases

Notion's *linked view of a database* is a second database that shows the rows of the first. Local Notion pulls those rows once, with the database that they were made in, and draws the linked database from them with its own views, filters and order. The rows keep the addresses that the first database gives them, wherever a linked database shows them. A linked database without a name of its own goes by the name of the database that it shows.

A linked database of rows that no database of the website holds, because the original lies outside the pages that are pulled, takes those rows itself: they are pulled with it and have their addresses below the page that shows it. When the original later becomes part of the website, it holds the rows from the next pull on and the addresses move there.

A linked database of the CMS database lists pages of the website on one of its pages. It shows only what a visitor may know of: Published pages that are due, are not tagged `@Private`, are no Header, NavBar, Footer or Internal row and need no other sign-in than the page that shows the list. It never shows the Authentication column.

## Advanced tokens and collisions

Slug processing supports values including `{page_name}`, `{id}`, `{root}`, `{category1}` through `{category5}`, `{status}`, `{publish_on}`, `{themes}` and `{custom_slug}`. These are advanced substitutions, not extra columns. Start with literal paths; verify formatting before depending on dates/tokens in public URLs.

Keep unrelated Page routes unique. Avoid accidentally colliding a Page with a category listing or Section collection. Generated CMS items and hosting mappings show the final model more accurately than the Notion table view alone.
