# Local Notion website themes

These are the themes of Local Notion's websites. LocalNotion.Core embeds them, and `CMSThemeProvider`, which LocalNotion.Core's `ModuleConfiguration` registers, puts them in front of the built-in themes of Sphere10.Framework.Web.VisualRenderer in the started Framework. A name the website themes do not hold falls through to the renderer, so they build on its `default` theme and modifiers.

- The site frame `cms` and its family: `cms_articles`, `cms_footer`, `cms_gallery`, `cms_header`, `cms_library`, `cms_navbar` and `cms_section`.
- `page_minimalist` and `carousel_particles`, which loads the particles script of `cms`.
- The section spacing modifiers `section_padding_top_*` and `section_padding_bottom_*` and the section separators `separator_ascend_right`, `separator_curve_down`, `separator_curve_up` and `separator_line_up`, which draw the separator of a section, header, menu or footer. Authors still choose them in Notion as the themes `shape_ascend_right` and the rest, which the CMS gives the part as its separator.
- The Refined Navbar 1.1.3 presets.

The themes from `cms` to `shape_line_up` (now `separator_line_up`) moved here from the renderer on 6 December 2026 with their bytes unchanged. Like the Refined Navbar presets, they carry the MIT license in `LICENSE.txt`; their third-party browser components and images, including the GPL or commercial Isotope, are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), which the build copies to `licenses/LocalNotion.Core/`. Their online files are published to the CDN at `local-notion/themes/<theme>/`.

`RepositoryThemeDeployment` installs missing private definitions of the whole chain under the repository's configured Themes path. It also installs the resources of every theme whose `online_url` is site-relative, such as `themes/navbar_refined/resources` and `themes/navbar_bg_aux/resources`, beneath the resolved repository directory. Existing private templates and public resource overrides, including empty files, are preserved.

The blank CMS schema offers six menu presentation options: `navbar_refined`, `navbar_refined_product_cards`, `navbar_refined_compact`, `navbar_refined_wide`, `navbar_standard`, and `navbar_bg_aux`. They are Themes, not Tags. The schema does not select a menu style or populate content rows.

The refined and standard layouts are alternatives. The auxiliary modifier consumes the existing `color_aux_*` contrast pairs; a menu does not have to share the body background. See the [CMS navigation guide](../../../docs/cms/headers-and-navigation.md).
