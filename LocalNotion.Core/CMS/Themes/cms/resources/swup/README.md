# Swup

`swup-4.10.0.bundle.min.js` is [Swup](https://swup.js.org) 4 with five of its official plugins, which `cms_navigation.js` uses for the
site navigation of CMS pages. Each part is the unchanged `dist` UMD file of its npm package, concatenated in this order and without the
`sourceMappingURL` comments:

| Package | Version | File | npm integrity of the package |
| --- | --- | --- | --- |
| `swup` | 4.10.0 | `dist/Swup.umd.js` (global `Swup`) | `sha512-bzl5u94ovy5YDc+6No28De2TgMWK47Ym0uuMpN9kmzu+NWm3/mhQrmRPjArsFpfVTWO1nMFUZrKRwpRjS6eNJg==` |
| `@swup/preload-plugin` | 3.2.12 | `dist/index.umd.js` (global `SwupPreloadPlugin`) | `sha512-syDXSjN9ltEenkAhOtRx0yxJWNBSmZncZUNmiuZbtoImdwMTL6/GJue1LOCzRxemOE1wttui1SkgqJyEcu6UIA==` |
| `@swup/progress-plugin` | 3.2.0 | `dist/index.umd.js` (global `SwupProgressPlugin`) | `sha512-Ur+D4+aee9swR6pn7JbEyGMwVP1BTcN5ygjlno7IaSQ/vMZbuJ73po1RkKlIi86p+/PZ+1kynkH4K4eMZuHKKg==` |
| `@swup/head-plugin` | 2.3.1 | `dist/index.umd.js` (global `SwupHeadPlugin`) | `sha512-kdv60fO9c0/3+K40f7Fj/uV34nSuuPeCsld83J5uVVFizOmoovA737C5M1Iqac5Spf2GLU7q+mhN6AbohSIBjA==` |
| `@swup/a11y-plugin` | 5.2.2 | `dist/index.umd.js` (global `SwupA11yPlugin`) | `sha512-Y+hToNsODVnlc+scP0p9+xcMkoiBMYzKg5XggI9rRhpR35Vwctog/L0Mj3rhNT3fhI/srtSVNILJMtqbTlimFA==` |
| `@swup/scroll-plugin` | 4.0.0 | `dist/index.umd.js` (global `SwupScrollPlugin`) | `sha512-13cR7zVGanAVgdJwszTPuyZxJ8cVo0ylGgVsf2OF/hZUzEpvmrd0pMdo3d4v8O6c+bB/np6hpCHPDLxkmL40xg==` |

The UMD files already contain the small libraries the packages depend on (`delegate-it`, `path-to-regexp`, `@swup/plugin`,
`focus-options-polyfill`, `compute-scroll-into-view`). All of them are MIT licensed; `LICENSE` holds the licence of each package.

To update, take the new versions with `npm pack <package>@<version>`, check each tarball against the `dist.integrity` that
`npm view <package>@<version>` reports, and concatenate the same six files again under a file name with the new Swup version.
