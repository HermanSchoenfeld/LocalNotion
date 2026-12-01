# Changelog

## Unreleased

- Add the `shadows_all` Theme to the preset Themes of a new CMS database. It shadows headings, images, callouts and button-styled links with one choice. `cms --fix` adds the choice to an existing CMS database.
- Read the command line with Microsoft's System.CommandLine in place of the parser that was bundled with Sphere10 Framework. Every command, option, short name and default is as before, and so are the exit codes: help and a mistaken line end with -2, the version with 0, and all three are written to the error stream. The help has System.CommandLine's layout and shows the values that an option accepts. Words after `--` are no longer read as options and are refused, because no command takes other words.
- Add the **Library** CMS Type. A branch whose page rows are all Library rows is a library: every page shows the library's topics and pages at its left, the headings of the page at its right and links to the previous and the next page, and on a phone a bar under the menu opens both. A topic's page lists the summaries beneath it like an article listing. A Notion page inside a Library row belongs to the library with its row and stands under it in the topic list, for an article of several chapters. The addresses are those of Page rows, so an article collection becomes a library by changing the Type of its rows. The pages render with the new `cms_library` theme, and one file per library holds its hierarchy, so a changed page leaves the pages beside it as they are. `cms --fix` adds the Type choice to an existing CMS database. An older executable cannot read a repository or a CMS database with Library rows. See `docs/cms/libraries.md`.
- Repeat the requests of `pull`, `sync` and `list` that Notion rate-limits, fails with a 500, 502, 503 or 504, drops or does not answer within 30 seconds, up to four times with growing delays and for as long as Notion asks, a minute at most. Only reads are repeated, and rate-limited requests, which Notion has not processed. `create-cms` still sends each request once. Thanks to Urs Hanselmann, whose fork this is adapted from.
- List what could not be downloaded or rendered at the end of a fault-tolerant `pull`, and return -9 instead of 0 when there is anything to list. A request or file download that times out fails its own object instead of cancelling the pull, and cancelling no longer counts as a failure.
- Report an object that Notion cannot answer for as a failure instead of an unrecognized object.
- Add the `cms` command. It displays the CMS database of a repository, creates one in Notion (`--add`, like `create-cms`, which stays), publishes one from an existing repository (`--register`), stops publishing it and keeps what was pulled (`--unregister`), deletes what was pulled from it without changing Notion (`--remove`), and adds the properties and choices an existing database lacks in Notion (`--fix`). A fix never changes or removes what the database has, and returns -9 when something is left that only its owner can change.
- Ask for the credential of a protected page also for the files it names, which were hosted for everyone. A file that a public page shows stays public, and a file of several protected pages accepts the credential of each. Generating the hosting files again protects the files that earlier releases pulled.
- Let a website host its theme files. `init --theme-hosting local` and the new `themes --hosting local` command make online pages load the stylesheets, scripts and fonts of their themes from the repository's `render-assets` folder instead of the CDN, and the generated NGINX mappings serve that folder. The default stays `cdn`. This needs the Framework release after 3.2.0.
- Show page covers undivided in offline pages. The text colors of the built-in stylesheet reset the size and position of the cover image, which the copy on the CDN no longer did. Extracted copies of `ln.css` keep the fault until they are refreshed.
- Load the preloader image, the particles of a carousel and the store icons of a product page from their theme in every mode. They came from jsDelivr also in offline pages. Extracted copies of these themes keep their old addresses until they are refreshed.

## 1.7.0

- Build on the public Sphere10 Framework 3.2.0 NuGet packages by default, including the visual renderer, instead of a pinned Framework source commit. `-p:UseSphere10FrameworkSource=true` still builds against a Framework checkout.
- Add a CI workflow that builds and tests every push to `master` and every pull request on Linux and Windows and smoke-tests the Docker image. A `v*` tag publishes the native archives, the Docker launcher bundle and the `ghcr.io/sphere10/local-notion` image, and moves `latest` to a newer stable release.

- Keep old page and file addresses as redirects. The repository registry records an address, with the date, whenever a page, section page, gallery card, category, raw export or file moves, and drops it when the address is used again. Nginx generation serves them from `ln-redirects.conf` as 301 (hard) or 302 (soft) with the query string, and the new `redirects` command lists, adds and removes them.

- Generate absolute sitemap URLs, including the homepage, from the configured public base URL or CMS database domain title. Preserve path prefixes, encode Unicode URLs, and retain private-route exclusions and modification dates.

- Preserve Unicode letters, digits and combining marks in page/database names and CMS routes, fixing Arabic-only titles failing during pull. Normalize equivalent spellings consistently and use a stable Notion ID when a resource title has no usable slug characters. Refreshed existing content uses the new rules too; accented/mixed-script routes can change, and the old addresses are kept as redirects. See [Unicode URL migration](docs/cms/routing.md#upgrading-an-existing-website).
- Verify external `link_mention` and `link_preview` values deserialize and render their text without requiring a Notion object ID; unknown mention types also retain their text instead of aborting rendering.

- Import and render native Notion tab blocks, including nested tabs, keyboard controls and links that reveal a hidden panel. Every panel stays in the static page, so readers without JavaScript, text output and print keep all content.
- Update the vendored Notion client to upstream `notion-sdk-net` main, preserving the HTTP-client lifetime fix and the existing JSON fixes. See [SDK provenance](Notion.Client/UPSTREAM.md).
- Fetch web bookmark previews during pull from Open Graph, Twitter Card and HTML metadata, and store them with the page so that rendering makes no destination requests.
- Add the optional **Keywords** CMS property. Authored phrases override automatic keyword extraction, and clearing them restores it.
- Remove a CMS row's cached page and route when its data source no longer returns it. Rows of other sources and databases are kept, and a missing source or failed query never prunes cached rows.
- Refresh a page's stored metadata when it moves or its properties change under an unchanged edit time, without downloading its body again.
- Omit the Authentication column from the rendered table of a registered CMS database.
- Install the Refined Navbar menu themes (`navbar_refined` with its product-card, compact and wide companions, `navbar_standard` and `navbar_bg_aux`) together with their public CSS and JavaScript, and offer them in the Themes options of a new `create-cms` database.

- Generate static article and category listings in slices of 20 summaries, with query-based Nginx pagination, unchanged article slugs, tracked output cleanup and offline file navigation.
- Supply missing breadcrumb and heading-based table-of-contents navigation on listed article pages while preserving authored navigation and heading anchors.
- Render native Notion Mermaid Code blocks in builds using the Mermaid-enabled renderer, with captions, hidden diagram source and per-diagram error fallback. Ordinary code remains code; no additional CLI command or CMS Theme is required.
- Publish returned browser assets beneath the public `render-assets/` directory, preserving web-server protection of the private `.localnotion` tree. Regenerate and transfer affected HTML and assets together when upgrading older output.
- Add `create-cms` to create an empty Notion website database with the canonical CMS schema and preset Type, Status, Tags and Themes options.
- Add `git` to view and change an existing repository's automatic commit and push settings without publishing content.
- Honor explicit `true` and `false` values for `--render` and `--fault-tolerant`, reject invalid values, and preserve their enabled defaults and bare-switch behavior.
- Refresh enabled NGINX hosting mappings and the sitemap after a successful full (`--all`) standalone render so newly created or renamed CMS pages use their current output files. Skip hosting generation and cleanup when a fault-tolerant batch contains render failures; targeted renders retain the previous hosting artifacts until a clean full render.
- Preserve framing tags on CMS rows and inherit Gallery headers through `@UseParentHeader`, while respecting explicit header selection and `@HideHeader`.
- Remove Local Notion's Enterprise/DRM dependencies, activation and license-enforced quotas. Preserve the GPL license, renderer linking exception and separately licensed dependency notices.
- Update the Local Notion logo and native application icon.
- Apply shared ReadyToRun publishing defaults across native archives, Docker and local deployment, with bundle compression disabled for the local Windows deployment to reduce startup allocation.
- Expand the CMS guide with schema, page composition, themes, media, hosting and clean rebuild procedures; document Git configuration and update native and Docker installation examples.

The release contains eight self-contained native archives, the Windows Docker launcher bundle, SHA-256 checksums and release metadata. The official Docker image targets `linux/amd64`. Check the metadata for the release's build number, source revision and immutable container digest.
