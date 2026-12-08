# Local Notion website themes third-party notices

This document accompanies the Local Notion website themes, which LocalNotion.Core
embeds and puts in front of the Sphere10.Framework.Web.VisualRenderer built-in
themes. Their browser libraries and images remain subject to their own licenses.
Neither Local Notion's GPL license nor the MIT license of the theme presets
replaces those licenses, grants rights held by third parties, or restricts rights
that their licenses grant. Preserve the applicable copyright, license and
attribution notices when redistributing those components or generated output
that includes them. The renderer's own components are listed in its
`THIRD-PARTY-NOTICES.md`.

Paths beginning with `cms/` identify files below `LocalNotion.Core/CMS/Themes/`.
The same files are served from the theme CDN or deployed into a website
repository's themes folder. A component's inclusion in this list is not a
representation that every proposed use or redistribution is licensed. This
document records identified components and known provenance gaps; it is not an
exhaustive legal-clearance certificate.

## Identified components and license notices

| Component | Bundled version or identifying information | Path | License and attribution source |
| --- | --- | --- | --- |
| imagesLoaded, including its packaged event-emitter code | 5.0.0, as recorded in the packaged-file header | `cms/resources/js/imagesloaded.pkgd.min.js` | MIT. Copyright (c) 2011-2022 David DeSandro and contributors. [Versioned license](https://github.com/desandro/imagesloaded/blob/v5.0.0/LICENSE.md). |
| particles.js | 2.0.0, as recorded in the file header | `cms/resources/js/particles.min.js` | MIT. Copyright (c) 2015, Vincent Garreau. [License](https://github.com/VincentGarreau/particles.js/blob/master/LICENSE.md). |
| Typed.js | The bundled UMD file is byte-for-byte identical to the files distributed in tags v2.0.16 and v2.1.0 | `cms/resources/js/typed.umd.js` | MIT under those historical releases. Copyright (c) 2023 Matt Boldt. [v2.1.0 license](https://github.com/mattboldt/typed.js/blob/v2.1.0/LICENSE.txt). Later upstream releases may use different terms; this notice does not apply their license retroactively. |
| Swup and its Preload, Progress, Head, A11y and Scroll plugins | swup 4.10.0, @swup/preload-plugin 3.2.12, @swup/progress-plugin 3.2.0, @swup/head-plugin 2.3.1, @swup/a11y-plugin 5.2.2 and @swup/scroll-plugin 4.0.0, the unmodified npm `dist` UMD files concatenated into one bundle; versions and npm integrity hashes in `cms/resources/swup/README.md` | `cms/resources/swup/swup-4.10.0.bundle.min.js` | MIT. Copyright (c) 2017 Georgy Marchuk (swup and the Preload, Head and Scroll plugins); Copyright (c) 2020 Philipp Daun (the Progress and A11y plugins). Complete notices retained at `cms/resources/swup/LICENSE` and copied to the build output under `licenses/LocalNotion.Core/third-party/Swup/`. The UMD files also contain the MIT-licensed `delegate-it`, `path-to-regexp`, `@swup/plugin`, `focus-options-polyfill` and `compute-scroll-into-view`, whose own notices are not separately recorded. [Project](https://github.com/swup/swup/tree/4.10.0). |
| classnames code bundled in Feather | Exact classnames version is not recorded in its retained copyright comments | Within `cms/resources/js/feather.min.js` | MIT. The embedded notice states: Copyright (c) 2016 Jed Watson. [Project](https://github.com/JedWatson/classnames). |
| core-js code bundled in Feather | 3.1.3, as recorded in the embedded metadata | Within `cms/resources/js/feather.min.js` | MIT. Copyright (c) 2014-2019 Denis Pushkarev. Embedded metadata also states copyright 2019 Denis Pushkarev. [Versioned license](https://github.com/zloirock/core-js/blob/v3.1.3/LICENSE). |

The copyright notices in the table and the complete MIT permission and warranty
text below together form the MIT notices for the identified MIT components.
They apply separately to each component, with its own copyright holder.

### MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Additional browser components with incomplete version records

The following files identify their upstream projects by their filenames and
browser APIs, but contain no complete upstream version/license banner. Upstream
MIT notices are recorded here for attribution. They do not establish the exact
origin, modifications or complete dependency inventory of the bundled copies.

| Component | Files | Upstream notice |
| --- | --- | --- |
| AOS (Animate On Scroll) | `cms/resources/js/aos.min.js`; `cms/resources/css/aos.css` | MIT. Copyright (c) 2015 Michał Sajnóg. [Upstream license](https://github.com/michalsnik/aos/blob/v2.3.4/LICENSE). The bundled JavaScript is not byte-identical to that tag's `dist/aos.js`; the tag is a license reference, not an asserted bundled version. |
| BigPicture | `cms/resources/js/BigPicture.min.js` | MIT. Copyright (c) 2019 Henry Dollman, https://henrygd.me. [Upstream license](https://github.com/henrygd/bigpicture/blob/master/LICENSE). Exact bundled version is unrecorded. |
| Feather icons | `cms/resources/js/feather.min.js` | MIT. Copyright (c) 2013-2023 Cole Bemis in the referenced upstream release. [Upstream license](https://github.com/feathericons/feather/blob/v4.29.2/LICENSE). Exact bundled Feather version is unrecorded; do not confuse core-js's embedded 3.1.3 version with the Feather version. |

The MIT permission and warranty text above accompanies these upstream copyright
notices. Retain the component-specific notices already present in their files.

## Isotope: separate GPL or commercial terms

File: `cms/resources/js/isotope.pkgd.min.js`.

The retained header identifies Isotope PACKAGED v3.0.6, Copyright 2010-2018
Metafizzy, and states that it is licensed under GPLv3 for open-source use or the
Isotope Commercial License for commercial use.

Local Notion is distributed under the GPLv3, so it can carry Isotope under the
GPLv3 terms, with their source, copyright and license obligations. Its linking
exception and the MIT license of the theme presets grant no Isotope rights. A
website or application that redistributes Isotope under other terms must hold an
applicable Isotope license; this document does not represent that a commercial
license has been obtained.

See [Isotope licensing](https://isotope.metafizzy.co/license.html), the
[upstream v3.0.6 distribution](https://github.com/metafizzy/isotope/tree/v3.0.6),
and the [GNU GPL version 3](https://www.gnu.org/licenses/gpl-3.0.html).

## Images with unrecorded provenance

File: `cms/resources/img/bx_loader.gif`.

This copy does not contain a complete license/copyright notice establishing its
provenance and redistribution rights. No permissive license is asserted for it.
Its provenance and any necessary permissions must be resolved before relying on
it for a particular redistribution.

## Redistribution and generated assets

Keep this notice and the applicable third-party license files with redistributed
binaries. If generated HTML, themes or exported asset bundles include
third-party software or artwork, preserve the notices and satisfy the terms for
those included components. Serving an asset through a CDN does not change its
license or remove applicable attribution and permission requirements.
