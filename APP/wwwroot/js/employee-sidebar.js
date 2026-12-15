/* Employee Self-Service sidebar behaviour: lucide icons, submenu expand/collapse, pending-count badges. */
(function () {
    'use strict';
    var side = document.querySelector('.ed-side');
    if (!side) return;

    function icons() { if (window.lucide && window.lucide.createIcons) { try { window.lucide.createIcons(); } catch (e) { } } }
    icons();
    document.addEventListener('DOMContentLoaded', icons);

    // keep the sticky sidebar exactly below the top navbar
    function fitNav() {
        var nb = document.querySelector('.navbar-employee, .navbar-fixed-top, .navbar');
        if (nb) document.documentElement.style.setProperty('--ed-nav-h', nb.offsetHeight + 'px');
    }
    // header brand block takes the sidebar's width (so the navy column looks continuous)
    function fitSide() {
        if (document.body.classList.contains('ed-side-hidden') || side.offsetWidth < 100) return;
        document.documentElement.style.setProperty('--ed-side-w', side.offsetWidth + 'px');
    }
    fitNav(); fitSide();
    window.addEventListener('resize', function () { fitNav(); fitSide(); });
    window.addEventListener('load', function () { fitNav(); fitSide(); });

    // header menu button: collapse/expand the sidebar on desktop (phones use the theme's off-canvas toggle)
    try { if (localStorage.getItem('ess-side-hidden') === '1' && window.innerWidth >= 769) document.body.classList.add('ed-side-hidden'); } catch (e) { }
    var burger = document.getElementById('edBurger');
    if (burger) burger.addEventListener('click', function () {
        if (window.innerWidth < 769) return;
        var hidden = document.body.classList.toggle('ed-side-hidden');
        try { localStorage.setItem('ess-side-hidden', hidden ? '1' : '0'); } catch (e) { }
    });

    // global search (Ctrl+K): jumps to any menu page
    var box = document.getElementById('ed-search'), list = document.getElementById('ed-search-res');
    if (box && list) {
        var index = null;
        var esc = function (s) { return String(s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); };
        var build = function () {
            var seen = {}, out = [];
            side.querySelectorAll('a[href]').forEach(function (a) {
                var h = a.getAttribute('href'), t = (a.querySelector('.ed-label') || a).textContent.replace(/\s+/g, ' ').trim();
                if (!h || h === '#' || !t || seen[h]) return;
                var g = a.closest('.ed-sub') && a.closest('.has-sub').querySelector('.ed-label');
                seen[h] = 1; out.push({ t: g ? g.textContent.trim() + ' \u203A ' + t : t, h: h });
            });
            return out;
        };
        var show = function (q) {
            q = q.trim().toLowerCase(); index = index || build();
            if (!q) { list.hidden = true; return; }
            var m = index.filter(function (x) { return x.t.toLowerCase().indexOf(q) >= 0; }).slice(0, 8);
            list.innerHTML = m.length ? m.map(function (x) { return '<a href="' + esc(x.h) + '"><i data-lucide="corner-down-right"></i>' + esc(x.t) + '</a>'; }).join('') : '<span class="none">No matching page</span>';
            list.hidden = false; icons();
        };
        box.addEventListener('input', function () { show(box.value); });
        box.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') { list.hidden = true; box.blur(); }
            if (e.key === 'Enter') { var a = list.querySelector('a'); if (a) window.location.href = a.getAttribute('href'); }
        });
        document.addEventListener('keydown', function (e) { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); box.focus(); box.select(); } });
        document.addEventListener('click', function (e) { if (!e.target.closest('.ed-hsearch')) list.hidden = true; });
    }

    // submenus (accordion: opening one closes the others, except a group that holds the current page)
    side.addEventListener('click', function (e) {
        var soon = e.target.closest('[data-soon]');
        if (soon) {
            e.preventDefault();
            var name = soon.getAttribute('data-soon');
            if (window.swal) window.swal(name, 'This section will be available soon.', 'info'); else alert(name + ' will be available soon.');
            return;
        }
        var t = e.target.closest('.ed-toggle');
        if (!t) return;
        e.preventDefault();
        var li = t.parentElement, open = !li.classList.contains('is-open');
        side.querySelectorAll('.ed-item.has-sub.is-open').forEach(function (o) {
            if (o !== li && !o.classList.contains('has-current')) { o.classList.remove('is-open'); o.querySelector('.ed-toggle').setAttribute('aria-expanded', 'false'); }
        });
        li.classList.toggle('is-open', open);
        t.setAttribute('aria-expanded', String(open));
    });

    // badges: real pending counts (cached for a minute per browser tab to avoid a request on every page)
    var script = document.querySelector('script[data-badges]');
    var url = script && script.getAttribute('data-badges');
    function paint(d) {
        side.querySelectorAll('[data-badge]').forEach(function (b) {
            var n = Number(d[b.getAttribute('data-badge')] || 0);
            b.textContent = n > 99 ? '99+' : String(n);
            b.hidden = n <= 0;
        });
    }
    if (!url) return;
    var KEY = 'ess-nav-badges', cached = null;
    try { cached = JSON.parse(sessionStorage.getItem(KEY) || 'null'); } catch (e) { }
    if (cached && Date.now() - cached.t < 60000) { paint(cached.d); return; }
    fetch(url, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
        .then(function (r) { return r.ok ? r.json() : null; })
        .then(function (d) {
            if (!d) return;
            paint(d);
            try { sessionStorage.setItem(KEY, JSON.stringify({ t: Date.now(), d: d })); } catch (e) { }
        })
        .catch(function () { /* badges are optional */ });
})();
