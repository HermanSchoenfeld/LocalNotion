# Local Notion

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/branding/local-notion-logo-dark.svg">
  <img src="assets/branding/local-notion-logo.svg" alt="Local Notion" width="420">
</picture>

**[Product page and documentation](https://sphere10.com/products/localnotion)**

Local Notion is an open-source command-line tool for keeping Notion content on your own storage and using it for backups, offline reading, websites, and applications.

The official repository is [Sphere10/LocalNotion](https://github.com/Sphere10/LocalNotion). The original [HermanSchoenfeld/LocalNotion](https://github.com/HermanSchoenfeld/LocalNotion) repository remains the upstream source.

## Features

- **Local backups:** Download pages, databases, attachments, and underlying objects.
- **Continuous synchronization:** Poll Notion for changes and update your local repository.
- **HTML export:** Browse downloaded content without depending on Notion's renderer.
- **Mermaid diagrams:** Render diagrams authored in native Notion Code blocks, with captions and independent error handling. Requires a [Mermaid-enabled build](docs/renderer.md#availability).
- **Custom themes:** Control the appearance of exported pages and databases.
- **Offline publications:** Create linked HTML for e-books, manuals, and other distributable content.
- **Website content:** Use Notion as a CMS and generate HTML for a web server.
- **Application integration:** Download and render content for users of your own backend.
- **Git history:** Track changes to local content through Git.

Workspace restore is listed as **coming soon** on the [Local Notion product page](https://sphere10.com/products/localnotion).

## Standalone renderer

LocalNotion uses the MIT-licensed Sphere10.Framework.Web.VisualRenderer library from the public Sphere10 Framework NuGet packages. See [rendering integration](docs/renderer.md).

## Native downloads

Download a native archive to run Local Notion directly on Windows, Linux, or macOS. Unified releases use the same asset names, so these links follow the latest published GitHub release.

| Platform | Download |
| --- | --- |
| Windows x64 | [localnotion-win-x64.zip](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-win-x64.zip) |
| Windows x86 | [localnotion-win-x86.zip](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-win-x86.zip) |
| Windows ARM64 | [localnotion-win-arm64.zip](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-win-arm64.zip) |
| Linux x64 | [localnotion-linux-x64.tar.gz](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-linux-x64.tar.gz) |
| Linux ARM64 | [localnotion-linux-arm64.tar.gz](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-linux-arm64.tar.gz) |
| Linux ARM | [localnotion-linux-arm.tar.gz](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-linux-arm.tar.gz) |
| macOS Intel | [localnotion-osx-x64.tar.gz](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-osx-x64.tar.gz) |
| macOS Apple Silicon | [localnotion-osx-arm64.tar.gz](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-osx-arm64.tar.gz) |

Each unified release includes release notes, [SHA-256 checksums](https://github.com/Sphere10/LocalNotion/releases/latest/download/SHA256SUMS.txt), and [release metadata](https://github.com/Sphere10/LocalNotion/releases/latest/download/release.json). Browse [all releases](https://github.com/Sphere10/LocalNotion/releases) for earlier versions.

See the [changelog](CHANGELOG.md) for the command, CMS and packaging changes of each version.

To run Local Notion in a container instead, see [Get started with Docker](#get-started-with-docker).

Extract the complete archive and keep native libraries and supporting files beside the executable. Run `.\localnotion.exe --help` on Windows or `./localnotion --help` on Linux/macOS for portable use. A separate .NET installation is not required. macOS archives are unsigned and are not notarized by Apple.

### Install for your user

The installers keep earlier installations, and the README included in each archive explains the version directories and PATH setup.

**Windows.** From the extracted directory, run:

```powershell
.\install.bat
```

`-InstallRoot <directory>` selects another installation folder, and `-NoPath` leaves your user PATH unchanged:

```powershell
.\install.bat -InstallRoot "D:\Apps\LocalNotion" -NoPath
```

**Linux and macOS.** From the extracted directory, run:

```sh
sh ./install.sh
```

`--prefix <directory>` installs somewhere other than `~/.local`:

```sh
sh ./install.sh --prefix /opt/localnotion
```

## Get started with Docker

Use Docker to run Local Notion as a normal command or a background synchronization service. On Windows, start Docker Desktop in **Linux containers** mode. The official image targets **linux/amd64**.

### Run the image

The official stable image is `ghcr.io/sphere10/local-notion:latest`. Native archives and the Docker launcher bundle are published together on [GitHub Releases](https://github.com/Sphere10/LocalNotion/releases). Newer stable releases update `latest` automatically.

```powershell
docker pull ghcr.io/sphere10/local-notion:latest
docker run --rm --mount type=volume,source=local-notion-state,target=/var/lib/localnotion ghcr.io/sphere10/local-notion:latest --version
docker run --rm -it --mount type=volume,source=local-notion-state,target=/var/lib/localnotion ghcr.io/sphere10/local-notion:latest secrets set notion_api_key
```

The image keeps its state, including your [user secrets](#notion-credentials), in `/var/lib/localnotion`, which it declares a volume. Name that volume in every `docker run`, as above: `--rm` deletes an unnamed volume with its container, and the secrets with it.

For repeatable deployments, select an explicit published image version such as `ghcr.io/sphere10/local-notion:1.8.1`, or the immutable image digest recorded in that release's metadata.

### Install the Windows `localnotion` command

The Docker launcher gives Windows a `localnotion` command that runs the image. Download the [Docker launcher installer](https://github.com/Sphere10/LocalNotion/releases/latest/download/localnotion-docker-windows.zip), extract the entire ZIP, and run this from its directory:

```powershell
.\install.bat
```

The installer pulls the image version recorded in the bundle, installs the launcher for your user, and adds it to your user PATH. The bundle includes the launcher source and scripts; no repository checkout or separate .NET SDK is required. Open a new terminal, then run:

```powershell
localnotion --version
localnotion --help
```

The command uses your current folder, or the folder selected by `--path`. The background service keeps a separate repository under `.docker/data`. The [Docker guide](docker/README.md) covers both modes, token setup, importing data, updates, and Git authentication.

### Build the image from source

From a source checkout, build and install the local image:

```powershell
.\docker\install-cli.ps1 -Image local-notion:latest -BuildImage
```

The **Other > Docker** solution folder contains the Docker configuration and Windows launcher source, scripts, and guide. These are solution items for browsing and editing. Use the [launcher installer](docker/README.md#how-the-windows-launcher-is-built) to build and install the Docker-backed Windows command; a normal solution build builds the application projects.

## Screenshots

[![Local Notion Screenshot 1](https://sphere10.com/files/3effe161-c70b-486e-9921-7e26b5fee9dd/Screenshot_1_-_1366x768.webp)](https://sphere10.com/products/localnotion)

[![Local Notion Screenshot 2](https://sphere10.com/files/21d5ba17-2a9c-4be9-940f-452be3ff433f/Screenshot_2_-_1366x768.webp)](https://sphere10.com/products/localnotion)

[![Local Notion Screenshot 3](https://sphere10.com/files/2038f1c0-2830-422b-baa7-d4132ca8ccce/Screenshot_3_-_1366x768.webp)](https://sphere10.com/products/localnotion)

## Documentation & Resources

Use the [Local Notion product page](https://sphere10.com/products/localnotion) for the product overview, and these guides for setup and operation:

- [How Local Notion Works](https://sphere10.com/products/localnotion/how-local-notion-works): repositories, stored files, themes, and rendering profiles.
- [Getting Started](https://sphere10.com/products/localnotion/getting-started): create a Notion integration and grant it access to your content.
- [Local Notion Manual](https://sphere10.com/products/localnotion/local-notion-manual): installation, CLI commands, and rendering options.
- [CMS guide](docs/cms/index.md): create a website database, understand its fields, compose pages and shared framing, select themes, and publish a Notion-authored website.

### Create a website CMS

`cms --add` creates one empty Notion database with the canonical website schema and preset Type, Status, Tags, and Themes options. Connect your Notion integration to the intended parent page first. Keep its token in your [user secrets](#notion-credentials) with `localnotion secrets set notion_api_key`, or put it in a private file and set `NOTION_API_KEY_FILE` to that file's path, then run:

```bash
localnotion cms --add --parent <notion-page-id> --title "My Website"
```

Releases 1.7.0 to 1.8.1 also had `create-cms` for this; `cms --add` replaced it. The `cms` command also manages the database that an existing repository publishes:

| Command | Effect |
|---------|--------|
| `localnotion cms` | Displays the repository's CMS database. |
| `localnotion cms --register <database-id>` | Publishes the database as the repository's website. |
| `localnotion cms --unregister` | Stops publishing it and keeps what was pulled. |
| `localnotion cms --remove` | Unregisters it and deletes what was pulled from it. Notion is not changed. |
| `localnotion cms --fix` | Adds the properties and choices the database lacks in Notion, and reports what else differs. |

See [managing the CMS database](docs/cms/create-a-cms.md#manage-the-cms-database-of-a-repository) for what each of them does to the repository and to Notion.

The creation command prints the new database ID and URL. It leaves zero active content rows; one temporary setup row is retained in Notion's Trash to work around its 100-option request limit. It does not copy existing website content, initialize a local repository, or publish a website. See [Create a CMS](docs/cms/create-a-cms.md) for credentials, required permissions, version availability, and the next steps. [Build your first website](docs/cms/first-website.md) provides a complete example.

Local Notion 1.7.0 and later includes refined and standard menu layouts, optional linked product cards, compact/wide modifiers and an auxiliary-colour menu surface. Creating or opening a local repository installs their matching templates and public assets while preserving existing overrides. Choose these options on the NavBar row's **Themes**, with the existing `color_aux_*` palette where needed. See [menu layout and colours](docs/cms/headers-and-navigation.md#choose-the-menu-layout-and-colours).

## Build From Source

### Prerequisites

- Windows, Linux, or macOS
- **.NET 11 SDK** (the SDK version is selected by [global.json](global.json))
- Visual Studio 2026 (18.0+) for optional Windows IDE builds

> **Note:** Every project of the solution targets **.NET 11**. Install the .NET 11 SDK selected by global.json to build it.

### Framework dependency and build modes

LocalNotion has no Enterprise package, license activation, repository quota or
page quota. It uses the MIT Framework application lifecycle and the independently
MIT Sphere10.Framework.Web.VisualRenderer library.

By default every build restores the public Sphere10 Framework packages from
[NuGet.org](https://www.nuget.org/packages/Sphere10.Framework) at the one exact
version that [Directory.Build.props](Directory.Build.props) selects in
`Sphere10FrameworkVersion` (currently **3.3.0**). `Sphere10.Framework`,
`Sphere10.Framework.Data`, `Sphere10.Framework.Application`,
`Sphere10.Framework.Web.VisualRenderer` and the Notion client
`Sphere10.Framework.Web.Notion` always use that same version.
[NuGet.Config](NuGet.Config) restores every package from NuGet.org, so no Framework
checkout, private feed, Enterprise package or product key is needed. Framework.Application
3.1.2 still contains legacy DRM and is rejected; the version must be 3.1.3 or later.

To try another published Framework build, such as a CI prerelease, pass its exact
version: `-p:Sphere10FrameworkVersion=3.2.1-ci.<run>.<id>.<attempt>`. To build against
Framework source instead, for example while changing Framework and Local Notion
together, pass `-p:UseSphere10FrameworkSource=true`. Source mode uses a sibling
`../Framework` checkout, or the one named by `-p:Sphere10FrameworkRoot=/absolute/path/to/Framework`.
That checkout must contain `src/Sphere10.Framework`, `src/Sphere10.Framework.Data`,
`src/Sphere10.Framework.Application`, `src/Sphere10.Framework.Web.VisualRenderer` and
`src/Sphere10.Framework.Web.Notion`, with the DRM implementation removed from Application. The public source is
[HermanSchoenfeld/Sphere10.Framework](https://github.com/HermanSchoenfeld/Sphere10.Framework);
each NuGet release is built from its `v<version>` tag. Releases and CI always build
in package mode.

### Build (CLI)

From the repository root:

```bash
dotnet build LocalNotion.sln -c Release -p:BuildNumber=0 -p:BuildRevision=0
dotnet test tests/LocalNotion.Core.Tests/LocalNotion.Core.Tests.csproj -c Release -p:BuildNumber=0 -p:BuildRevision=0
```

Add `-p:UseSphere10FrameworkSource=true` to either command to use Framework source.
Explicit build numbers avoid incrementing the checkout's local build counter. See
[renderer build modes](docs/renderer.md#building) for the shared Framework source/package configuration.

### Run

```bash
dotnet run --project LocalNotion.CLI/LocalNotion.CLI.csproj -c Debug -p:BuildNumber=0 -p:BuildRevision=0 -- --help
```

### Build (Visual Studio)

1. Open the solution (`LocalNotion.sln`) in Visual Studio.
2. Set `LocalNotion.CLI` as the startup project.
3. Build with **Build > Build Solution**.
4. Run with **Debug > Start Without Debugging**.

### Continuous integration and releases

GitHub Actions builds and publishes Local Notion; the scripts it runs also work locally.

| Workflow | Runs on | What it does |
| --- | --- | --- |
| [CI](.github/workflows/ci.yml) | Every push to `master`, every pull request, manual runs | Runs the release script regressions, builds and tests the solution on Linux and Windows against the public Framework packages, packages the self-contained CLI for each runner as the release does, and builds and smoke-tests the Docker image without publishing it. |
| [Build and release Local Notion](.github/workflows/release.yml) | `v*` tags, pull requests that change the build, manual runs | Builds and tests the eight native archives and the Docker image. On a tag it publishes the GitHub release, pushes `ghcr.io/sphere10/local-notion:<version>` and `:sha-<commit>`, and moves `:latest` to a newer stable release. |
| [Retry release publication](.github/workflows/release-retry.yml) | Manual runs | Republishes a tagged run's original tested artifacts after a failed publication step. |

To release, update `Version.props` and the [changelog](CHANGELOG.md), commit, and run
[build/release.ps1](build/release.ps1) from a clean checkout of `master`. It creates the
annotated `v<version>` tag and pushes it atomically with `master`, which starts the
release workflow. Pass `-Remote <name>` when the official remote is not called `origin`,
and `-WhatIf` to preview. Package one platform locally with `publish-win-x64.bat` (or
`build/package.ps1 -Runtime <rid>`), all eight with `publish-all.bat`, and install the
Windows build into Program Files with `deploy-locally.ps1`. The
[build and release guide](build/README.md) describes each script.

## Usage

Local Notion is operated via a command-line interface that works similarly to Git.

### Quick Start

1. **Create a Notion Integration** in the [Notion Developer Portal](https://www.notion.so/my-integrations).
2. **Copy the integration token** (Internal Integration Secret).
3. **Share pages/databases** with your integration so it can access them.

### Initialize a Local Notion Repository

```bash
localnotion init -k secret_YourIntegrationToken
```

### Notion credentials

The integration token and the optional [`token_v2` cookie](#notions-private-api-optional) are kept in your user secrets: one encrypted file for every repository you use, outside them all. `init --key` and `init --token-v2` keep what they are given there, and the `secrets` command stores, removes and lists them. A person types or pastes the value at a hidden prompt, and a script pipes it in, so it never appears on the command line or in shell history:

```bash
localnotion secrets set notion_api_key
cat ../private/notion-token-v2.txt | localnotion secrets set notion_token_v2
localnotion secrets list
localnotion secrets remove notion_token_v2
```

A command uses the first credential it finds: the `--key` or `--token-v2` option, the file that `NOTION_API_KEY_FILE` or `NOTION_TOKEN_V2_FILE` names, your user secrets, and last the repository's `registry.json` of an earlier release.

The secrets file is `user_secrets.dat` in your Local Notion data folder: `%LOCALAPPDATA%\Local Notion` on Windows, `~/.local/share/Local Notion` on Linux and `~/Library/Application Support/Local Notion` on macOS. Its key is the `UserSecretsKey.setting` record beside it, and in the [Docker image](#run-the-image) both are in `/var/lib/localnotion`. On its own, copied, backed up or committed by mistake, the secrets file cannot be read. With its key record it can: that record is encrypted with a secret that ships with Local Notion, which hides it from a casual look only, so keep the folder private. Back the two files up together, because secrets whose key record is lost cannot be recovered and must be stored again.

Earlier releases kept the token and the cookie in `.localnotion/registry.json`, which Git change tracking commits and pushes. A pull moves them into your user secrets and blanks them in the registry, so the next commit drops them from the repository. Its history still holds them: replace an integration token that was pushed, and sign the cookie's user out of Notion. When your user secrets already hold another value, they keep it, and the pull removes the registry's copy with a warning that names it without printing it. If the registry's value was the right one, keep it with `localnotion secrets set notion_api_key` or `localnotion secrets set notion_token_v2`.

### List Available Content

```bash
# List top-level objects
localnotion list

# List all objects (including children)
localnotion list --all
```

### Pull Content

```bash
# Pull entire workspace
localnotion pull --all

# Pull specific object by ID
localnotion pull -o 33c6a405-2b1e-4bd6-82a0-236c820cc8a3

# Download without rendering and stop on failures
localnotion pull --all --render false --fault-tolerant false

# Pull only what changed in Notion since the last pull of the CMS database
localnotion pull --all --fast
```

`--fast` (on `pull` and `sync`) lists the rows of the CMS database and asks Notion's search for the pages edited since its last completed pull, then pulls those pages and the pages above them. Without a record of the last pull, with `--force` or after a change of the database itself it pulls everything. A page below a row that was moved or deleted through the API leaves no edit time and needs a normal pull. See [Pull, render and publish](docs/cms/publishing.md#fast-pull).

`pull` and `sync` accept `--render true|false`; `pull`, `sync`, and `render` accept `--fault-tolerant true|false`. Both options default to `true`, and a bare option also means `true`. The equivalent `--render=false` and `--fault-tolerant=false` forms are supported. Invalid boolean values are rejected before the command runs. Check the selected executable's command help for explicit `true or false` support when using an older installation.

A request that Notion rate-limits, fails or does not answer is repeated up to four times before it counts as a failure. A fault-tolerant `pull` goes on past an object, page, file or rendering that fails, lists every failure at the end and returns the exit code -9 (247 on Linux and macOS). A file whose server answers with an error status, such as a Notion file whose stored copy is gone, is such a failure: nothing is stored for it and the page keeps the file's original address. Without failures it returns 0. `sync` pulls the failed objects again in its next poll.

### Sync (Auto-Backup)

```bash
# Continuously sync every 30 seconds (default)
localnotion sync --all

# Custom poll frequency (every 10 seconds)
localnotion sync --all -f 10
```

### Database views

A pull records the views of every database it reads: tables, boards, galleries, lists, calendars, timelines, charts, maps, forms and dashboards. For each view it asks Notion which pages the view shows and in which order, so the view's filter and sorts are Notion's own. The rendered database then has a tab for each view, laid out as that view is in Notion:

| View | Rendered as |
|---|---|
| Table | The view's columns in its order and widths, optionally in groups |
| Board | A column of cards for each group |
| Gallery | Cards with the cover the view chooses: the page cover, the first image of the page or a files property |
| List | One line for each page |
| Calendar | A month or a week, with each page on its dates |
| Timeline | A Gantt chart, from a start and an optional end date, at the view's scale |
| Chart | A column, bar, line or donut chart, or a single figure, calculated during rendering |
| Map | A marker for each page with a place |
| Form | The questions of the form, for reading |
| Dashboard | Its widgets, each of which is another view |

The views are read again when the database or one of its rows changes. An edit to a view alone, such as a new filter, a renamed tab or a new view, changes nothing that the official API reports for the database. With the [private API](#notions-private-api-optional) a fast pull finds it at once, through the version of the view and of the database. Without it, the edit arrives with the next change of the database or a row, or with `pull --force`. A database pulled before this release shows its views after its next pull, and until then it is drawn as one table. Only the first data source of a database is pulled, so a view of another data source is not shown.

### Notion's private API (optional)

A pull reads Notion through the official API with the integration token. Given the `token_v2` cookie of a signed-in Notion user as well, it also reads the private API that Notion's own web application uses.

```bash
# Name a private file that holds the cookie's value, for the pulls of this shell
export NOTION_TOKEN_V2_FILE="../private/notion-token-v2.txt"
localnotion pull --all --fast

# Or keep it in your user secrets, for every repository you use
localnotion secrets set notion_token_v2
```

To get the token, sign in to <https://www.notion.so> in a browser, open the developer tools (F12) and copy the value of the cookie named `token_v2`: in Chrome and Edge under **Application > Cookies > https://www.notion.so**, in Firefox under **Storage > Cookies**. It stops working when that user signs out. An `init` or a pull without a token warns what cannot be read and, at a console, asks for it once and keeps it in your [user secrets](#notion-credentials); press Enter alone to go on without it. Code that uses `LocalNotion.Core` passes it to `LocalNotionRepository.CreateNew(..., notionTokenV2: token)` or sets it later with `repository.UpdateNotionTokenV2(token)`.

With a token, a fast pull asks Notion for the current version of every page, database, data source and view that the repository holds and pulls those whose version changed, also when Notion's search has not listed the edit yet. Every view also stores how its author arranged it: the tabs of a database in their order, and the groups of a board or grouped table in the order the author dragged them into, without those the author hid. Every pulled page also stores how Notion presents it: whether it is full width, in small text or in another font, the width, height and alignment its author gave each image, video, file and embed, the part of the cover that shows on the page and on a card, the share of each column, table column widths, bookmark previews and code wrapping. The official API returns none of these, so without the token a page is rendered with the sizes of its theme. A backup shows a full-width page as wide as the window and a page of normal width as Notion's narrow column, while a website of the `cms` theme keeps one width for every page. All content still comes through the official API, and a pull goes on without the private API when it fails.

The cookie grants the whole account of its user, while an integration token reaches only what was shared with the integration. Your user secrets keep it out of the repository, so a commit or a push never carries it. A token that an earlier release kept in the registry was committed and pushed beside the integration token, and the repository's history still holds it after a pull moves it: keep the repository private, `/.localnotion/` denied by the web server, and sign that user out of Notion to withdraw it. A table with authored column widths draws every column its author did not resize at Notion's 120 pixels. The private API is not a published contract and Notion can change it without notice. See [Pull, render and publish](docs/cms/publishing.md#notions-private-api).

### Git change tracking

For a repository initialized with `--git`, Local Notion stages and commits local changes after supported operations. With `--git-push`, it also pushes to the configured upstream. Git identity, remote configuration, and authentication must be available to the account running Local Notion.

Local Notion **1.7.0 and later** provides `localnotion git` to inspect or change these settings without initializing, committing or pushing:

```sh
localnotion git --path "./website"
localnotion git --path "./website" --enabled true --push false
```

Earlier releases, including `v1.6.3` (`1.6.3.7`), do not include this command. Run `localnotion git --help` to check your selected executable. See [Git configuration](docs/git.md) for all options, publication effects and standard Git setup.

Local Notion passes `-c safe.directory=<selected-repository>` to each Git command. This trusts the explicitly selected repository for that command only, including when restored files, a different operating-system account, or a container mount gives the repository a different owner. It does not change global or system Git configuration or trust every repository. This behavior is shared by native Windows/Linux builds and Docker.

Git's `detected dubious ownership` error is an ownership check, not a timeout or synchronization delay; it can stop staging before commit or push is reached. See [Git's safe.directory documentation](https://git-scm.com/docs/git-config#Documentation/git-config.txt-safedirectory). Update Local Notion using the [native downloads](#native-downloads) or [Docker setup instructions](#get-started-with-docker).

### Render Content

```bash
# Re-render a specific page
localnotion render -o 33c6a405-2b1e-4bd6-82a0-236c820cc8a3

# Re-render all content
localnotion render --all
```

### Theme Hosting

Online pages load the stylesheets, scripts and fonts of their themes from the Sphere 10 CDN. A website can host them instead, so that it works without the CDN, for example on a closed network. Choose this when creating the repository or change it later:

```bash
localnotion init --profile website --theme-hosting local

# Display the setting, change it, and render the pages that exist
localnotion themes
localnotion themes --hosting local
localnotion render --all
```

The theme files are written to the public `render-assets/` folder of the repository, one folder per theme. The built-in themes of a website take about 4 MB, and Mermaid diagrams another 3 MB as before. Publish that folder with the pages. The generated NGINX mappings serve it. `--hosting cdn` returns to the CDN. Offline, backup and publishing repositories always load their theme files from beside their pages. See [hosting theme files with the website](docs/cms/publishing.md#host-the-theme-files-with-the-website).

When repository NGINX hosting is enabled, a successful full `render --all` refreshes URL mappings and the sitemap using the final rendered paths, then removes unregistered CMS output files. Hosting artifacts are prepared before optional Git publication. If an item fails under fault tolerance, hosting generation and cleanup are skipped with a warning. Targeted renders retain the previous hosting artifacts until a clean full render completes.

### Mermaid Diagrams

In Notion, insert a native **Code** block and select **Mermaid** as its language. Write the diagram definition in that block and optionally add a caption. The normal `pull` and `render` commands generate the diagram; no extra command, CMS Theme selection or injected page script is required.

The browser renders the diagram from source that stays hidden in the page. An invalid definition shows an explanatory message without stopping other diagrams. Diagrams require JavaScript, and without it a diagram stays unrendered with its source hidden. Include the generated public `render-assets/` directory when publishing or moving the HTML.

See the [CMS authoring example](docs/cms/index.md#add-mermaid-diagrams) and [rendering and build requirements](docs/renderer.md#mermaid-code-blocks). Updated local builds and public GitHub/Docker releases have separate availability; check the documented renderer requirement for the executable you use.

### Available Commands

```
status     Provides status of the Local Notion repository
init       Creates a Local Notion repository
git        Displays or changes repository Git settings
themes     Displays or changes where online pages load their theme files from
redirects  Lists, adds or removes the redirects kept for changed page and file addresses
cms        Displays, adds, registers, unregisters, removes or fixes the CMS database of a website
clean      Cleans your local Notion repository by removing dangling pages, files and databases
remove     Remove resources from a Local Notion repository
list       Lists objects from Notion which can be pulled into Local Notion
sync       Synchronizes a Local Notion repository with Notion (until process manually terminated)
pull       Pulls Notion objects into a Local Notion repository
render     Renders a Local Notion object (using local state only)
prune      Removes objects from a Local Notion that no longer exist in Notion
secrets    Sets, removes or lists the Notion API key and token_v2 kept in your user secrets, for every repository you use
```

For detailed help on any command, and for the version:

```bash
localnotion <command> --help
localnotion --version
```

## Rendering Modes

Local Notion supports multiple rendering modes for different use cases:

| Mode | Description |
|------|-------------|
| **Backup** | Default mode. Downloads content with local file-based URLs. |
| **Offline** | Like Backup, but also downloads externally linked resources (images, videos). |
| **Publishing** | Like Offline, but with a simplified directory structure for distributable content. |
| **Website** | Generates URLs suitable for web server hosting. Ideal for CMS use cases. |

`--override-mode offline|online` changes whether the links of a new repository lead to local files or to the web server, and keeps the rest of its mode.

A CMS website can be mirrored for viewing from a folder, without a web server or a network: create the repository with `--profile offline --cms <database id>`, pull, and open `cms/index.html`. Links between pages, addresses that begin with a slash, bookmark previews and embeds are rendered for that, as [the publishing guide](docs/cms/publishing.md#view-the-website-from-a-folder-without-a-web-server-or-a-network) describes.

Specify the mode when initializing your repository:

```bash
localnotion init -k secret_YourToken -x website
```

## Repository Layout

A Local Notion repository contains:

- `databases/` — rendered database HTML files
- `files/` — file attachments, each stored once: uploads with the same bytes share one file, which is deleted when the last page that uses it releases it
- `pages/` — rendered page HTML files
- `workspaces/` — rendered workspace HTML files
- `.localnotion/` — internal data (objects, graphs, registry, logs, generated render assets)
- `.localnotion/themes/` — deployed built-in themes and local overrides; missing files are restored when LocalNotion creates or opens a repository, while existing files are preserved

## Independent rendering

Rendering is supplied by the MIT-licensed Sphere10.Framework.Web.VisualRenderer package. See [rendering integration](docs/renderer.md) and [theme overrides](docs/renderer-themes.md).

## Troubleshooting

- **401/403 Unauthorized**: Token is invalid or the page/database is not shared with the integration.
- **Missing content**: Ensure the desired pages/databases are shared with your integration and you're referencing the correct object IDs.
- **Rate limits/timeouts**: Retry later or reduce the scope of a pull; large workspaces may need multiple runs.
- **Build failures**: Verify SDK install with `dotnet --info`, then run `dotnet restore` and `dotnet build`.

## Contributing

Contributions are welcome!

- Keep changes small and focused.
- Follow formatting rules from `.editorconfig`.
- Add/update tests where applicable.

See [CONTRIBUTING.md](CONTRIBUTING.md) for more details.

Maintainers: see the [release and deployment guide](build/README.md) for CI/CD, versioning, and the next-release checklist.

## License

LocalNotion source code is licensed under the **GNU GPL v3.0** (or later), except separately licensed materials. **Sphere10.Framework.Web.VisualRenderer** and the clean **Sphere10 Framework** dependencies are MIT-licensed. Preserve their license and third-party notices when distributing binaries.

The [VisualRenderer linking exception](COPYING.EXCEPTION) grants additional permission only for copyrights Herman Schoenfeld or Sphere 10 Software Pty Ltd own or are authorized to license. It does not grant permission on behalf of other contributors or override third-party licenses. See [renderer licensing and distribution](docs/renderer.md#licensing-and-distribution).

- See [`LICENSE`](LICENSE)
- Copyright details: [`COPYRIGHT`](COPYRIGHT)
- Renderer linking exception: [`COPYING.EXCEPTION`](COPYING.EXCEPTION)

## Credits

**Author:** Herman Schoenfeld (<herman@sphere10.com>)

**Website:** [https://sphere10.com/products/localnotion](https://sphere10.com/products/localnotion)

**Copyright:** © Herman Schoenfeld 2018 - Present. All rights reserved.

**Acknowledgements:** Local Notion's model of Notion was inspired by the [Notion SDK for .NET](https://github.com/notion-dotnet/notion-sdk-net) and [react-notion-x](https://github.com/NotionX/react-notion-x). See [`ACKNOWLEDGEMENTS.md`](LocalNotion.Core/ACKNOWLEDGEMENTS.md).
