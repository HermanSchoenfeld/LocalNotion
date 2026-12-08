// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the MIT software license, see the accompanying file
// LICENSE or visit https://opensource.org/license/mit.
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

(function () {
    function initialize() {
        document.querySelectorAll('.ln-articles-portal').forEach(function (portal) {
            if (portal.dataset.lnArticlesInitialized)
                return;
            portal.dataset.lnArticlesInitialized = 'true';
            // What this page set up outside its own elements, which site navigation removes before it shows another page.
            var stops = [];
            var topics = portal.querySelector('.ln-articles-topics');
            var desktop = window.matchMedia('(min-width: 992px)');
            function setTopicPresentation() {
                topics.open = desktop.matches;
            }
            setTopicPresentation();
            desktop.addEventListener('change', setTopicPresentation);
            stops.push(function () { desktop.removeEventListener('change', setTopicPresentation); });

            // Observe the settled frame after load, keeping the existing page-loader lifecycle intact.
            function observeHeader() {
                var navbars = Array.from(document.querySelectorAll('.navbar'));
                function measureHeader() {
                    var height = navbars.reduce(function (maximum, navbar) {
                        var style = window.getComputedStyle(navbar);
                        if (style.position !== 'sticky' && style.position !== 'fixed')
                            return maximum;
                        return Math.max(maximum, navbar.getBoundingClientRect().height + (parseFloat(style.top) || 0));
                    }, 0);
                    var value = height + 'px';
                    if (portal.style.getPropertyValue('--ln-articles-measured-header-height') !== value)
                        portal.style.setProperty('--ln-articles-measured-header-height', value);
                }
                measureHeader();
                if (typeof ResizeObserver !== 'undefined') {
                    var observer = new ResizeObserver(measureHeader);
                    navbars.forEach(function (navbar) { observer.observe(navbar); });
                    stops.push(function () { observer.disconnect(); });
                }
                window.addEventListener('resize', measureHeader, { passive: true });
                stops.push(function () { window.removeEventListener('resize', measureHeader, { passive: true }); });
            }
            if (document.readyState === 'complete')
                observeHeader();
            else {
                window.addEventListener('load', observeHeader, { once: true });
                stops.push(function () { window.removeEventListener('load', observeHeader, { once: true }); });
            }
            if (window.LocalNotion && window.LocalNotion.onLeave)
                window.LocalNotion.onLeave(function () {
                    stops.forEach(function (stop) { stop(); });
                });
        });
    }
    // Every page that shows a listing sets it up, also one that site navigation shows later in the same document.
    if (window.LocalNotion && window.LocalNotion.onPage)
        window.LocalNotion.onPage(initialize);
    else
        initialize();
})();
