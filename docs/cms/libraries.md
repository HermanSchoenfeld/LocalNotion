# Build a library

A library is a collection of pages that a visitor reads like documentation. Every page shows the library's topics and pages at its left, the headings of the page at its right, and links to the previous and the next page at its end. The same content can be a manual, a knowledge base or a set of articles.

An [article collection](articles.md) lists the same kind of pages by summary and leaves each article on a page of its own. Choose a library when readers move from page to page inside one subject, and an article collection when they pick one article from a list.

## In Notion: choose the Library Type

Choose **Library** as the **Type** of every row that belongs to the library. Give the rows a common **Root** and organize them with consecutive **Category1** through **Category5** values, exactly as for articles. Leave **Custom Slug** blank for normal calculated addresses. Put the rows in reading order in the first view of the CMS database, which is its leftmost tab in Notion.

| Item | Type | Status | Root | Category1 |
| --- | --- | --- | --- | --- |
| Getting started | Library | Published | Docs | |
| Install on Windows | Library | Published | Docs | Setup |
| Install on Linux | Library | Published | Docs | Setup |
| Command reference | Library | Published | Docs | Reference |

This example produces the library at `/docs`, its topics at `/docs/setup` and `/docs/reference`, and each page at its normal address, such as `/docs/setup/install-on-windows`. The addresses are the ones that **Page** rows with the same values have, so changing the Type of an existing article collection keeps every address.

A branch is a library when **every** page row in it has the Type Library. One ordinary Page row among them turns the branches above it back into an article collection, which still lists the Library pages. The branches that hold Library pages alone remain libraries. Header, NavBar, Footer and Internal rows do not count, so a library can have its own banner.

### Pages inside a row

A Notion page inside a Library row belongs to the library with its row. It has the library's frame, and the topic list names it under its row, which opens and closes like a topic. Use this for an article of several chapters: the row is the article and each chapter is a page inside it. The chapters keep the order in which the row's page shows them, and a page inside a chapter works the same way. The rows of a database that the row's page shows are pages inside it too, each at the row's address followed by the names of the database and of the row, see [Databases on a page](routing.md#databases-on-a-page).

Such a page is part of its article. A topic's page does not list it, and the count beside a topic counts the rows. It takes its address, its publication and its password from its row, as on every other page type. A page inside an ordinary Page row stays an ordinary page.

An existing CMS database needs the **Library** choice in its Type property. `localnotion cms --fix` adds it, or add a choice named exactly **Library** in Notion.

## What a visitor gets

**The topic list** shows the library's hierarchy with the title of every page. The branch of the current page is open and every other topic starts closed, with the number of pages it holds beside it. Topics open and close with their arrow. The list keeps the topics that the visitor opened, and its place, while the visitor stays in the library. Its search box searches the library through Google.

**On this page** lists the first three heading levels of the page and marks the heading that the visitor has reached. It appears beside the page from 1,200 pixels of width. The page's own contents list is hidden while it is visible, because it would repeat it, and shows again in a narrower window.

**Previous and next** follow the order of the topic list. A topic's own pages come before its topics, and the last page of a topic leads into the next topic. A page that holds pages comes before them, and the last of them leads to the page after it.

**On a phone** a bar under the menu opens the topic list as a drawer and the headings of the page as a list.

**A topic's page** shows the summaries of every page beneath it, in pages of twenty, under its way from the library and its name. It is the listing of an [article collection](articles.md#navigate-a-large-collection), with the same order, the same `?page=2` addresses and the same summaries. The library's own page shows the same for the whole library and keeps the header that the website gives it.

A page's order within its topic comes from the place of its row in the first view, then the newest creation time, then its address. In the example, Install on Windows comes before Install on Linux because its row stands above the other. Topics keep the order of the website's hierarchy.

## One file holds the hierarchy

Local Notion writes the whole hierarchy of a library into one file beside the library's first page, for example `cms/docs_library.js`. Every page of the library loads it. A page itself carries only the way from the library to its own place, so adding, renaming or moving a page changes that page, the listings above it and this file, and no page beside it. A page that holds pages also carries their names, and a change to a page inside a row renders the same listings and the file again.

The generated Nginx mappings give the file a location of its own that tells browsers and proxies to ask for it again on every visit. The theme's script also asks for a fresh copy itself, because a proxy in front of the website can tell browsers to keep the file for longer. A library with a protected page asks for the same credential before it hands the file out, and a page that everybody may read then shows only its own way. Without JavaScript a page shows that way as well, and its breadcrumb and the topic pages lead to everything else.

An offline repository writes the same file and links it beside the pages.

## Styling

The library renders with the built-in `cms_library` theme, which is separate from the `cms_articles` theme of article collections. Its frame, topic list, header, stylesheet and script are its own files. The summaries and page links of a topic's page are the `articles_summaries` component of `cms_articles`, placed inside the library's frame, so an override of an article summary applies to both. See [Renderer themes](../renderer-themes.md) for overriding a file.

A page of a library keeps its own Themes and is drawn at a reading width of about 800 pixels in a 1,440 pixel window. Wide tables and code have less room than on an ordinary page. Its cover keeps the height that a header Theme such as `header_small` gives it, as a share of the window.

## Rebuild after changes

A pull renders a changed page, the listings above it and the library's file. It does not render the pages inside a row whose Type changed, because they did not change themselves. After changing the Type of a row that holds pages or of a whole branch, or upgrading the executable, render the stored content once:

```sh
localnotion render --all --path "./website" --fault-tolerant false
```

Check the repository's automatic Git settings before either operation. Deploy the pages, the library's file and the generated mappings together.

The Library Type needs a Local Notion build that knows it. An older executable cannot read a repository or a CMS database that has Library rows.

[Article collections](articles.md) · [Page types](page-types-and-publication.md) · [Notion CMS Guide](index.md)
