// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the MIT software license, see the accompanying file
// LICENSE or visit https://opensource.org/license/mit.
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

function ReplaceParentAlignment(span) {
    // Get the parent element (the p element)
    var parentP = span.parentElement;

    // List of alignment classes to check
    var alignmentClasses = ['text-start', 'text-center', 'text-left', 'text-end'];

    // Remove any existing alignment class on the parent
    parentP.classList.forEach(function (className) {
        if (alignmentClasses.includes(className)) {
            parentP.classList.remove(className);
        }
    });

    // Move the alignment class from span to parent p
    span.classList.forEach(function (className) {
        if (alignmentClasses.includes(className)) {
            parentP.classList.add(className);
            span.classList.remove(className);
        }
    });
}