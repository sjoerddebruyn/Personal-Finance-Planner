// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Ask before submitting any form marked with data-confirm (used by Delete buttons).
// The attribute can sit on the form or on the button that was pressed (e.submitter).
document.addEventListener("submit", function (e) {
    const message = (e.submitter && e.submitter.dataset.confirm) || (e.target.dataset && e.target.dataset.confirm);
    if (message && !window.confirm(message)) {
        e.preventDefault();
    }
});
