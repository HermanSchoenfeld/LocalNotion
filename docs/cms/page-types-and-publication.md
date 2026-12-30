# Page types and publication

Type determines what a Notion row contributes. Its page body remains normal Notion blocks.

## Ordinary content

| Type | Use | Composition |
| --- | --- | --- |
| Page | Articles, service pages and a simple homepage | Standalone content at its calculated/custom route |
| Section | Landing-page introduction, services, contact | Same-route sections combine in the row order of the first view |
| Gallery | Cards for products, photographs, articles or profiles | Each row supplies a card and its page, gathered into a gallery |
| Library | Manuals, knowledge bases and article sets read page after page | Each row is a page that shows its library's topics and pages beside it |

Section titles become anchors rather than extra path segments. Root-level Sections named Welcome and Services can combine into the homepage. `sectioned_page` is a generated composition label, not an editable Type.

Prefer one composition strategy per route. Do not put an unrelated Page and multiple Sections at the same address. Gallery rows sharing Root form a collection of cards; categories become badges/filter values. See [routing](routing.md).

Library rows take the addresses that Page rows with the same Root and categories have. A branch is a library when every page row in it is a Library row, and one ordinary Page row among them leaves an article collection. See [libraries](libraries.md).

File is preserved in the template palette but unsupported by the current CMS parser. Do not select it. Ordinary downloadable attachments within supported pages are separate from that Type choice.

## Shared framing

| Type | Role | Selection/inheritance |
| --- | --- | --- |
| Header | Banner/header fragment | Local by default; `@UseParentHeader` requests the parent header |
| NavBar | Navigation | Nearest local NavBar, otherwise parent's |
| Footer | Footer content | Nearest local Footer, otherwise parent's |
| Internal | Template-token customization | Nearest local Internal row, otherwise parent's |

Framing belongs to its calculated category/custom path. Blank Root, categories and Custom Slug place it at the root; its row title is not appended. One root NavBar/Footer can therefore frame many descendants.

Use one deliberate row of each framing type per route. The nearest Internal source is selected; ancestor token sets are not automatically merged.

Hide tags belong on ordinary content: `@HideHeader`, `@HideNavBar`, `@HideFooter`, `@HideInternal`. Framing rows have Tags and Summary cleared during parsing, so a hide tag on the Footer itself is ineffective. `@HideHeader` takes precedence over `@UseParentHeader`.

## Publication rules

Ordinary public content, Library rows included, requires Published status, a non-Internal Type and no future Publish On date, compared with UTC. Draft, QA, Hidden and blank/unrecognized statuses do not publish ordinary content.

**Header, NavBar, Footer and Internal rows follow the same rules.** A framing row frames its routes only while it is Published and due. Set it to Draft, QA or Hidden to take it off them: where an ancestor route has a Published NavBar, Footer or Internal row, its pages inherit that one instead. The next pull or render renders the affected pages again.

**Upgrading a website that followed the older Hidden recipe:** renderers before 8 December 2026 used Header, NavBar, Footer and Internal rows whatever their Status, and 1.5.0.12 could count Published framing at an ordinary Page's exact address as an extra body part, so these guides once recommended Hidden framing rows. Set such rows to **Published** before rendering with a newer build, or its pages lose their header, menu, footer or Internal settings.

**A row that is not Published and due has no address.** The generated Nginx mappings give no route to such a row, to the pages and databases beneath it or to the CMS database, and deny their files below the served root, so a Draft, QA or Hidden row cannot be opened by its address and is no preview link. A link to it from a published page is drawn as text, with a warning in the pull log. See [What is not published has no address](publishing.md#what-is-not-published-has-no-address).

Scheduling takes effect when a pull and regeneration happen after the due time. Static HTML does not consult Notion on every visit. A change to Hidden also needs a completed publication cycle before you can trust the hosted result.

## Ordering and nested pages

The order of the rows in the first view of the CMS database, its leftmost tab in Notion, sorts content at a route. Drag the rows into reading order in that view or give it a sort. A row that the first view filters out sorts after the rows it shows. Child nodes follow the same order. Other views do not affect it. The [Notion CMS Guide](index.md#set-the-order-in-the-first-view) gives the complete rule.

A Notion child page inside a CMS row becomes Page content. It inherits publication scheduling, status, tags, authentication and category information; Summary is not inherited. Its parsed Themes are not simply copied, although the render model can layer Page-ancestor themes. Check actual child output when styling nested content. A row of a database that a page shows is nested in the same way, at the page's address followed by the names of the database and the row, see [Databases on a page](routing.md#databases-on-a-page). Inside a Library row it belongs to the row's library and has the library's frame, see [Pages inside a row](libraries.md#pages-inside-a-row).

Use separate CMS rows when a page needs its own independent Type, publication settings or category placement.
