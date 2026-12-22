# Embedded themes and output assets

`Sphere10.Framework.Web.VisualRenderer` embeds its generic theme templates, includes, configuration, and assets as one ZIP generated at build time. Rendering reads selected entries into memory; it does not create or populate a theme directory.

Themes come from a chain of theme providers that the started Sphere10 Framework holds ([theme providers](../../Framework/docs/visual-renderer/renderer-themes.md#theme-providers)). The renderer's module registers its built-in themes as the last link. LocalNotion.Core's `ModuleConfiguration` puts `CMSThemeProvider` in front of it, which serves the website themes embedded from `LocalNotion.Core/CMS/Themes`: the site frame `cms` and its family (`cms_articles`, `cms_footer`, `cms_gallery`, `cms_header`, `cms_library`, `cms_navbar`, `cms_section`), `page_minimalist`, `carousel_particles`, the `section_padding_*` and `shape_*` modifiers and the Refined Navbar family. The CLI starts the Framework with both modules before it runs a command. LocalNotion extracts missing files of the whole chain when opening or creating a repository, preserving existing overrides. The website themes' third-party components are listed in [their notices](../LocalNotion.Core/CMS/Themes/THIRD-PARTY-NOTICES.md).

```csharp
var renderer = new HtmlRenderer(new ThemeCatalog(new ThemeOptions {
    ThemesDirectory = optionalOverrideDirectory
}));
var result = renderer.Render(document, new RenderOptions {
    Themes = ["default"],
    Environment = RenderEnvironment.Offline,
    AssetBaseUrl = "../render-assets"
});
```

Omit `ThemeCatalog` or `ThemesDirectory` to use the embedded defaults. A configured directory need not exist. LocalNotion additionally deploys missing built-in files to its configured themes path, normally `.localnotion/themes`, on repository creation and opening. Existing files are preserved. This deployment belongs to Core; the standalone renderer does not perform it.

The Refined Navbar family is `navbar_refined`, `navbar_refined_product_cards`, `navbar_refined_compact`, `navbar_refined_wide`, `navbar_standard` and `navbar_bg_aux`. These product-owned presets are installed alongside the other themes of the chain. Their CSS, JavaScript and MIT license are also installed at the corresponding public `themes/navbar_refined/resources` and `themes/navbar_bg_aux/resources` paths beneath the resolved repository directory. Public asset placement is independent of a custom private Themes path. Missing files are repaired on reopen; existing private definitions and public resource overrides, including empty files, remain untouched. Publish these resources with the generated site. See [navigation layout and colours](cms/headers-and-navigation.md#choose-the-menu-layout-and-colours).

To override one file, create the corresponding named-theme path, for example `.localnotion/themes/default/paragraph.html`. The remaining files, including `.config.json`, fall back to the assembly. Empty files count as overrides. In the standalone renderer, removing an override reveals the embedded version on the next independent render or render batch. LocalNotion also restores that missing built-in file on its next repository open. A session keeps the bytes it read, so editing files during later renders cannot change an earlier result. `HtmlRenderer` calls `ThemeCatalog.CreateSnapshot()` per render; a catalog that is already a snapshot returns itself and reuses sessions for the same ordered themes, environment, mode and asset base URL. Pass `catalog.CreateSnapshot()` to the renderer when rendering a group of documents against one consistent set of overrides. Direct `CreateSession` calls on a catalog with a mutable override directory refresh independently.

A custom theme needs its own `.config.json` and can inherit a built-in theme:

```json
{
  "type": "html",
  "base": "default",
  "tokens": {
    "BrandName": { "offline": "Example", "online": "Example" }
  }
}
```

For each named theme, disk files override the matching embedded files. The first selected theme contributes its complete base chain, applied from the oldest base through the selected theme. Each later selected theme overlays only its own files and tokens, in selection order; its base chain is not applied again. An explicitly selected base later in the list therefore overrides earlier values with its own definitions. This preserves the original renderer's cascade: decorative themes can replace their specific includes without resetting earlier carousel, column, or typography templates. File origin never outranks these theme priorities.

The existing template selection order remains: mode folder plus environment variant, mode folder generic, root generic, root environment variant. In particular, `readonly/paragraph.html` is selected before `paragraph.html`.

Missing required templates, invalid configuration, unknown themes, and inheritance/include cycles report `ThemeException`; invalid override files are not silently ignored. File names and token names use ordinal comparison. Preserve their spelling across operating systems.

Previously extracted theme copies remain ordinary overrides. They can mask newer embedded defaults and corrected built-in template references. The library never deletes or rewrites them automatically.

## Website themes

### Article listing pages

The stock `cms_articles` templates render one already selected page of article
summaries. The host owns the complete catalogue, category membership, visibility,
ordering, page size and query/file routing. Supply only the current page's
`summaries` slot; the renderer does not load or filter a catalogue in JavaScript.
Each article's existing destination remains independent of its listing page.

The stock presentation uses a left topic hierarchy beside consistent article
summary rows. On desktop the hierarchy stays within the article section as the
reader scrolls, and its height is bounded so long category trees remain usable.
On narrow screens the same navigation becomes a native **Browse topics**
disclosure. Article titles, creation dates, summaries and existing feature
images remain host-supplied data. Each complete summary is one native link to its
independent article page, including the title, image, description and surrounding
space. It supports normal keyboard activation, modifier-click and link context menus.

Each title and creation date spans the full article header. The image and
summary row sits underneath, with `articles_summary` placing the feature on the
left and `articles_summary_alt` placing it on the right. The host retains its
existing variant sequence. Dates display without a label. A palette-derived
background and title color indicate summary hover; keyboard focus also has a
visible outline. `--ln-articles-summary-hover-bg` can override the hover background.
Hierarchy links use body-color text at normal weight, with indentation and guide
lines identifying nesting. Only the current destination is bold and has a selected
background; ancestor destinations can retain the primary-color cue without bold.

Presentation and runtime live in `cms_articles/resources/css/articles.css` and
`resources/js/articles.js`. The template references them through normal
`theme://` tokens, with a deferred external script rather than page-local CSS
or initializer blocks. The theme's own `online_url` resolves these files from
the Sphere10 CDN online; offline output returns their bytes in the normal asset
bundle. Inherited CMS/default resources retain their existing online owners.

This component styles the article-listing section, including its hierarchy,
summary entries and pagination. A consumer's page banner, global navigation,
footer and unrelated content keep their existing presentation. Scope article
styles to the component rather than applying global heading or page rules.
Collection titles and hierarchy labels come from the supplied model; they need
not be named "Articles" or belong to a particular website.

The article component's own wrapper, hierarchy layout, local headings, summary
composition and pagination framing belong to these templates. They can be
reworked without replacing the surrounding page frame.

Extend these built-in templates through the existing `default`/CMS theme
cascade and typed slots. Keep shared template changes scoped to the article
component so adopting the stock article presentation does not restyle the
consumer's other sections or require a site-specific theme.

Listing and article URLs are opaque, host-resolved destinations. A listing may
be at `/fixed/fixed2/knowledge/security?page=2`, while an article remains at
`/fixed/fixed2/knowledge/security/signing-messages`. Templates must not assume
an `/articles` prefix, a fixed segment depth or a site-specific domain, and must
not derive article destinations from pagination links.

The optional `pagination` slot on `articles` accepts an `articles_pagination`
`TemplateBlock`. Its `links` slot contains `articles_page_link` blocks with
prepared `url` and `label` tokens, an `articles_page_active` block with `label`
for the current page, and optional `articles_page_gap` blocks for omitted ranges.
Page links are native anchors; the active page and gaps are noninteractive
markers. Supply the final resolved URL, including the host's query or offline
file routing, rather than asking a template to reconstruct it from a slug.

Pass these scalar tokens on the containing `articles` block; its pagination
child inherits them through the existing template scope:

| Token | Meaning |
| --- | --- |
| `range_start`, `range_end` | Inclusive positions of the visible summaries; both zero for an empty listing. |
| `total_count` | Total articles in this listing's permitted catalogue/category scope. |
| `page_number`, `page_count` | Current and total listing pages, starting at one. |

A single-page or empty listing may supply the pagination wrapper with an empty
`links` slot. Its range remains visible, while the navigation is hidden when
`page_count` is one. Existing callers that omit `pagination` keep their prior
summary-only output; the stock configuration defaults the optional slot and its
range tokens to empty. An incomplete wrapper with no total is hidden rather
than presenting a dangling count.

`TemplateBlock` scalar tokens remain trusted output strings. Encode ordinary
labels and URL attributes before supplying them, as with the other article
templates. Pagination uses native links and the article theme's shared stylesheet
for its compact, wrapping controls and single-page state. The CMS loading frame and loading-circle assets
are unchanged. Refresh the changed extracted `cms_articles` templates and
configuration when adopting this built-in update; existing independent
overrides continue to take precedence.

### Library pages

The stock `cms_library` theme frames a page or a listing with the hierarchy of the library it belongs to. Its base is `cms`, and every file
it needs is its own, so it also works when it is selected after `cms`. The host owns the hierarchy, its order, the membership of a library
and every address. The theme draws what it is given.

| Template | Draws | Tokens | Slots |
| --- | --- | --- | --- |
| `library_article` | A page inside the frame: the topic list, the page, "On this page" and previous and next. | `library_key`, `library_current`, `library_url`, `library_title` | `navigation`, `article`, `index` |
| `library_listing` | The listing of a library or topic: the topic list beside what the host lists. | The four above | `navigation`, `header`, `summaries`, `index` |
| `library_navigation` | The topic list: a link to the library and its entries. | `slug`, `url`, `title`, `current` | `entries` |
| `library_topic` | One topic with its arrow, link and count. | `slug`, `url`, `title`, `count`, `state`, `expanded`, `current` | `children` |
| `library_entry` | One page of a topic. | `slug`, `url`, `title`, `current` | |
| `library_book` | One page that holds pages, with its arrow and link. | `slug`, `url`, `title`, `state`, `expanded`, `current` | `children` |
| `library_header` | The way to a topic, its name and what it holds. | `library_heading`, `library_lead` | `breadcrumb` |
| `library_header_root` | What the library holds, for the library's own listing. | `library_lead` | |
| `library_index` | The reference to the library's index file. | `url` | |

The `summaries` slot of a listing takes any node. To list article summaries there, supply the article theme's `articles_summaries` component
with `Themes = ["cms_articles"]`. It carries the `summaries` and `pagination` slots and the range tokens of an article listing, links the
article stylesheet itself, and so needs nothing from the theme around it.

`library_sidebar.inc` is the part of both frames that holds the search box and the `navigation` slot. `current` is `page` for the place that the
document shows and `false` for every other, as the value of `aria-current`. `state` is a list of the classes `ln-library-open`,
`ln-library-on-path` and `ln-library-current`, each with a leading space, and `expanded` is `true` or `false`. `article` takes the page as a
`DocumentBlock` whose `RenderFrame` is false, with its own Themes.

`library_book` is for a page with pages of its own inside it, such as the chapters of an article. Its element has the classes of a topic and of
an entry. The script therefore opens and closes it like a topic and marks it on the way to a page inside it, and it keeps its place as a page
in the order of previous and next, before the pages in its `children` slot. It has no count.

```csharp
var page = new DocumentBlock {
	Title = "Install on Windows",
	Themes = ["cms_library"],
	ShowPageHeader = false,
	Children = [
		new TemplateBlock {
			Template = "library_article",
			Tokens = new Dictionary<string, string> {
				["library_key"] = "docs", ["library_current"] = "docs/setup/install-on-windows", ["library_url"] = "/docs", ["library_title"] = "Docs"
			},
			Slots = new Dictionary<string, VisualNode> {
				["navigation"] = navigation,
				["article"] = article with { RenderFrame = false },
				["index"] = new TemplateBlock { Template = "library_index", Tokens = new Dictionary<string, string> { ["url"] = "/cms/docs_library.js" } }
			}
		}
	]
};
```

A document supplies in `navigation` the part of the hierarchy that it knows without the other pages, which is at least the way to its own
place. The whole hierarchy comes from the library's index file, which the host writes once and every page of the library names in its
`index` slot. The file is a script that stores the markup of a complete `library_navigation` under the library's key:

```js
(window.localNotionLibraries = window.localNotionLibraries || {})["docs"] = "<a class=\"ln-library-root\" ...";
```

`resources/js/library.js` asks for the file with a request that checks for a newer copy, because a proxy can tell a browser to keep the file
whatever the host says, and reads the string without running the file. A page opened from disk loads the file as a script instead. The
script replaces the document's own topic list with that markup, marks the entry whose `data-ln-library-slug` equals `library_current`,
opens the topics on the way to it and fills previous and next from the order of the entries. It lists the first three heading levels of the
page in "On this page", marks the heading that the reader has reached, and keeps the topics that the reader opened and the place of the list
in the session storage of the browser. Without the index file, or without scripts, the document's own topic list stays. A host that protects
the file leaves the `index` slot empty on a page whose readers may not have it.

`resources/css/library.css` owns the layout. The topic list and "On this page" stay beside the content from 1,200 pixels, where the page's own
contents list is hidden because the rail repeats it. Between 992 and 1,200 pixels the rail goes and the contents list shows again. Below 992
pixels a bar under the menu opens the topic list as a drawer and the headings as a list. The script measures the height of a sticky or fixed
`.navbar` and sets `--ln-library-top`, so the frame starts under the menu of the consumer's page. Scalar tokens are trusted output strings, as
for the article templates. Encode labels and addresses before supplying them.

The stylesheet gives a cover of the page its height as a share of the window (`25vh` for `h-25`, and so on for `h-50`, `h-75` and `h-100`). A
page without a document type takes a height in percent from the nearest box of a known height, which is the window on an ordinary page and the
middle column inside the frame. That column is as long as the article, so the cover of a long page would otherwise fill several screens.

Moving between the pages of one library keeps the topic list in place: the script keeps the index markup it received, so a page that site
navigation swaps in shows the list at once, and only the article and its rail fade.

### Database view cards

A gallery or board view of a database renders each page through `database_card.html`, and its cover through `database_card_cover.html`. Both come from the `default` theme, whose stylesheet draws the views of a database as Notion does: a strip of small tabs with the sign of each layout, tables with grey column names and thin lines, Notion's tag colours, and white cards with a faint shadow. The `cms` theme has no cards of its own. The tokens are the renderer's: `size` (`small`, `medium` or `large`), `density` (`compact` or `comfortable`), `cover`, `icon`, `title` (the linked title) and `properties` (the values of the view's columns). The cover template receives `url`, `fit` (`contain` or `cover`) and `image_attributes`, which holds the part of a page's cover that its author chose to show on a card. A site theme can override either file. The other view templates (`database_views.html`, `database_board.html`, `database_calendar.html` and the rest) come from the `default` theme. An override of a drawn view keeps its `data-ln-*` attributes and its JSON script element, which `ln.js` reads.

### Header slides and typed headings

The website model builder turns two Notion conventions into the renderer's blocks before rendering. The Toggle blocks of a Header become the `Slide`s of a `Carousel`, each run of toggles one carousel, with the first image captioned `{BACKGROUND}` as the slide's `Background`; a toggleable heading counts as a toggle. A heading of level 1 to 3 that does not fold blocks, under a part or page whose themes include `h1_typed`, `h2_typed` or `h3_typed` of its level, becomes `TypedText`, with a `Phrase` for each piece of its text between `|`; a bold or link that spans a bar is closed and opened again, so each phrase keeps its styles, and an empty piece is no phrase.

`cms_header` draws the whole header as the carousel in `page_content.html` (`carousel.inc`), so its `carousel.html` is `{children}`. Its `slide.html` draws `slide_background.html` (the picture, cover-fitted) before the caption. A website whose extracted `cms_header/page_content.html` is older still works: the new templates are extracted beside it. The typed themes' `typed_text_N.html` are copies of their `heading_N.html`, so typed headings render as before.

### Site navigation

Online pages of the `cms` theme and `page_minimalist` move between the pages of a site with [Swup](https://swup.js.org) 4 and its Preload,
Progress, Head, A11y and Scroll plugins. They are vendored in `cms/resources/swup` as one bundle, with their licences and npm provenance. A link
to another page of the same origin fetches it and swaps the two containers of the page template, `#ln-navbar` around `{page_navbar}` and
`#ln-content` around `{page_header}`, `<main>` and `{page_footer}`. The head takes the title, descriptions and stylesheets of the new page;
scripts, and what scripts added to the head, stay. A page whose containers differ, such as a protected page that answers 401, loads as before.
The fetch omits credentials, so it never raises the browser's sign-in dialog.

`resources/js/cms_navigation.js` reads its settings from the JSON script `#ln-navigation-config`, which the template fills with the
`page_navigation` token: empty for the defaults, `off` for ordinary page loads, or a JSON object of `transition` (`fade` or `none`),
`duration`, `progress`, `progressDelay`, `preload`, `ignore` and `pageViews`. The `cms` theme sets the token to `off` offline and empty online,
and the script stays off on `file:` pages and pages with the `ln-offline` body class. The fade animates elements marked
`data-ln-navigation-animate`; `cms.css` times it with `--ln-navigation-duration` and drops it under `prefers-reduced-motion`.

## Publishing the result

An `HtmlRenderResult` contains `Html` and `Assets`. Each asset has:

- `RelativePath`: a path such as `assets/{sha256}/resources/local-notion/css/ln.css`.
- `ContentType`: the media type to return when serving it.
- `Content`: the in-memory bytes of that render's resource snapshot.

The HTML's asset URLs are `AssetBaseUrl` plus those relative paths; when no base is supplied, they are relative to the rendered document. A web host can serve `Assets` from memory using their paths and content types. A static exporter can write them under its chosen output asset directory. LocalNotion publishes generated assets under the website's public `render-assets/` directory, separate from its private `.localnotion/themes` override directory. Online links include the configured website base URL; offline links are relative to the rendered document.

Earlier LocalNotion builds wrote these bundles to `.localnotion/render-assets`. Regenerate affected HTML and publish the new `render-assets/` output together when upgrading; older output is not moved or deleted automatically. Keep `.localnotion` denied by the web server rather than exposing it to make old asset links work.

The bundle hash covers the effective resource paths and bytes. Different overrides cannot overwrite resources used by an earlier document. Place custom assets and their relative dependencies under the theme's `resources/` tree. Each bundle preserves complete effective resource subtrees, including MathJax fonts and modules and Prism's bundled language grammars. Reuse identical bundle paths when publishing several documents.

`RenderEnvironment.Online` uses each asset's owning theme `online_url`, whether that file comes from disk or the assembly. Existing extracted theme folders and local file overrides do not disable CDN links. Inherited files retain their owning theme's URL: CMS scripts use the CMS CDN directory, while the inherited LocalNotion script uses the default theme directory. Template and include contents still prefer disk overrides. To change a remotely served asset, publish it at the configured URL or configure the theme to use your own hosted URL. Offline rendering, and assets whose owning theme has no online URL, use the emitted resource bundle and `AssetBaseUrl`.

A repository with `"theme_hosting": "local"` in its registry hosts its theme files itself. Its online pages ignore every `online_url`, also a site-relative one such as `/themes/navbar_refined`, and load the files of each theme from a bundle of that theme under `render-assets/`. Overrides in `.localnotion/themes` are part of the bundle, so a changed script or stylesheet is served without a CDN publication. Files that a site's own templates address directly under `/themes/` are not part of it and keep their addresses. Set the value with `localnotion themes --hosting local` and render the repository again. It needs Framework 3.2.1.

The no-disk library contract is HTML plus in-memory resources. An offline static page requires the emitted resource files beside its output, or a host that serves the same bytes. It is not a promise of self-contained single-file HTML. External media and social embeds retain their own network requirements.

The development renderer's Mermaid runtime deliberately has no CDN URL, so Mermaid documents return its pinned scripts, stylesheet and notices in both online and offline modes. The native Code block's language selects this behavior; no CMS Theme option or page-owned script is needed. See [Mermaid integration](renderer.md#mermaid-code-blocks) for the current development/public-package boundary.

## Hiding embedded page references

Select `@HideEmbeddedPages` in the CMS **Tags** field on the containing document or Section to omit native embedded Page widgets. This is a behavior control, not a Theme. New CMS databases include the Tags option only; existing databases need that option added before editors can select it. Presentation **Themes** remain ordered template, style and resource packages such as `header_large`, `h3_typed` and `badge`.

Child Pages are still synchronized, published and independently addressable. Their heading links, authored paragraph links, inline mentions and explicit Link to Page blocks remain intact. This does not hide a whole Section or replace publication/access controls. Native child Pages inherit their parent's Tags through the existing CMS metadata policy, so a child may receive the behavior through its own projected metadata without suppressing its body.

LocalNotion marks only native Page/ChildPage references as `ReferenceBlock.IsEmbeddedPage` and sets `DocumentBlock.HideEmbeddedPages` from **Tags only**. HTML suppresses those automatic references in the nearest owning document; nested documents have their own flag. Plain-text output is unchanged. Visible embedded references retain the normal `embedded_page.html` presentation hook, which custom Themes may style.

Earlier development builds used `hide_embedded_pages` as a Tag and also mistakenly offered it as a Theme. Rename the existing Tags option and its selections to `@HideEmbeddedPages`, including any interim unprefixed `HideEmbeddedPages` spelling. Neither older spelling is a runtime alias. Move any old `hide_embedded_pages` Theme selections to that canonical Tag explicitly, preserving other selections, then remove the old option from the Themes schema and retire the obsolete suppression Theme files. The old spelling is not a runtime alias, and Tags are not interpreted as Themes. An extracted old Theme override is not removed by installing a new renderer.

For standalone native child Pages that need explicit modifiers, an inherited Internal Code block captioned `embedded_page_themes` can hold comma-separated Theme names, for example `h3_typed,h3_color_aux,color_text_aux_primary`. These are appended in order, with duplicates removed. This setting applies only when the rendered CMS Page has a native Page parent. It does not style datasource Page rows, parent Sections, framing slots or the sectioned overview. Section layout Themes remain excluded; ordinary Page-theme inheritance retains its existing behavior. Theme names must be installed and compatible with the child's base template.

To select modifiers for one native child without affecting every document sharing the same Internal source, use a Code caption `embedded_page_themes:<page-uuid>`. Replace `<page-uuid>` with that child's lowercase, hyphenated UUID (the canonical `Guid` `D` format), and put comma-separated genuine Theme names in the Code body. The adapter normalizes its source page ID before looking up this exact, case-sensitive caption. For example, a page-specific body of `link_button` adds button styling only to that child. The common `embedded_page_themes` list is applied first, then the matching page-specific list; duplicates are removed in first-seen order. Other page UUIDs, datasource rows, framing slots and sectioned overviews do not receive the scoped selection. Both settings are Internal presentation configuration, not Tags; no page ID or slug is hardcoded in the renderer.

## Mermaid template overrides

Mermaid uses `mermaid.html`, separate from the generic `code.html` template. A custom theme inheriting `default` or `cms` can override that file through the normal theme mechanism. Keep these parts of the native contract:

- The `ln-mermaid` figure and `data-ln-mermaid` / `data-ln-mermaid-state="pending"` hooks.
- The `.ln-mermaid-diagram` display area and `.ln-mermaid-error` message element.
- A `.ln-mermaid-source` disclosure containing the encoded source in a `code` element.
- The `{runtime}` token, which supplies the stylesheet, Mermaid library and initializer.

The renderer resolves runtime loading after final document composition. An unused slot or discarded fragment therefore cannot consume the loader needed by a visible diagram. Preserve this token rather than injecting another script per block or Section.

The internal `.mermaid` theme owns the pinned runtime files. Their five emitted resources include both upstream license files; retain all five when exporting or publishing. Override assets deliberately through the configured theme directory rather than editing generated hashed files. See [Mermaid rendering](renderer.md#mermaid-code-blocks) for source controls, failure behavior and the JavaScript requirement.

Run theme regressions with:

```powershell
dotnet test tests/LocalNotion.Core.Tests/LocalNotion.Core.Tests.csproj --filter TestCategory=Integration
```
