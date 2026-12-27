# CMS customization

Use ordinary blocks/properties for editorial work and theme overrides for reusable rendering changes. Internal pages and raw HTML are mechanisms for reviewed custom markup, styles or scripts.

## Internal token pages

An Internal row is route-based framing. Code-block **captions** become token names and the raw code text becomes each value. The current implementation traverses its block graph and reads nonblank captions; language highlighting is not checked by this mechanism.

| Caption/token | Intended location |
| --- | --- |
| `html_head_start` | Start of head |
| `html_head_end` | End of head |
| `html_body_start` | Start of body |
| `html_body_end` | End of body |
| `google_tag` | Tracking-related template token when consumed |
| `page_navigation` | Settings of the site navigation (see below) |
| `forms_endpoint` | Address of the forms service that the site's [forms](#forms) post to |
| `forms_site_key` | Captcha site key of that forms service |

The selected template must consume a token. Preserve exact spelling and use one deliberate block per token; later encountered duplicate captions can replace earlier values.

For example, put this code in a root Internal row with caption `html_head_end`:

```html
<style>
  .cms-note { border-left: 0.25rem solid #477457; padding-left: 1rem; }
</style>
```

That is a token value, not a body paragraph. Preserve existing head content and inspect final HTML. A nearer Internal row replaces the inherited source; ancestor token sets are not automatically merged.

Internal bypasses ordinary publication gating, and its own Tags/Summary are cleared. Put `@HideInternal` on ordinary content that should omit it.

## Page width, text size and font

Notion lets an author make a page full width, set it in small text and give it a serif or monospaced font. A pull stores these when it reads the [private API](publishing.md#notions-private-api); without the `token_v2` cookie Local Notion cannot know them.

A website keeps one width. The `cms` theme sets its configuration token `page_full_width` to `off`, so a page looks the same whether or not it is full width in Notion. Small text and the font of a page are shown, on a page and on a section alike.

A backup, which renders with the `default` theme, shows a full-width page as wide as the window and a page of normal width as a column of 708 pixels, as Notion does. A page pulled without the cookie keeps the width of the theme.

## Site navigation

Online CMS pages move between the pages of the site without a full page load. A link to another page fetches that page in the background with [Swup](https://swup.js.org) and swaps its menu and content into the open document: the content fades out and in, a thin bar at the top shows a page that takes a while, and a page under the pointer is fetched before it is clicked. The browser keeps the scripts, styles and fonts it has loaded. Back and forward restore the scroll position, the title and head follow the page, and screen readers announce the new page. The fade preloader of the `cms` theme shows only on the first page that a visitor opens.

These links load their page as before: links to other sites, files and downloads, links into the same page, links marked `data-no-swup`, and pages whose content does not fit the open page, such as a protected page or a page of another shell. Pages viewed from disk (offline mode) always load as before.

It is on by default. A code block captioned `page_navigation` in the root Internal row sets it for the whole site, and in a nearer Internal row for the pages below it:

| Value | Effect |
| --- | --- |
| *(empty)* | The defaults below |
| `off` | Every link loads its page as before |
| A JSON object | The defaults with the settings it names |

```json
{"transition": "fade", "duration": 200, "progress": true, "preload": true}
```

| Setting | Default | Meaning |
| --- | --- | --- |
| `transition` | `"fade"` | `"fade"` or `"none"` |
| `duration` | `200` | Milliseconds of the fade out; the fade in takes half as long again |
| `progress` | `true` | The bar at the top while a page is loading |
| `progressDelay` | `150` | Milliseconds after the fade before the bar shows, so a page fetched in advance never shows it |
| `preload` | `true` | Fetch a page when the pointer rests on its link or the link has the focus |
| `ignore` | `""` | A CSS selector of further links that load their page as before, such as `.no-transition a` |
| `pageViews` | `false` | Send a Google Analytics `page_view` for each page shown; Google Analytics 4 counts these page changes by itself, so leave it off unless the tag's history-change tracking is disabled |

A value that is neither `off` nor a JSON object leaves the defaults in place and logs a warning in the browser console. Visitors who ask their system for reduced motion see no fade.

Theme and package scripts that set up a page register with `LocalNotion.onPage(start)` instead of `DOMContentLoaded`, and stop timers, observers and window listeners with `LocalNotion.onLeave(stop)`, so that they work on pages that arrive this way.

## Ordinary code and explicit HTML injection

Normal code blocks become code content. The explicitly supported raw-HTML path requires both Notion language **HTML** and exact trimmed caption **`{INJECT}`**. Example block content:

```html
<aside class="cms-note">Additional information for this page.</aside>
```

A similar caption in a plain-text or JavaScript block does not select this path. Review injected markup, external resources, responsive layout and accessibility before publishing. Never include integration keys or authentication headers in public HTML/scripts/tokens.

## Forms

A JSON or XML code block whose trimmed caption is exactly **`{FORM}`** is the definition of a form, which the page draws in place of the code. The definition is the one the Sphere10 Framework forms module reads, in either syntax, and its README describes every control, rule and list. A short JSON example:

```json
{ "name": "contact", "title": "Talk to us",
  "dataSources": [ { "name": "Services", "provider": "notion", "source": "Services", "valueField": "Slug", "textField": "Name" } ],
  "sections": [ { "type": "section", "title": "About you", "fields": [
    { "type": "columns", "fields": [
      { "type": "textBox", "id": "FirstName", "label": "First name", "required": true },
      { "type": "textBox", "id": "LastName", "label": "Last name", "required": true } ] },
    { "type": "emailBox", "id": "Email", "label": "Email", "required": true },
    { "type": "dropDownList", "id": "Service", "label": "Service", "dataSource": "Services", "required": true } ] } ],
  "submit": { "text": "Send enquiry", "message": "Thank you. We will be in touch." } }
```

The page checks the answers as the visitor types, with the same messages as the service, and keeps a draft in the browser when the definition asks for one. Forms keep working when the site navigation swaps pages.

A form posts to the forms service that the `forms_endpoint` Internal token names, such as `https://forms.example.com`, at `/api/forms/v1/<name>/submissions`, where `<name>` is the form's `name`. A site without that token, or a form without a name, shows the form as a preview whose button cannot send. Put the service's captcha site key in `forms_site_key` when the service checks a captcha: every form of the site then shows one. A form without a `<Captcha>` element (`{ "type": "captcha" }` in JSON) gets it beside its submit button, and a form whose author wrote one shows it where it is written, beside the button when it names the button (`<Captcha submit="send" />` with `<Submit name="send">`) and among the fields otherwise. The service must hold the same definition under the same name, because the page sends the hash of the definition as written with the answers; the captcha that `forms_site_key` adds does not change it.

A list whose `provider` is `notion` lists the rows of a database of the repository, named in `source` by its title or its identifier. `valueField` and `textField` name the properties that give each option its value and its text, and the row's title stands in for either when it names no property or one the row lacks. A linked database lists the rows of the database that holds them. The rows are read when the page is rendered, so the list changes with the next pull and render.

A definition that cannot be read, or a list whose database the repository does not hold, leaves the block as code and logs a warning in the render. The definition is not text of its page, so it gives the page no keywords or description. A similar caption on a block of another language, such as plain text or JavaScript, does not make a form.

## Code themes and renderer versions

The inspected website installation gives these two presets different jobs:

- `code_inject` replaces the Code-block template with raw code output. Affected markup, styles or scripts can become active content rather than a readable listing.
- `code_all` replaces the usual page-content wrapper with its child content. It removes that wrapper's normal cover/title/container presentation; by itself, it does not make every code block raw or remove all outer framing.

Do not select these themes merely to improve the appearance of documentation examples. An example that should remain literal needs escaped/readable rendering. Their exact effect depends on the installed templates and overrides; the website installation inspected for this guide and the newer source renderer are different versions.

The HTML-language plus `{INJECT}` projection described above is explicit in current source. Check the version-matched rendered result before choosing it for an existing website. On the older installation used for the initial guide, literal HTML code examples needed paragraphs with rich-text code annotation to remain visible as text. A source rule and a theme-file inspection explain their mechanisms; they do not replace a runtime check of the final page.

## Choose the owner

| Change | Edit |
| --- | --- |
| Text, images, links | Owning Notion blocks |
| Route/publication/composition | CMS properties |
| Shared menu/footer copy | Selected framing row |
| Reusable component/template styling | Theme override |
| Small head/body token | Internal code block with exact caption |
| Reviewed body markup | HTML block captioned `{INJECT}` |
| A form that visitors fill in | JSON or XML block captioned `{FORM}` |

Do not repair an editorial link in generated HTML; regeneration can overwrite it. See [themes and layout](themes-and-layout.md).
