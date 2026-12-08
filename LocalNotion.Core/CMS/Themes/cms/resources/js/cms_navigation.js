// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the MIT software license, see the accompanying file
// LICENSE or visit https://opensource.org/license/mit.
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

// Site navigation of CMS pages with Swup (https://swup.js.org, resources/swup). A link to another page of the site fetches that page in the
// background and swaps its menu and content into the open document, so the browser keeps its scripts, styles and fonts. The content fades
// out and in, a thin bar at the top shows a page that takes a while, and a page under the pointer is fetched before it is clicked. The
// scripts of a page set up every page through LocalNotion.onPage and LocalNotion.onLeave (ln.js).
//
// The CMS configures it with the Internal page's code block captioned "page_navigation", which the page carries in #ln-navigation-config:
// empty for the defaults below, "off" for ordinary page loads, or a JSON object with any of the defaults, such as
// {"transition": "none"} or {"duration": 300, "preload": false}.
(function () {
    'use strict';

    var defaults = {
        enabled: true,          // false loads every page as before
        transition: 'fade',     // "fade" or "none"
        duration: 200,          // milliseconds of the fade out; the fade in takes half as long again
        progress: true,         // the bar at the top while a page is loading
        progressDelay: 150,     // milliseconds after the fade before the bar shows, so a page fetched in advance never shows it
        preload: true,          // fetch a page when the pointer rests on its link or the link has the focus
        ignore: '',             // a CSS selector of further links that load their page as before
        pageViews: false        // send a Google Analytics page_view for each page shown (GA4 counts history changes by itself)
    };

    function readConfiguration() {
        var element = document.getElementById('ln-navigation-config');
        var text = element ? element.textContent.trim() : '';
        var configuration = Object.assign({}, defaults);
        if (!text || text.charAt(0) === '{' && text.charAt(text.length - 1) === '}' && text.indexOf('"') < 0 && text.indexOf(':') < 0)
            return configuration; // empty, or an unexpanded token of a page rendered outside Local Notion
        var word = text.toLowerCase();
        if (['off', 'false', 'no', 'none', 'disabled'].indexOf(word) >= 0)
            return Object.assign(configuration, { enabled: false });
        if (['on', 'true', 'yes', 'enabled'].indexOf(word) >= 0)
            return configuration;
        try {
            var given = JSON.parse(text);
            if (given && typeof given === 'object')
                return Object.assign(configuration, given);
        } catch (error) {
            // A wrong setting must not stop the site from working.
        }
        console.warn('Local Notion: the page_navigation setting is not "off" or a JSON object, so the defaults apply.', text);
        return configuration;
    }

    var configuration = readConfiguration();
    var containers = ['#ln-navbar', '#ln-content'];
    if (!configuration.enabled || window.location.protocol === 'file:' || document.body.classList.contains('ln-offline') ||
        !window.Swup || !window.LocalNotion || !window.LocalNotion.enterPage || !containers.every(function (selector) { return document.querySelector(selector); }))
        return;

    var root = document.documentElement;
    // The elements of the head that pages declare, as opposed to those that scripts added. Of the first page's head only the elements
    // that scripts do not add are known to be its own.
    var fromPages = new WeakSet(Array.from(document.head.children).filter(function (element) { return !element.matches('style, script'); }));
    var animate = configuration.transition !== 'none';
    var duration = Math.max(0, Number(configuration.duration) || 0);
    root.style.setProperty('--ln-navigation-duration', duration + 'ms');
    root.classList.add('ln-navigation');

    // A file, a download, a link into the page itself and a link that the CMS sets apart load as before. A link into the same page jumps
    // as the browser does, which the tabs and the article navigation listen to. A Bootstrap toggle and a bare "#" link, such as the filters
    // of a gallery, are buttons of the page and no visit at all.
    function ignoreVisit(url, context) {
        var element = context && context.el;
        if (element && (element.closest('[data-no-swup]') || element.hasAttribute('download') || element.hasAttribute('data-bs-toggle') ||
            element.getAttribute('href') === '#' || configuration.ignore && element.matches(configuration.ignore)))
            return true;
        var target;
        try { target = new URL(url, window.location.href); } catch (error) { return true; }
        if (target.origin !== window.location.origin)
            return true;
        if (/\.(?!html?$)[a-z0-9]{1,8}$/i.test(target.pathname) || /^\/(\.localnotion|\.git|themes|render-assets|files)\//i.test(target.pathname))
            return true;
        return target.pathname === window.location.pathname && target.search === window.location.search && !!target.hash;
    }

    // A fixed or sticky menu covers the top of the window, which a heading that a link jumps to stays clear of.
    function scrollOffset() {
        var padding = parseFloat(window.getComputedStyle(root).scrollPaddingTop);
        if (padding > 0)
            return padding;
        return Array.from(document.querySelectorAll('.navbar')).reduce(function (maximum, navbar) {
            var style = window.getComputedStyle(navbar);
            if (style.position !== 'sticky' && style.position !== 'fixed')
                return maximum;
            return Math.max(maximum, navbar.getBoundingClientRect().bottom);
        }, 0);
    }

    var plugins = [
        // The head takes the title, descriptions and stylesheets of the next page. Scripts stay, and so does what scripts added to the head,
        // such as the styles of MathJax and the stylesheets of content loaded ahead below.
        new SwupHeadPlugin({ awaitAssets: true, persistTags: function (element) { return element.matches('script') || !fromPages.has(element); } }),
        new SwupA11yPlugin(),
        new SwupScrollPlugin({ animateScroll: { betweenPages: false, samePageWithHash: true, samePage: true }, offset: scrollOffset })
    ];
    if (configuration.preload)
        plugins.push(new SwupPreloadPlugin());
    if (configuration.progress)
        plugins.push(new SwupProgressPlugin({ className: 'ln-navigation-progress', delay: (animate ? duration : 0) + Math.max(0, Number(configuration.progressDelay) || 0) }));

    var swup = new Swup({
        containers: containers,
        animationSelector: animate ? '[data-ln-navigation-animate]' : false,
        ignoreVisit: ignoreVisit,
        plugins: plugins
    });

    // A protected page asks for its credential with a dialog of the browser. A page fetched in the background never asks, and the visit
    // then loads the page as before, which asks.
    swup.hooks.before('fetch:request', function (visit, args) {
        args.options.credentials = 'omit';
    });

    // A page loads as before when the visit fails. As Swup does by itself, a page whose address is already in the history goes back
    // first, because a document that replaced that entry would also answer Back.
    function loadAsBefore(visit) {
        var url = visit.to.url + (visit.to.hash || '');
        if (window.location.pathname + window.location.search !== visit.to.url) {
            window.location.assign(url);
            return;
        }
        window.removeEventListener('popstate', swup.handlePopState);
        window.addEventListener('popstate', function () { window.location.assign(url); }, { once: true });
        window.history.back();
    }
    swup.hooks.replace('visit:fail', function (visit, args) {
        console.error(args && args.error);
        loadAsBefore(visit);
    });

    // A page without the containers of this one, such as a protected page or one of another shell, loads as before. That is no fault,
    // so the visit ends without one. The containers are elements of the markup: text in a code block that names them is escaped.
    var markers = containers.map(function (selector) {
        return new RegExp('<[a-z][^>]*\\sid\\s*=\\s*["\']?' + selector.slice(1) + '["\'\\s/>]', 'i');
    });
    swup.hooks.on('page:load', function (visit, args) {
        var html = args && args.page && args.page.html;
        if (typeof html !== 'string' || markers.every(function (marker) { return marker.test(html); }))
            return;
        visit.abort();
        loadAsBefore(visit);
    });

    // The scripts loaded so far, which a later page does not load again: its scripts set it up through LocalNotion.onPage.
    var loaded = new Set(Array.from(document.scripts).filter(function (script) { return script.src; }).map(function (script) { return script.src; }));

    // A move between the pages of one library keeps its topic list in place and fades only the article.
    swup.hooks.on('visit:start', function (visit) {
        var element = visit.trigger && visit.trigger.el;
        root.classList.toggle('ln-navigation-library', !!(element && element.closest('.ln-library')));
    });
    swup.hooks.on('visit:end', function () {
        root.classList.remove('ln-navigation-library');
    });

    // The stylesheets of the next page load before its content shows, so that it never shows unstyled. The content brings its own links
    // to them, so the early copies go once it shows: a stylesheet of one page must not stay on the pages after it.
    var early = [];
    swup.hooks.on('visit:end', function () {
        early.splice(0).forEach(function (link) { link.remove(); });
    });
    swup.hooks.before('content:replace', function (visit) {
        var incoming = visit.to.document;
        if (!incoming)
            return;
        var present = new Set(Array.from(document.querySelectorAll('link[rel="stylesheet"]')).map(function (link) { return link.href; }));
        var waits = [];
        containers.forEach(function (selector) {
            var container = incoming.querySelector(selector);
            if (!container)
                return;
            container.querySelectorAll('link[rel="stylesheet"][href]').forEach(function (link) {
                var href = new URL(link.getAttribute('href'), visit.to.url ? new URL(visit.to.url, window.location.href) : window.location.href).href;
                if (present.has(href))
                    return;
                present.add(href);
                var copy = document.createElement('link');
                copy.rel = 'stylesheet';
                copy.href = href;
                waits.push(new Promise(function (resolve) {
                    copy.onload = copy.onerror = resolve;
                    setTimeout(resolve, 3000);
                }));
                early.push(copy);
                document.head.appendChild(copy);
            });
        });
        return Promise.all(waits);
    });

    // The scripts of the page that leaves stop before its content goes.
    swup.hooks.before('content:replace', function () {
        window.LocalNotion.leavePage();
    });

    // The new content takes the classes of its page's body, runs its own scripts in order and is set up before it shows.
    swup.hooks.on('content:replace', function (visit) {
        var incoming = visit.to.document;
        if (incoming && incoming.body)
            document.body.className = incoming.body.className;
        if (incoming && incoming.head) {
            var declared = new Set(Array.from(incoming.head.children).map(function (element) { return element.outerHTML; }));
            Array.from(document.head.children).forEach(function (element) {
                if (declared.has(element.outerHTML))
                    fromPages.add(element);
            });
        }
        var scripts = [];
        containers.forEach(function (selector) {
            var container = document.querySelector(selector);
            if (container)
                scripts.push.apply(scripts, Array.from(container.querySelectorAll('script')));
        });
        return scripts.reduce(function (previous, script) {
            return previous.then(function () { return runScript(script); });
        }, Promise.resolve()).then(function () {
            window.LocalNotion.enterPage(visit.history.popstate ? 'back_forward' : 'navigate');
        });
    });

    // A script in content that arrived with a page does not run by itself. One that the document already loaded is left as it is.
    // Cloudflare's Rocket Loader gives every script of a page a type of its own ("<id>-text/javascript") and runs them on a full load
    // only, so such a script runs here with the type it had.
    function runScript(script) {
        var type = (script.getAttribute('type') || '').trim().toLowerCase();
        var rocket = /^[0-9a-f]+-(text\/javascript|application\/javascript|module)$/.exec(type);
        if (rocket)
            type = rocket[1];
        if (type && ['text/javascript', 'application/javascript', 'module'].indexOf(type) < 0)
            return Promise.resolve();
        if (script.src && loaded.has(script.src))
            return Promise.resolve();
        var replacement = document.createElement('script');
        Array.from(script.attributes).forEach(function (attribute) { replacement.setAttribute(attribute.name, attribute.value); });
        if (rocket)
            replacement.setAttribute('type', type);
        if (!script.src) {
            replacement.textContent = script.textContent;
            script.replaceWith(replacement);
            return Promise.resolve();
        }
        loaded.add(script.src);
        replacement.async = false;
        return new Promise(function (resolve) {
            replacement.onload = replacement.onerror = resolve;
            setTimeout(resolve, 10000);
            script.replaceWith(replacement);
        });
    }

    swup.hooks.on('page:view', function () {
        if (configuration.pageViews && typeof window.gtag === 'function')
            window.gtag('event', 'page_view', { page_location: window.location.href, page_title: document.title });
    });

    // Clickable cards that the CMS writes with onclick="location.href='...'" go the same way as links.
    document.addEventListener('click', function (event) {
        if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey)
            return;
        var card = event.target.closest && event.target.closest('[onclick]');
        if (!card || event.target.closest('a[href],button,input,select,textarea,label'))
            return;
        var match = /^\s*(?:window\.)?location\.href\s*=\s*(['"])([^'"]+)\1\s*;?\s*$/.exec(card.getAttribute('onclick') || '');
        if (!match)
            return;
        var url = new URL(match[2], window.location.href);
        if (ignoreVisit(url.href, { el: card }))
            return;
        event.preventDefault();
        event.stopPropagation();
        swup.navigate(url.pathname + url.search + url.hash);
    }, true);

    window.LocalNotion.navigation = swup;
})();
