// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the MIT software license, see the accompanying file
// LICENSE or visit https://opensource.org/license/mit.
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

function PageLoader_Init() {
    // Inject preloader into the body if necessary
    //$("body").prepend('<div id="preloader"><div id="preloader_status"></div></div>');

    var isBot = /bot|googlebot|bingbot|baiduspider|yandexbot|slurp|duckduckbot|applebot|sogou|seznambot|naverbot|exabot|rogerbot|ahrefsbot/i.test(navigator.userAgent);

    var preloader = document.getElementById('preloader');

    if (isBot || !preloader) {
        preloader?.remove();  // Remove if bot or preloader is not found
        return;
    }

    // Select status element as a child of preloader
    var status = preloader.querySelector('#preloader_status');
    if (!status) {
        preloader.remove();  // Clean up if no status found
        return;
    }

    preloader.style.opacity = 1;
    status.style.opacity = 1;

    window.addEventListener('load', function () {
        let fadeOutAmount = 0.1;

        // Fade out status element
        (function fadeStatus() {
            status.style.opacity -= fadeOutAmount;
            if (status.style.opacity <= 0) {
                status.style.display = "none";
            } else {
                setTimeout(fadeStatus, 50);
            }
        })();

        // After 400ms, start fading out the preloader
        setTimeout(() => {
            (function fadePreloader() {
                preloader.style.opacity -= fadeOutAmount;
                if (preloader.style.opacity <= 0) {
                    preloader.style.display = "none";
                    preloader.remove();  // Remove preloader from the DOM
                } else {
                    setTimeout(fadePreloader, 40);
                }
            })();
        }, 400);
    });
}

function SetActiveNavbarItems() {
    // Define the classes to add/remove
    const activeClasses = ['active', 'text-bg-primary'];

    // Get current URL path, query string, and hash
    const currentUrl = window.location.pathname + window.location.search + window.location.hash;

    // Get all nav-links within the navbar, including dropdown items
    const navLinks = document.querySelectorAll('.navbar-nav .nav-link, .navbar-nav .dropdown-item');

    // Iterate over navLinks
    for (let i = 0; i < navLinks.length; i++) {
        const link = navLinks[i];
        const href = link.getAttribute('href');

        // Ignore links with href="#" or empty href
        if (!href || href.includes('#') || href === '') {
            continue;
        }

        const linkUrl = new URL(link.href, window.location.origin);

        // Remove the active classes from all links
        link.classList.remove(...activeClasses);

        // Rule A: Exact URL match or homepage link when on the root
        if (
            (linkUrl.pathname === window.location.pathname) ||
            (linkUrl.pathname === '/' && window.location.pathname === '/')
        ) {
            link.classList.add(...activeClasses);
        }

        // Rule B: Current URL is a sub-folder of the link URL, but not the root
        else if (window.location.pathname.startsWith(linkUrl.pathname) && linkUrl.pathname !== '/') {
            link.classList.add(...activeClasses);
        }
    }
}

function InitializeNestedDropdowns() {
    const nestedDropdowns = document.querySelectorAll('.dropdown-menu .dropdown');

    for (let i = 0; i < nestedDropdowns.length; i++) {
        const submenu = nestedDropdowns[i];
        const parentLink = submenu.querySelector('.dropdown-toggle');
        if (!parentLink || parentLink.dataset.lnNestedDropdown)
            continue;
        parentLink.dataset.lnNestedDropdown = 'true';

        parentLink.addEventListener('click', function (event) {
            event.preventDefault();
            event.stopPropagation(); // Prevent Bootstrap's logic from interfering with nested dropdowns
        });
    }
}

function InitializeSectionSeparatorShapes() {
    function GetEffectiveBackgroundColor(element) {
        let color = window.getComputedStyle(element).backgroundColor;

        // Loop through parent elements to find the first non-transparent, non-translucent color
        while (IsTranslucent(color) && element.parentElement) {
            element = element.parentElement;
            color = window.getComputedStyle(element).backgroundColor;
        }

        return color;
    }

    function IsTranslucent(color) {
        const rgbaMatch = color.match(/^rgba?\((\d+),\s*(\d+),\s*(\d+),?\s*([\d.]+)?\)$/);
        if (rgbaMatch && rgbaMatch[4] !== undefined) {
            const alpha = parseFloat(rgbaMatch[4]);
            return alpha < 1 && alpha >= 0; // Include fully opaque and translucent colors
        }
        return false;
    }

    function IsVisible(element) {
        const nonVisualTags = ['script', 'style', 'meta', 'link'];
        return !nonVisualTags.includes(element.tagName.toLowerCase()) &&
            getComputedStyle(element).display !== 'none' &&
            getComputedStyle(element).visibility !== 'hidden';
    }

    function GetNextLogicalSibling(element) {
        // If the element has a next sibling, return it
        if (element.nextElementSibling) {
            return element.nextElementSibling;
        }

        // If there's no next sibling, move up to the parent and try to get the parent's next sibling
        let parent = element.parentElement;
        while (parent) {
            if (parent.nextElementSibling) {
                return parent.nextElementSibling;
            }
            parent = parent.parentElement; // Keep moving up the hierarchy
        }

        // If no logical sibling is found, return null
        return null;
    }

    function GetNextVisibleLogicalSibling(element) {
        let nextElement = GetNextLogicalSibling(element);
        while (nextElement && !IsVisible(nextElement)) {
            nextElement = GetNextLogicalSibling(nextElement);
        }
        return nextElement;
    }

    // Process each shape
    document.querySelectorAll('.shape').forEach(function (shape) {
        const shapeContainerDiv = shape.closest('.shape-container'); // Get the shape container
        if (!shapeContainerDiv)
            return; // some other shape (not a page separating shape)
        let currentContent = shapeContainerDiv.parentElement;

        let nextContent = GetNextVisibleLogicalSibling(currentContent); // Get the next sibling
        if (nextContent && nextContent.tagName.toLowerCase() === 'main') {
            // If the nextContent is a <main>, get its first child
            nextContent = nextContent.firstElementChild;
            if (nextContent && !IsVisible(nextContent))
                nextContent = GetNextVisibleLogicalSibling(nextContent);
        }
        if (nextContent) {
            const sectionColor = GetEffectiveBackgroundColor(nextContent); // Get effective background color
            const svgPath = shape.querySelector('svg path'); // Find the path inside the SVG
            if (svgPath) {
                // Apply the computed background color as fill, including any alpha
                svgPath.setAttribute('fill', sectionColor); // Set the fill attribute to the background color
            }

            // Adjust the shape bottom so it sits at end of currentContent
            const paddingBottom = window.getComputedStyle(currentContent).paddingBottom;
            shape.style.bottom = `-${paddingBottom}`;
        }
    });
}

function InitializeTypedText() {
    const toggles = document.querySelectorAll('[data-typed]');
    const typed = [];
    toggles.forEach((toggle) => {
        const elementOptions = toggle.dataset.typed ? JSON.parse(toggle.dataset.typed) : {};

        const defaultOptions = {
            typeSpeed: 40,
            backSpeed: 40,
            backDelay: 1000,
            loop: true,
        };

        const options = {
            ...defaultOptions,
            ...elementOptions,
        };

        typed.push(new Typed(toggle, options));
    });
    // Typed keeps typing with timers until it is destroyed.
    LocalNotion.onLeave(function () {
        typed.forEach(function (instance) { instance.destroy(); });
    });
}

function InitializeAnimateOnScroll() {
    const options = {
        duration: 700,
        easing: 'ease-out-quad',
        once: true,
        delay: 10,
        startEvent: 'load',
    };
    AOS.init(options);
    window.AOS = AOS; // Make available globally
}

// AOS keeps the elements it found when it started. Content shown later by site navigation is found again, and shows at once what is in view.
function RefreshAnimateOnScroll() {
    if (window.AOS && typeof window.AOS.refreshHard === 'function')
        window.AOS.refreshHard();
}

function InitializeGalleries() {
    const toggles = document.querySelectorAll('[data-isotope]');
    const filters = document.querySelectorAll('[data-filter]');

    const galleries = [];
    let leaving = false;
    toggles.forEach(function (toggle) {
        imagesLoaded(toggle, function () {
            if (leaving)
                return;
            const options = JSON.parse(toggle.dataset.isotope);

            galleries.push(new Isotope(toggle, options));
        });
    });
    // Isotope lays out again on every resize of the window until it is destroyed.
    LocalNotion.onLeave(function () {
        leaving = true;
        galleries.forEach(function (gallery) { gallery.destroy(); });
    });

    filters.forEach(function (filter) {
        filter.addEventListener('click', function (e) {
            e.preventDefault();

            const cat = filter.dataset.filter;
            const target = filter.dataset.bsTarget;
            const instance = Isotope.data(target);

            instance.arrange({
                filter: cat,
            });
        });
    });

    // Make available globally
    window.Isotope = Isotope;
    window.imagesLoaded = imagesLoaded;
}

function InitializeBigPictures() {
    const toggles = document.querySelectorAll('[data-bigpicture]');

    toggles.forEach(function (toggle) {
        toggle.addEventListener('click', function (e) {
            e.preventDefault();

            const elementOptions = JSON.parse(toggle.dataset.bigpicture);

            const defaultOptions = {
                el: toggle,
                noLoader: true,
            };

            const options = {
                ...defaultOptions,
                ...elementOptions,
            };

            BigPicture(options);
        });
    });

    // Make available globally
    window.BigPicture = BigPicture;
}

// Bootstrap starts a carousel that rides by itself when the window loads. Content shown later by site navigation starts its own.
function StartCarousels() {
    if (!window.bootstrap || !window.bootstrap.Carousel)
        return;
    document.querySelectorAll('[data-bs-ride="carousel"]').forEach(function (element) {
        window.bootstrap.Carousel.getOrCreateInstance(element).cycle();
    });
}

// Carousels and particles move with timers and animation frames, which stop only when they are paused and disposed of: disposing of a
// carousel alone leaves its timer running.
function StopMovingHeaders() {
    LocalNotion.onLeave(function () {
        if (window.bootstrap && window.bootstrap.Carousel)
            document.querySelectorAll('.carousel').forEach(function (element) {
                const carousel = window.bootstrap.Carousel.getInstance(element);
                if (carousel) {
                    carousel.pause();
                    carousel.dispose();
                }
            });
        if (Array.isArray(window.pJSDom)) {
            window.pJSDom.forEach(function (particles) {
                if (particles && particles.pJS)
                    particles.pJS.fn.vendors.destroypJS();
            });
            window.pJSDom = [];
        }
    });
}

/************************************************ MAIN **********************************************************************/

PageLoader_Init();
SetActiveNavbarItems();
InitializeNestedDropdowns();
InitializeSectionSeparatorShapes();
InitializeTypedText();
InitializeAnimateOnScroll();
InitializeGalleries();
InitializeBigPictures();
StopMovingHeaders();

// The same for every later page that site navigation shows in this document. The loading overlay belongs to the first load only.
LocalNotion.onNavigated(function () {
    SetActiveNavbarItems();
    InitializeNestedDropdowns();
    InitializeSectionSeparatorShapes();
    InitializeTypedText();
    RefreshAnimateOnScroll();
    InitializeGalleries();
    InitializeBigPictures();
    StartCarousels();
    StopMovingHeaders();
});