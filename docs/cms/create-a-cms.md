# Create a blank CMS

`cms --add` creates one new Notion database with the complete CMS schema and preset choices. The finished database has **zero active content rows** and does not clone the reference website. One temporary setup row is created and then moved to Notion Trash.

`cms --add` is available from Local Notion **1.8.1** in native builds and Docker. Releases 1.7.0 to 1.8.1 had the same creation as `create-cms`, which `cms --add` replaced; releases before 1.7.0 have neither. Run `localnotion cms --help` to check the selected executable.

## Prepare Notion access

Choose an ordinary Notion page to contain the new database. Give your integration access to that page and **read, insert-content and update-content** capabilities. Creation needs these to register the complete palette, verify the schema and move its temporary setup row to Trash. Pulling later also needs read access.

Copy the parent **page UUID**, not a CMS database or data-source ID. Keep the integration key private.

## Command and credentials

```text
localnotion cms --add --parent PARENT_PAGE_UUID [--title "My Website"] [--key INTEGRATION_KEY] [--path EXISTING_REPOSITORY] [-v|--verbose]
```

| Option | Meaning |
| --- | --- |
| `--parent` | Required non-empty parent-page UUID accessible to the integration |
| `--title` | Defaults to `My Website`; 1–2000 characters |
| `--key`, `-k` | Explicit integration key; avoid shared terminals and shell history |
| `--path`, `-p` | Optional existing repository from which to read a stored key |
| `--verbose`, `-v` | More diagnostic output |

Credential lookup uses `--key`, then a non-empty readable file named by `NOTION_API_KEY_FILE`, then the key kept in your [user secrets](../../README.md#notion-credentials), then the key an earlier release stored in the registry of `--path` if supplied. The optional path is a credential source only: it is not an output directory and its repository is not changed.

Keep the key in your user secrets once, for every repository you use, with `localnotion secrets set notion_api_key`, which reads it from a hidden prompt. Or put the key in a protected file outside the website repository. Replace the placeholder UUID before running:

```powershell
$env:NOTION_API_KEY_FILE = "../private/notion-key.txt"
localnotion cms --add --parent "PARENT_PAGE_UUID" --title "Website CMS"
```

On Linux/macOS, set the variable with `export NOTION_API_KEY_FILE="../private/notion-key.txt"` before the same command. Restrict file permissions and exclude the key file from source control.

## Result and side effects

Success output gives a new database ID, Notion link and initialization command. The current schema contains twenty [columns](schema.md), including optional authored Keywords, nine Type options, four Status options, thirteen [Tags](tags.md) and 236 [Themes](theme-reference.md), with their preset editor colors. The Theme palette includes refined/standard menu layouts, linked product cards, compact/wide modifiers and an auxiliary-colour menu surface. Presentation choices stay in Themes; behavior controls such as `@HideNavBar` stay in Tags. These six menu presets are supplied by the current development build; check the installed version's preset catalogue when using an older 1.7.0 build.

It contains no copied rows, page blocks, media, credentials, routes or deployment settings. Notion limits the choices accepted in a schema request, so registering the full Theme palette briefly uses one Hidden setup row. The command moves that row to Trash and verifies there are no active rows. The setup row remains in Notion Trash under its normal trash lifecycle; it is not permanently erased by this command. Leave it in Trash rather than restoring it as website content. Creation does not initialize a local repository, synchronize, render, commit, push or provision a server.

Each invocation creates another database; it is not an idempotent name lookup. After a timeout or cancellation, inspect the parent page before retrying. A request may have completed without a success message. On a partial failure, the command reports the created database and any known setup-row identifier for recovery. Inspect and resolve that partial result; do not rerun creation to repair it, because doing so creates a second database.

## Manage the CMS database of a repository

The `cms` command is available from Local Notion **1.8.1**. Check `localnotion cms --help` in the selected executable. One call does one thing, and a repository publishes one CMS database.

```text
localnotion cms [--path REPOSITORY]
localnotion cms --add --parent PARENT_PAGE_UUID [--title "My Website"]
localnotion cms --register DATABASE_UUID
localnotion cms --unregister
localnotion cms --remove [--database DATABASE_UUID]
localnotion cms --fix [--database DATABASE_UUID]
```

`--add` is described above. The other actions use the repository in the current directory or at `--path`. Without an action the command prints the registered database and one that was unregistered, if any.

### Register and unregister

`--register` publishes an existing CMS database from an existing repository, as `init --cms` does for a new one. It contacts nobody. Run `localnotion pull --all` next. If the database was pulled before as an ordinary one, pull it with `--force`, so that its pages get their CMS properties. A repository that has another CMS database, or keeps what was pulled from one, refuses until that is removed.

`--unregister` stops publishing. The pages of the website are no longer rendered, and they are no longer hosted once the hosting files are generated again, which also deletes their files under `cms/`. Everything that was pulled stays, with the Authentication of each page, so its raw page and its files keep asking for it, and the rendered database keeps leaving that column out. Registering the same database again restores the website, and `localnotion render --all` renders it without a pull. While it is unregistered, a pull of the repository treats the database like any other. Pages that it downloads again become ordinary pages without their Authentication.

### Remove

`--remove` unregisters the database and deletes what was pulled from it: its pages, databases, Notion objects, renders, website pages and the files that no other page names. In a repository that holds nothing else, nothing is left. It then generates the hosting files and commits like `localnotion remove` does, so a repository with automatic push publishes the removal. Notion is not changed. Registering the database again and pulling restores it.

### Fix

`--fix` compares a database in Notion with the template and adds what is missing. `--database` fixes one that no repository has registered. Share the database with the integration and give it **read, insert-content and update-content** capabilities.

- A missing property is added with its type and preset choices.
- A missing Type or Status choice is added behind the existing ones, which keep their identity, name and color.
- Missing Tags and Themes are selected on one temporary Hidden row, which the command moves to Trash, as `--add` does. The lists themselves are never rewritten, so your own choices, colors and order stay.
- A property of another type, a title with another name than Item, a property or choice that is only spelled differently, another number format and a list without room are reported and left to you. The exit code is then -9, and 0 when the database is complete. Your own properties and choices are not reported.

Running it again after an interruption adds the rest. If the temporary row could not be moved to Trash, the command prints its address.

## Initialize the local repository

Create an empty local folder and use the returned **database ID**:

```powershell
mkdir website
$notionKey = (Get-Content -LiteralPath $env:NOTION_API_KEY_FILE -Raw).Trim()
localnotion init --cms "NEW_DATABASE_UUID" --profile website --path "./website" --key $notionKey
Remove-Variable notionKey
```

The folder must exist first. This example leaves Git, automatic push and Nginx generation disabled unless you explicitly enable their options. The example reads the private key file into memory and explicitly supplies `init --key`; `init` does not resolve `NOTION_API_KEY_FILE` by itself. `init` keeps the key in your [user secrets](../../README.md#notion-credentials), not in the generated registry.

Open the database and [add your first pages](first-website.md). Initialization creates local storage, not homepage rows. Creating/opening the local repository also supplies the matching menu templates and their public CSS, JavaScript and license. These assets follow the resolved repository root even when the private Themes path is customized, and existing template/resource overrides are preserved. Choose the desired [menu layout and colours](headers-and-navigation.md#choose-the-menu-layout-and-colours) on the shared NavBar row, then publish its generated output and assets together.

If creation fails, check the UUID, integration access, read/insert/update capabilities and credential source. Use reported recovery identifiers to inspect a partial result before deciding whether to complete or discard it. See [troubleshooting](troubleshooting.md).
