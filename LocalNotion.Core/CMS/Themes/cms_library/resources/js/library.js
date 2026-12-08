// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the MIT software license, see the accompanying file
// LICENSE or visit https://opensource.org/license/mit.
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

// The library presentation. A page carries the way to its own place. The library's index file, when the page names one, holds the whole
// hierarchy as markup, stored under the library's key in window.localNotionLibraries, and replaces what the page carries.
(function () {
    // The hierarchy of each library that this document has already received. Site navigation shows the next page of a library in the same
    // document, whose topic list then has the whole hierarchy at once instead of the page's own part of it.
    var received = {};

    // Asks for a library's index file and hands its markup on, or nothing when the file cannot be had. A proxy may have told the browser to
    // keep the file, so the request says to check for a newer one. A page opened from disk cannot ask that way and loads the file as a script.
    function loadIndex(url, key, done) {
        if (!window.fetch || window.location.protocol === 'file:') {
            var element = document.createElement('script');
            element.src = url;
            element.onload = function () { done((window.localNotionLibraries || {})[key]); };
            element.onerror = function () { done(null); };
            document.head.appendChild(element);
            return;
        }
        window.fetch(url, { cache: 'no-cache', credentials: 'same-origin' })
            .then(function (response) { return response.ok ? response.text() : Promise.reject(new Error('The index file was not served')); })
            // The file assigns one string, which is read here without running the file.
            .then(function (text) { done(JSON.parse(text.slice(text.indexOf('] = ') + 4).replace(/;\s*$/, ''))); })
            .catch(function () { done(null); });
    }

    function initialize() {
        document.querySelectorAll('.ln-library').forEach(function (library) {
            if (library.dataset.lnLibraryInitialized)
                return;
            library.dataset.lnLibraryInitialized = 'true';
            var key = library.dataset.lnLibrary || '';
            var sidebar = library.querySelector('.ln-library-sidebar');
            var tree = library.querySelector('.ln-library-tree');
            var layout = library.querySelector('.ln-library-layout');
            var bar = library.querySelector('.ln-library-bar');
            var topicsButton = library.querySelector('.ln-library-bar-topics');
            var contentsButton = library.querySelector('.ln-library-bar-contents');
            var panel = library.querySelector('.ln-library-bar-panel');
            var backdrop = library.querySelector('.ln-library-backdrop');
            var pager = library.querySelector('.ln-library-pager');
            var search = library.querySelector('.ln-library-search');
            var index = library.querySelector('[data-ln-library-index]');
            if (!sidebar || !tree || !layout)
                return;
            // What this page set up outside its own elements, which site navigation removes before it shows another page.
            var stops = [];
            function listen(target, type, handler, options) {
                target.addEventListener(type, handler, options);
                stops.push(function () { target.removeEventListener(type, handler, options); });
            }
            if (typeof received[key] === 'string')
                tree.innerHTML = received[key];

            // The topics that the reader opened and the place of the list are kept while the reader moves through the library.
            var storageKey = 'ln-library:' + key;
            var stored = null;
            try {
                stored = JSON.parse(window.sessionStorage.getItem(storageKey) || 'null');
            } catch (error) {
                stored = null;
            }
            function remember() {
                try {
                    window.sessionStorage.setItem(storageKey, JSON.stringify({
                        open: Array.from(tree.querySelectorAll('.ln-library-topic.ln-library-open')).map(function (topic) { return topic.dataset.lnLibrarySlug; }),
                        top: sidebar.scrollTop
                    }));
                } catch (error) {
                    // A browser without session storage opens the current branch on every page.
                }
            }
            function setOpen(topic, open) {
                topic.classList.toggle('ln-library-open', open);
                var toggle = topic.querySelector(':scope > .ln-library-row > .ln-library-toggle');
                if (toggle)
                    toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
            }
            function topicOf(element) {
                return element.parentElement ? element.parentElement.closest('.ln-library-topic') : null;
            }

            // Arranges the topic list as it stands: the current page is marked, the topics on the way to it and the ones that the reader
            // opened are open, and previous and next follow the order of the list. It runs for the page's own list and again for the whole one.
            function arrange() {
                var places = Array.from(tree.querySelectorAll('[data-ln-library-slug]'));
                var here = places.find(function (place) { return place.dataset.lnLibrarySlug === library.dataset.lnLibraryCurrent; }) || null;
                tree.querySelectorAll('[aria-current="page"]').forEach(function (link) { link.setAttribute('aria-current', 'false'); });
                tree.querySelectorAll('.ln-library-topic').forEach(function (topic) {
                    topic.classList.remove('ln-library-current', 'ln-library-on-path');
                    setOpen(topic, false);
                });
                if (here) {
                    var link = here.matches('a') ? here : here.querySelector(':scope > a, :scope > .ln-library-row > a');
                    if (link)
                        link.setAttribute('aria-current', 'page');
                    if (here.classList.contains('ln-library-topic'))
                        here.classList.add('ln-library-current');
                    for (var topic = here.classList.contains('ln-library-topic') ? here : topicOf(here); topic; topic = topicOf(topic)) {
                        topic.classList.add('ln-library-on-path');
                        setOpen(topic, true);
                    }
                }
                if (stored && Array.isArray(stored.open))
                    places.forEach(function (place) {
                        if (place.classList.contains('ln-library-topic') && stored.open.indexOf(place.dataset.lnLibrarySlug) >= 0)
                            setOpen(place, true);
                    });

                // A topic's own pages come before its topics, and the last page of a topic leads into the next topic.
                if (!pager)
                    return;
                var entries = Array.from(tree.querySelectorAll('.ln-library-entry'));
                var position = here && here.classList.contains('ln-library-entry') ? entries.indexOf(here) : -1;
                var root = tree.querySelector('.ln-library-root');
                var shown = false;
                [['.ln-library-previous', position - 1, 'Previous', false], ['.ln-library-next', position + 1, 'Next', true]].forEach(function (side) {
                    var target = pager.querySelector(side[0]);
                    var entry = position < 0 ? null : entries[side[1]];
                    if (!target)
                        return;
                    target.hidden = !entry;
                    if (!entry)
                        return;
                    var destination = entry.querySelector('a');
                    var topic = topicOf(entry);
                    var name = topic ? topic.querySelector(':scope > .ln-library-row > .ln-library-topic-link') : root;
                    var where = topic === topicOf(here) || !name ? '' : ' in ' + name.textContent.trim();
                    target.href = destination.getAttribute('href');
                    target.querySelector('.ln-library-pager-label').textContent = side[3] ? side[2] + where + ' →' : '← ' + side[2] + where;
                    target.querySelector('.ln-library-pager-title').textContent = destination.textContent.trim();
                    shown = true;
                });
                pager.hidden = !shown;
            }
            listen(window, 'pagehide', remember);
            tree.addEventListener('click', function (event) {
                var toggle = event.target.closest('.ln-library-toggle');
                if (!toggle)
                    return;
                var topic = toggle.closest('.ln-library-topic');
                setOpen(topic, !topic.classList.contains('ln-library-open'));
                remember();
            });

            // The search covers the library, through Google.
            if (search)
                search.addEventListener('submit', function (event) {
                    event.preventDefault();
                    var query = search.querySelector('input[type="search"]').value.trim();
                    if (!query)
                        return;
                    var scope = new URL(library.dataset.lnLibraryUrl || '.', window.location.href);
                    window.location.href = 'https://www.google.com/search?q=' + encodeURIComponent(query + ' site:' + scope.host + scope.pathname);
                });

            // On a phone the hierarchy is a drawer.
            function setDrawer(open) {
                library.classList.toggle('ln-library-drawer-open', open);
                if (topicsButton)
                    topicsButton.setAttribute('aria-expanded', open ? 'true' : 'false');
            }
            if (topicsButton)
                topicsButton.addEventListener('click', function () { setDrawer(true); });
            var close = library.querySelector('.ln-library-drawer-close');
            if (close)
                close.addEventListener('click', function () { setDrawer(false); });
            if (backdrop)
                backdrop.addEventListener('click', function () { setDrawer(false); });
            listen(document, 'keydown', function (event) {
                if (event.key === 'Escape')
                    setDrawer(false);
            });

            // "On this page" lists the headings of the article.
            var headings = Array.from(library.querySelectorAll('.ln-library-main .ln-page-children h1[id], .ln-library-main .ln-page-children h2[id], ' +
                '.ln-library-main .ln-page-children h3[id]')).filter(function (heading) {
                return heading.id && !heading.hasAttribute('data-toc-skip') && heading.textContent.trim();
            });
            var contents = Array.from(library.querySelectorAll('.ln-library-toc'));
            contents.forEach(function (list) {
                headings.forEach(function (heading) {
                    var item = document.createElement('li');
                    var entry = document.createElement('a');
                    entry.href = '#' + heading.id;
                    entry.dataset.level = heading.tagName.substring(1);
                    entry.textContent = heading.textContent.trim();
                    item.appendChild(entry);
                    list.appendChild(item);
                });
            });
            if (headings.length === 0) {
                layout.classList.add('ln-library-no-rail');
                if (contentsButton)
                    contentsButton.hidden = true;
            }
            function setPanel(open) {
                if (!panel)
                    return;
                panel.classList.toggle('ln-library-open', open);
                if (contentsButton)
                    contentsButton.setAttribute('aria-expanded', open ? 'true' : 'false');
            }
            if (contentsButton && panel) {
                contentsButton.addEventListener('click', function () { setPanel(!panel.classList.contains('ln-library-open')); });
                panel.addEventListener('click', function (event) {
                    if (event.target.closest('a'))
                        setPanel(false);
                });
            }

            // The columns start under the site's menu, whatever its height, and a heading that a link jumps to stays clear of it.
            var navbars = Array.from(document.querySelectorAll('.navbar'));
            function measure() {
                var top = navbars.reduce(function (maximum, navbar) {
                    var style = window.getComputedStyle(navbar);
                    if (style.position !== 'sticky' && style.position !== 'fixed')
                        return maximum;
                    return Math.max(maximum, navbar.getBoundingClientRect().height + (parseFloat(style.top) || 0));
                }, 0);
                var barHeight = bar ? bar.getBoundingClientRect().height : 0;
                library.style.setProperty('--ln-library-top', top + 'px');
                library.style.setProperty('--ln-library-bar', barHeight + 'px');
                document.documentElement.style.scrollPaddingTop = (top + barHeight + 16) + 'px';
                return top + barHeight;
            }

            // The heading that the reader has reached is marked in "On this page".
            function mark() {
                if (headings.length === 0)
                    return;
                var line = measure() + 24;
                var reached = headings[0];
                headings.forEach(function (heading) {
                    if (heading.getBoundingClientRect().top <= line)
                        reached = heading;
                });
                contents.forEach(function (list) {
                    list.querySelectorAll('a').forEach(function (entry) {
                        entry.classList.toggle('ln-library-active', entry.getAttribute('href') === '#' + reached.id);
                    });
                });
            }

            // The list returns to where the reader left it. It moves only when the current entry is then out of sight, and its topic leads the
            // list under the search box when the topic fits.
            function settle() {
                measure();
                if (stored && typeof stored.top === 'number')
                    sidebar.scrollTop = stored.top;
                var active = tree.querySelector('[aria-current="page"]');
                var view = sidebar.getBoundingClientRect();
                var lead = search ? search.getBoundingClientRect().bottom - view.top : 0;
                if (active && (active.getBoundingClientRect().bottom > view.bottom - 16 || active.getBoundingClientRect().top < view.top + lead)) {
                    var topic = topicOf(active);
                    var from = topic && active.getBoundingClientRect().bottom - topic.getBoundingClientRect().top < sidebar.clientHeight - lead - 16
                        ? topic.getBoundingClientRect().top - lead
                        : active.getBoundingClientRect().top - sidebar.clientHeight * 0.4;
                    sidebar.scrollTop = Math.max(0, from - view.top + sidebar.scrollTop);
                }
                mark();
            }
            listen(window, 'scroll', mark, { passive: true });
            listen(window, 'resize', mark, { passive: true });
            if (typeof ResizeObserver !== 'undefined') {
                var observer = new ResizeObserver(measure);
                navbars.forEach(function (navbar) { observer.observe(navbar); });
                stops.push(function () { observer.disconnect(); });
            }
            arrange();
            measure();
            if (document.readyState === 'complete')
                settle();
            else
                listen(window, 'load', settle, { once: true });

            if (window.LocalNotion && window.LocalNotion.onLeave)
                window.LocalNotion.onLeave(function () {
                    remember();
                    stops.forEach(function (stop) { stop(); });
                    document.documentElement.style.scrollPaddingTop = '';
                });

            // The whole hierarchy replaces the page's own part of it as soon as it has arrived.
            if (index)
                loadIndex(index.dataset.lnLibraryIndex, key, function (markup) {
                    if (typeof markup !== 'string' || !tree.isConnected)
                        return;
                    if (markup === received[key])
                        return;
                    received[key] = markup;
                    tree.innerHTML = markup;
                    arrange();
                    if (document.readyState === 'complete')
                        settle();
                });
        });
    }
    // Every page that shows a library sets it up, also one that site navigation shows later in the same document.
    if (window.LocalNotion && window.LocalNotion.onPage)
        window.LocalNotion.onPage(initialize);
    else if (document.readyState === 'loading')
        document.addEventListener('DOMContentLoaded', initialize, { once: true });
    else
        initialize();
})();
