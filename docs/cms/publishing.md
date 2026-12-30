# Pull, render and publish

The repeatable workflow is: save in Notion, pull locally, inspect output, transfer it, activate the host and verify the served website. These stages have separate evidence.

## Check settings first

Confirm the repository and CMS database. Review Git enabled, automatic push, remote target and Nginx settings. In an existing repository, pull/render can also commit and publish when configured to do so. A command called pull is not necessarily download-only.

In Local Notion **1.7.0 and later**, `localnotion git --path "./website"` displays the supported Git settings. Add `--enabled false --push false` to disable automatic commits and pushes for later commands. The configuration command itself does not commit or push. Earlier releases, including `v1.6.3` (`1.6.3.7`), do not include it; check `localnotion git --help`. See [Git configuration](../git.md) for all options and standard Git setup.

For previews, use a separate repository or isolated copy with Git/push disabled and no deployment remote. Preserve real-site settings. Avoid concurrent writers and run Local Notion processes sequentially where shared application settings can be accessed by multiple invocations.

## Pull and render

After verifying the Notion save:

```sh
localnotion pull --all --path "./website"
```

In CMS mode, all targets the configured CMS. Pull renders by default. Keep credentials available through the supported key source; creation access does not prove access to every linked resource. A pull that could not download or render something lists it at the end and returns the exit code -9; what it did pull is kept and follows the configured Git behavior, so read the list before publishing. A Notion file whose stored copy is gone is listed this way, because Notion's storage answers it with an error; upload the file again in Notion (for a favicon, on the CMS database and its data source) and pull. Builds before this change (14 December 2026) saved that error as the file and returned 0. Use installed help for supported options before choosing force-download or rendering overrides.

### Fast pull

`--fast` pulls only what changed in Notion since the last completed pull of the CMS database:

```sh
localnotion pull --all --fast --path "./website"
```

A pull of the database records when it started, by database ID, in the JSON file `.localnotion/LASTSYNC` beside the registry, once it completes without a failure, whether or not anything changed. Git ignores that file, so a pull that changed nothing leaves nothing to commit, and a repository without it (a fresh clone) has never been synced: its next fast pull pulls everything and creates the file. A pull of single objects (`--objects`) leaves that record alone. A fast pull then lists every row, which finds new, changed, moved and deleted rows, and asks Notion's search for the pages and data sources edited since the minute of that record, less two minutes. Each page found is climbed through its parents to the CMS database; one of another site is ignored. The changed pages are pulled first, then every page and child database above them, deepest first and each once, and all of them are rendered again. An ancestor's body is downloaded only when its own edit time changed.

A database that a page shows has rows of its own, see [Databases on a page](routing.md#databases-on-a-page). A fast pull lists the rows of every such database with each pull, as it lists the rows of the CMS database, because Notion stamps neither the database nor the page when a row is added or deleted, and its search lists an edit late. A new or changed row is pulled, a row that is gone is removed, and the database and the pages above it are rendered again. A database that went to the trash is removed with its rows, and its page is read again. That costs one request for every hundred rows of each database. A linked database has no rows to list. When the rows that it shows changed, its views are read again and the page that shows it is rendered again.

Without a record, with `--force`, or when the database itself changed, a fast pull pulls everything as a normal pull does. Notion leaves no edit time when a page below a row is moved or deleted through the API, so a fast pull does not see that; a normal pull does. `sync --fast` polls the same way.

### Notion's private API

The official API, which the integration token signs, reads all content. A pull can also read the private API that Notion's own web application uses, signed with the `token_v2` cookie that a browser holds for `www.notion.so` once a user has signed in. The token is taken from `--token-v2` on the `pull` or `sync` line, then from a non-empty readable file named by `NOTION_TOKEN_V2_FILE`, then from your [user secrets](../../README.md#notion-credentials), where `init --token-v2` and `localnotion secrets set notion_token_v2` keep it as `notion_token_v2`, and last from the registry of a repository that an earlier release set up.

To get the token:

1. Sign in to <https://www.notion.so> in a browser, as a user who can see the pages of the website.
2. Open the developer tools with F12.
3. In Chrome or Edge open **Application**, then **Cookies**, then `https://www.notion.so`. In Firefox open **Storage**, then **Cookies**.
4. Copy the value of the cookie named `token_v2`.

The token stops working when that user signs out of Notion, and a new one is then needed. Keep it in your user secrets, for every repository you use, or name a file that holds it:

```sh
localnotion secrets set notion_token_v2
```

Code that uses `LocalNotion.Core` can still keep a token in a repository's registry: `LocalNotionRepository.CreateNew(..., notionTokenV2: token)` stores it with a new repository, and `repository.UpdateNotionTokenV2(token)` followed by `SaveAsync()` sets, replaces or (with an empty value) forgets it on one that exists. The next `localnotion pull` of that repository moves it into the user secrets.

```sh
export NOTION_TOKEN_V2_FILE="../private/notion-token-v2.txt"
localnotion pull --all --fast --path "./website"
```

In PowerShell, set the variable with `$env:NOTION_TOKEN_V2_FILE = "../private/notion-token-v2.txt"` before the same command. The Docker launcher and the compose file mount only the integration token, so a container reads the private API with a token kept in the user secrets of its state volume (see the [Docker guide](../../docker/README.md#run-commands-against-a-repository)), or with a file that you mount and name in the container's `NOTION_TOKEN_V2_FILE` yourself.

Nothing fails without the token, but a lot of what Notion shows cannot be read. An `init` or a pull that finds no token warns of it: it lists the three ways of giving one, names what will be missed and says where the cookie is found. At a console where a person can answer, it then asks for the token: paste it and press Enter, or press Enter alone to go on without it. What is pasted does not show. The token is kept in your user secrets as `notion_token_v2`, so the next pull of every repository has it. A `sync` asks once and not again at every poll. A command whose input or output is redirected, as in a script, a service or a container, asks nobody and goes on with the official API alone.

A fast pull with a token first asks Notion for the record of every page, database, data source and view that the repository holds, a hundred per request, and compares each record's version with the one that the last pull recorded in `.localnotion/LASTSYNC`. An object whose version changed is pulled although the search has not listed it yet, and a page that went to the trash is removed from the repository. An object without a recorded version is pulled when Notion stamped its last edit in the minute of its last pull or later.

A view keeps its version with the view itself, on the database object. The official API reports nothing for a database when its author edits, adds, deletes or reorders a view, so the version of the view and of the database is the only sign of it. A fast pull that finds such a change reads the views of that database again, with the pages each shows, and renders the database and the pages that show it. It does not list the rows again.

The order of the rows of a CMS database is the order of its first view, as [Set the Order in the First View](index.md#set-the-order-in-the-first-view) describes. A standard pull asks Notion for that order every time, because dragging a row changes neither the row nor the database. A fast pull with a token sees the drag in the version of the view. A fast pull without a token asks for that order as well, for the CMS database and for every database on a page, which is one more request per database. Any other edit of a view, such as a filter, a sort, a hidden column or a new tab, changes nothing that the official API reports. Without a token it shows once a row of that database changed, or after a pull with `--force`. A standard pull reads the views of a linked database every time.

Every pull with a token also stores, with the objects of a page, what only the private API tells:

| Object | What is stored |
| --- | --- |
| Page | Its workspace, full width, small text, font, cover position and the position of its cover on a card |
| Block | Its version and workspace, width, height, aspect ratio, alignment and whether it spans the page |
| Bookmark | The title, description, icon and image of the preview that Notion shows |
| Code block | Whether its lines wrap |
| Column | Its share of the width of its row of columns |
| Table | The width and color of each column its author resized; a table with widths draws every other column at Notion's 120 pixels |
| View | Its version and workspace, the order its author gave its groups with the groups hidden, and the order rows were dragged into |

The rendered pages use the sizes, the cover position, the column shares and the arrangement of views, and a page is drawn in the text size and font it has in Notion. A backup also shows whether a page is full width, while a website keeps one width for every page (see [Page width, text size and font](customization.md#page-width-text-size-and-font)). Without a token each of them falls back to what its theme sets, and the tabs of a database stand in the order the official API lists them.

A pull reads the private record of a page together with its body, and the page keeps what is stored until its body is read again. That happens after an edit of the page, when a fast pull with a token finds a new version of it, when a fast pull finds that a page or database it showed is gone, and with `--force`. A page can also differ at an unchanged edit time. Every row does after a column was added to its database or removed from it, because Notion stamps none of them. The pull then stores the new properties, icon, cover and parent, and leaves the body and the rest of the page as they are.

The private API only tells a pull where to look, and each changed object is read through the official API. When the private API fails, for example because the token expired, the pull warns and goes on with the official API alone. After three failures in a row it leaves the private API alone for the rest of that pull.

The cookie grants the whole account of its user, while an integration token reaches only what was shared with the integration, and it is withdrawn only by signing that user out of every Notion session. Sign in as a user who sees no more than the website needs. Your user secrets keep the token outside every repository, so a commit or a push never carries it. A token that an earlier release stored in the registry was committed and pushed with the repository, and its history still holds it after a pull moves it into the user secrets, so it reaches whoever can read the repository, its Git remotes and the host that serves it. Keep those private and keep `/.localnotion/` denied by the web server, as the generated `nginx.conf` does (see [Keep private repository files inaccessible](#keep-private-repository-files-inaccessible)). A token named by `NOTION_TOKEN_V2_FILE` stays outside the repository. The private API is not a published contract, so Notion can change it without notice.

To rebuild from stored state without fetching Notion changes:

```sh
localnotion render --all --path "./website"
```

Render is useful after theme edits but cannot fetch recent editorial changes. It can still trigger configured Git behavior. Continuous `sync` polls until stopped; introduce it after a manual cycle works and its publication effects are understood.

## Inspect output and transfer

Check the complete affected route, its framing, section order, links, metadata, assets and narrow-screen layout. Shared framing can affect many routes; an `empty` section can intentionally show no text. The website profile produces hosted links, so opening a file directly is not equivalent to serving its intended HTTP paths. Use an appropriate preview or staging host.

Deployment is configured separately. A private Git receiver that updates a checked-out branch is one arrangement; copying an approved generated artifact is another. Verify target remote/branch and receiver state. Transfer all required HTML, assets, media and route mappings, not just the visible page file.

Pages containing Mermaid definitions also need their emitted public `render-assets/` files, even when the rest of an online site uses CDN-hosted themes. Publish the HTML and its hashed runtime directory together, including license notices. Keep `.localnotion` inaccessible publicly; exposing private configuration is not an asset-hosting fix. Check a diagram and its runtime requests in the served page. See [Mermaid requirements](../renderer.md#mermaid-code-blocks).

## Host the theme files with the website

By default, the pages of a website load their theme files from the Sphere 10 CDN, and theme packages load theirs from the website's own `/themes/` folder. A website can host all of them:

```sh
localnotion themes --path "./website" --hosting local
localnotion render --all --path "./website"
```

The first command changes the repository setting and nothing else. The second writes the theme files to `render-assets/`, one folder per theme, and renders the pages with addresses below it. Commands that render single pages also use the new setting, and the other pages keep their CDN addresses until they are rendered. Both kinds work side by side. With `--hosting cdn` and another full render the website returns to the CDN.

Publish `render-assets/` together with the pages. When Nginx generation is enabled, `ln-urls.conf` gains a location for the folder, which lets browsers keep the files without asking again. This is safe because the folder of a theme is named after the content of its files. Earlier folders are not deleted, since pages that have not been rendered again still use them. A full render of a CMS website renders its `cms/` pages. Raw exports under `pages/` and `databases/` keep their addresses until they are pulled or rendered by their ID.

A website hosts the theme files of its own `.localnotion/themes` folder, which may be older than what the CDN serves. `themes --hosting local` names the built-in stylesheets and scripts that the repository has another version of. Compare the pages before publishing. To take a built-in file, delete the extracted one and open the repository with any command, which extracts it again.

Some things keep their own network requirements: embedded videos and posts, the article search, images of other websites, and scripts or fonts that the website's Internal pages inject. Templates are extracted too and keep the addresses they have. In a website that was created before this setting existed, `carousel_particles/carousel_pre_end.inc`, `link_detect_appstores/section_post.inc` and `cms/resources/css/cms.css` name jsDelivr until they are refreshed. If `base_url` names another host than the one a visitor uses, browsers refuse the fonts of the theme files, so use one host or a relative base URL such as `/`.

## View the website from a folder, without a web server or a network

A copy of the website can be opened from disk: `cms/index.html` in a browser, with every page, image, stylesheet and script in the same folder tree. Create it as its own repository, with the Offline profile and the CMS database of the website:

```sh
localnotion init --path "./website-offline" --profile offline --cms <database id> --key <integration key>
localnotion pull --all --path "./website-offline"
```

Before the pull, copy the live repository's `.localnotion/themes` folder and its `themes/` folder into the new one, so the copy uses the very theme files of the website: the templates and public files of its theme packages, and its own page wrappers. The wrappers matter. A website that was created with an older Local Notion has wrappers without a doctype, which lays its pages out in the browser's quirks mode, and the wrappers of a new repository have one. With the new wrappers every height that a theme gives in percent comes out differently, such as a header of 75%. Local Notion keeps the files that are already there and adds only the ones that are missing.

What makes the copy work from a folder:

- **Links between pages.** A link to another page of the website leads to that page's file in `cms/`, whether the author linked the Notion page or typed the address of the site, such as `/products/tool`. The breadcrumb has the trail of the site, with the listing pages of its categories.
- **Addresses that begin with a slash.** A browser resolves `/themes/site/site.css` against the root of the drive when the page comes from a folder. In an offline page every such address that names a page of the website, a downloaded file or a file in the repository's folder is replaced by the path to it. This covers the theme packages, which address their own files that way, and the cover and icon that a page recorded while the repository was online. An address that names nothing in the repository stays as it is.
- **Files of other websites.** The Offline profile downloads external images and files, the preview image and site icon of every bookmark, and the icon of a callout, whether it is an image of another website or one of Notion's icon library. An address whose last part is no usable file name, such as the encoded text of a PlantUML diagram, is stored under a short generated name with the extension of its content type.
- **Embeds.** A YouTube, Vimeo, Rumble, BitChute or X embed shows the address of the video or post as a link. The article and library search boxes are hidden, because they hand the query to a web search of the site's address.
- **Tracking.** The offline page template has no tag manager.

What still needs a network, by its nature: HTML that an author injects through a `code_inject` block and that loads from another site, such as a form service, and links that lead to the web. A repository that was created as an online website keeps the theme files it extracted and the names of the files it downloaded, so make the offline copy a new repository instead of changing the mode of an old one.

## Nginx activation

For a **new, empty repository folder**, choose hosting generation and the public base URL before its first initialization. For example, after creating the empty folder:

```powershell
$notionKey = (Get-Content -LiteralPath $env:NOTION_API_KEY_FILE -Raw).Trim()
localnotion init --cms "NEW_DATABASE_UUID" --profile website --path "./website" --nginx --override-base-url "https://www.example.com" --key $notionKey
Remove-Variable notionKey
```

Replace the example domain and database ID, and set `NOTION_API_KEY_FILE` to the protected key file described in [Create a blank CMS](create-a-cms.md). The PowerShell recipe explicitly supplies `init --key`; `init` does not resolve that environment variable itself. This generates hosting configuration, not a server installation or activation. Preserve an existing repository's configuration rather than reinitializing it.

`--git` optionally enables automatic change tracking/commits; configure Git identity first. `--git-push` additionally enables automatic pushes and should be used only when the intended deployment remote and branch are ready. These options are deliberately omitted from the example: enabling them changes later commands' publication effects.

When enabled, Nginx generation writes configuration under `.localnotion/nginx/conf`, including `ln-urls.conf`. The active host must include the correct mappings and serve the expected output paths.

Article collections generate separate static listing documents of up to 20 summaries each. Their generated routes use query selectors such as `/articles?page=2`, preserving all article slugs. Publish every tracked slice together with `ln-urls.conf`; the query selector must reach the Nginx origin, and any HTML cache must distinguish it. Existing listing authorization also applies to extra backing files. See [Article collections and static pagination](articles.md) for query behavior, offline exports and rebuild checks.

Files on disk and active configuration are different states. Some installations monitor changes and reload; others restart a per-site container. Check the actual service, script, watched path and target. Validate configuration before activation and verify that only the intended site changed.

Individually mounted Docker configuration files can retain old file bindings after a host-side atomic replacement. If host/container bytes differ, repair the mount/activation arrangement; a targeted container restart can be one remedy. A successful reload alone does not prove the container sees the new file.

### Redirects file

Generation also writes `ln-redirects.conf`, the redirects from [old addresses](routing.md#redirects-from-old-addresses), and `ln-urls.conf` ends with `include ln-redirects*.conf;`. Nginx resolves that relative to its configuration directory, so the redirects file must sit beside `ln-urls.conf` there. A host that mounts configuration files one by one needs a mount for it too, for example `/root/websites/<domain>/.localnotion/nginx/conf/ln-redirects.conf` at `/etc/nginx/ln-redirects.conf`, read-only. Adding a mount to an existing Docker container means recreating it with its other settings unchanged. The include names a file pattern, so a host without the file keeps running and serves no redirects until it is mounted. Publish the redirects file together with `ln-urls.conf`.

DNS, TLS and reverse proxies are separate host responsibilities. Ensure the public hostname reaches the intended site service. The creation command provisions none of these systems.

### Keep private repository files inaccessible

The generator includes these restrictions in a newly created `nginx.conf`. They deny both each private directory's own URL and every path beneath it. The generated route mappings and public theme assets remain separate.

```nginx
location = /.localnotion { return 404; }
location ^~ /.localnotion/ { return 404; }
location = /.git { return 404; }
location ^~ /.git/ { return 404; }
```

Generation otherwise preserves existing `nginx.conf` and `mime.types` files. A configuration written before these rules existed gets them when a render, pull, remove or `cms` command next updates the hosting files: the missing locations go in front of its one `include ln-urls.conf;` line, with that line's indentation and the file's line endings, and nothing else in the file changes. A location the configuration already declares for one of these paths, whatever it answers, counts as present, because Nginx refuses a second location of the same path. A configuration that does not include `ln-urls.conf` exactly once is left unchanged with a warning; add the missing restrictions inside its `server` block yourself. Do not delete the hosting folder or replace the whole configuration to obtain these four rules.

The added rules change only the repository's copy. They reach the host when the changed `nginx.conf` is published, and take effect only once the host's Nginx loads it.

Validate the configuration with `nginx -t`, activate it on the intended host, then check that requests to `/.localnotion`, `/.localnotion/registry.json`, `/.git` and `/.git/config` return a denial, while ordinary pages and public assets still load. Verify both the origin service and the public hostname: a proxy response can conceal an exposed origin. Do not print, save or include the response body when testing a potentially exposed private file. For file-mounted containers, also verify that the container sees the updated configuration before activation.

### What is not published has no address

A pull stores and renders every row of the CMS database, whatever its Status, under the folder that Nginx serves. Since 1.10.0 the generated `ln-urls.conf` keeps the following away from visitors:

- the CMS database itself;
- a row whose Status is not Published, or whose Publish On date is still in the future;
- every page and database beneath such a row, at any depth;
- a file that only such rows, or what they hold, use. A file that a published page also uses stays served, and so do the icon and cover of the CMS database, which every page of the website shows.

None of these gets a route. Because their files lie below the served root, each of their folders is also denied with everything in it, and answers as a missing page does:

```nginx
# Not published: the CMS database, the rows that are not Published and due, and what those rows hold. Written again by every pull.
location ^~ "/databases/0f6c1d6e-7c1b-4f4e-9d0b-2f5f0e1b7a10/" { return 404; }
location ^~ "/pages/5a0e7a53-9d1c-4a59-8d57-6a0f8c2d4b11/" { return 404; }
```

A repository whose pages share one folder (`use_page_id_folders` off) gets one `location =` for each rendered file instead. A page of the website that the last render composed only of rows that have since left publication loses its route too.

Every pull, render, remove and `cms` command that updates the hosting files writes these lines again from the rows as they are then, so nothing has to be kept by hand:

- A draft is no preview link. Read it from the files on disk, or publish it with an [Authentication](#authentication-and-secrets) credential.
- A row with a Publish On date in the future opens with the first pull after that date, not at the date itself.
- Setting a row to Draft, QA or Hidden closes it with the next pull, once the host has loaded the new `ln-urls.conf`.
- Content inside a published row stays open: its child pages, the databases it shows and their rows. Give content its own CMS row to control it separately.

A page that is served and links a page that is not shows the text of the link without the link, and a mention shows the name of the page. The pull log warns once for each page and target, for example `'Pricing' links 'Roadmap' (…), which the website does not serve because it is not published. The link is drawn as text.` Pages that are not served themselves keep their links, so a draft and its child pages can still be read from disk. A page that was rendered while its target was unpublished keeps the plain text until it is rendered again.

If the host's own `nginx.conf` already has a hand-written rule for one of these folders, remove it once the generated rules are active: Nginx refuses to start when the same location is declared twice, with the same modifier and path. Run `nginx -t` before activating.

These rules exist only for Nginx. Local Notion generates no configuration for Apache or any other server, so a host that serves the repository folder another way serves these files unless its own configuration denies them. Verify on the origin and on the public hostname that the address of the CMS database and of a draft row are refused, without printing the response body.

## Authentication and secrets

Publication, privacy and authentication are separate:

| Mechanism | Controls | Limit |
| --- | --- | --- |
| Status/Publish On | Inclusion of content and framing during regeneration, and whether the generated Nginx mappings serve the row and what it holds | Takes effect with the next pull; only effective when the active host uses those mappings |
| `@Private` | Sitemap exclusion, inherited by descendants | Does not deny direct access or remove files |
| Authentication | Credentials in applicable generated host mappings | Only effective when the active host uses those mappings |

Authentication is rich text. The current Nginx integration uses a `username:password` value as an HTTP Basic credential. The first colon separates them, so the password can contain others, and spaces around either do not count. One word without a colon is both the user name and the password. It is not an encrypted account store or multi-user identity service. Each independently authored CMS Page uses its own Authentication value: a protected `/private` Page does not automatically protect a separate `/private/child` CMS row. Native Notion child pages inside a CMS row inherit that row's authentication when parsed. Sectioned pages, galleries and books combine authentication from their included parts; different values do not establish independent valid logins. Set the intended credentials on every independent protected CMS page and relevant section/part, then test each route. Ordinary non-CMS resources use Notion ancestry for inheritance.

Use HTTPS. Verify unauthenticated denial and authorized access after deployment, including child pages, attachments and alternate file URLs. An authorized HTTP 200 is not evidence that unauthorized access is denied.

Generated Nginx mappings protect both an authenticated route and its repository-relative backing-file URL with the same credential and MIME policy. This also covers raw pages with inherited authentication and the files of protected pages. Physical file locations retain their case and literal filename characters; spaces are quoted in the configuration rather than URL-encoded. Existing route entries retain their order and content. Incompatible policies for a shared target, a conflicting physical URL, an escaping path or unsupported protected-path syntax stop generation before replacing the existing mappings. Resolve the source conflict and regenerate; do not hand-edit a generated map as the durable fix. After upgrading the generator, regenerate, validate and activate the host configuration, then test anonymous requests to both forms of URL.

A file asks for a credential when a protected page names it, as an image, an attachment, a cover, an icon or a property, and no public page shows it. It accepts the credential of every protected page that names it or shows it, so the visitors of each see a picture that several share. A file that a public page shows as well stays public, because its visitors would otherwise be asked for a password. That includes the cover of a protected article in a public listing and the icon of a protected page in public navigation. Files that no page names any more also stay public. Local Notion decides this from the stored content and the rendered pages when it generates the hosting files, so it covers files pulled by earlier releases.

Registries, cached objects, Authentication values, generated mappings and Git history may contain secrets. Basic Authorization encoding is reversible. Keep operational repositories private, protect key files, and avoid full config/object dumps in screenshots/logs/issues. Configure the host to deny access to `.localnotion`, Git metadata and secret files. Check that alternate static-file paths do not bypass route authorization.

## Verify each boundary

| Stage | Evidence |
| --- | --- |
| Notion save | Reload the owning page; exact change persists |
| Pull | Current content exists in the selected local repository |
| Render | Generated route contains the intended composition/content |
| Transfer | Receiver files/revision match approved output |
| Activation | Active server/container uses deployed config and files |
| Public serving | HTTPS content, assets and restrictions behave correctly |

For a first staging cycle use a harmless recognizable test sentence, then remove it through Notion and complete the cycle again. A matching Git revision or HTTP 200 alone does not prove visible success.

## Rollback

Know the previous deployable state. Host-only rollback can be overwritten by the next sync if Notion still contains the new content. Decide which authoring/generation/deployment states must change, verify the served result and resume automation deliberately. See [troubleshooting](troubleshooting.md).

## Clean rebuild and optional outage test

See [Rebuild a staging website from scratch](rebuilding.md) for a complete recovery-copy, empty-publication and fresh-pull workflow. It explains how to retain private configuration, custom themes and Git history while clearing local resource indexes, keep automatic Git disabled during generation, inspect logs and output, then publish and verify the replacement. Publishing an empty payload deliberately causes downtime and is an optional staging test, not a routine update requirement.

## Embedded detail pages

Keep related detail content in a native child Page when it belongs to a Section but needs its own destination. Leave **Custom Slug** unset: LocalNotion calculates the child address from the parent and title. Link an overview menu to the saved Heading 1 block inside that Page; preserve its block ID when editing the heading.

To omit the child Page's inline widget from the overview, select `@HideEmbeddedPages` on the containing Section in **Tags**. It is a behavior control, not a Theme; LocalNotion projects it to `Page.HideEmbeddedPages` without changing the Theme selection. The child still publishes normally. This setting does not provide privacy or authentication. See [the renderer contract](../renderer-themes.md#hiding-embedded-page-references) for scope, migration from the mistaken development Theme, and the separate `embedded_page_themes` Internal setting for real presentation packages.

After moving an existing datasource Page into a native Page, verify its saved parent and title-only properties, then pull and check the calculated route. A cached `custom_slug` value can be calculated output; it is not evidence of an authored Custom Slug. Verify existing content, heading IDs and menu references, then inspect the published desktop and mobile destinations and the overview independently.
