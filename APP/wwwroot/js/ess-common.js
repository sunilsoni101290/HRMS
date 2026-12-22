/* ESS shared behaviour.
   - data-confirm on the submit button (or on the form) asks before submitting; with several submit buttons only the clicked one counts.
   - data-once on the form or on a button stops double submits (buttons disable themselves after the browser has collected the clicked button's value). */
(function () {
    document.addEventListener('submit', function (e) {
        var f = e.target;
        if (!f || f.tagName !== 'FORM') return;
        var sub = e.submitter || null;
        var ask = (sub && sub.hasAttribute('data-confirm')) ? sub
                : (f.hasAttribute('data-confirm') ? f
                : (!sub ? f.querySelector('[data-confirm]') : null));
        if (ask && !window.confirm(ask.getAttribute('data-confirm'))) { e.preventDefault(); return; }
        var btns = f.hasAttribute('data-once') ? f.querySelectorAll('button:not([type=button])') : f.querySelectorAll('button[data-once]');
        if (!btns.length) return;
        if (f.__ess_sent) { e.preventDefault(); return; }
        f.__ess_sent = true;
        setTimeout(function () { btns.forEach(function (b) { b.disabled = true; }); }, 0);
    });
})();
