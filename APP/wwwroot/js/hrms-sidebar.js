/* PROSAEC Total HRMS - smart sidebar navigation.
   Accordion (one group open), Ctrl+K command palette, Favorites ordering, Recently visited,
   active-item scroll-into-view. Reads window.hrmsNav, written by _LayoutMain.cshtml from the same
   role/permission-filtered menu the sidebar renders, so it can never reveal a page the user may not see.
   Favorites membership is stored in the database (existing AppFeatures favorites API); their ORDER and the
   recently-visited list are per-user browser preferences (localStorage, keyed by user id). */
(function () {
    'use strict';
    var cfg = window.hrmsNav || {};
    var index = cfg.index || [];
    var uid = cfg.userId || 'anon';
    var K_RECENT = 'hrms.nav.recent.' + uid;
    var K_FAVORDER = 'hrms.nav.favorder.' + uid;
    var MAX_RECENT = 8;
    var desktop = window.matchMedia('(min-width: 769px)');

    function load(k) { try { var v = JSON.parse(localStorage.getItem(k) || '[]'); return Array.isArray(v) ? v : []; } catch (e) { return []; } }
    function save(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch (e) { /* storage unavailable */ } }
    function collapsed() { return document.body.classList.contains('sidebar-xs') && desktop.matches; }
    function el(tag, cls, text) { var e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }

    /* ---------- accordion: only one group open per level ---------- */
    if (window.jQuery) {
        window.jQuery(document).on('click', '.navigation-main li.has-children > a', function () {
            if (collapsed()) return;                       // collapsed rail uses flyouts (sidebar-flyout.js)
            var $li = window.jQuery(this).parent('li');
            // the theme toggles the clicked group first; here we only close its open siblings
            $li.siblings('li.has-children.active').removeClass('active').children('ul').slideUp(200)
                .end().children('a').attr('aria-expanded', 'false');
            setTimeout(function () { $li.children('a').attr('aria-expanded', $li.hasClass('active') ? 'true' : 'false'); }, 0);
        });
    }

    /* keep the active page visible inside the scrolling menu */
    function revealActive() {
        var sc = document.querySelector('.hx-sidebar-scroll');
        var a = document.querySelector('.hx-sidebar-scroll li.active:not(.has-children) > a, .hx-sidebar-scroll li.is-current > a');
        if (!sc || !a) return;
        var s = sc.getBoundingClientRect(), r = a.getBoundingClientRect();
        if (r.top < s.top + 8 || r.bottom > s.bottom - 8) sc.scrollTop += (r.top - s.top) - (s.height / 2 - r.height / 2);
    }

    /* ---------- recently visited ---------- */
    function recordVisit() {
        var c = cfg.current;
        if (!c || !c.url) return;
        var list = load(K_RECENT).filter(function (x) { return x && x.id !== c.id; });
        list.unshift({ id: c.id, name: c.name, url: c.url, icon: c.icon, path: c.path });
        save(K_RECENT, list.slice(0, MAX_RECENT));
    }
    function renderRecent() {
        var ul = document.getElementById('hxRecentList');
        if (!ul) return;
        var list = load(K_RECENT);
        ul.textContent = '';
        if (!list.length) { var e = el('li', 'nav-empty'); e.appendChild(el('span', null, 'Pages you open will appear here.')); ul.appendChild(e); return; }
        list.forEach(function (m) {
            var li = el('li', 'nav-level-1' + (cfg.current && cfg.current.id === m.id ? ' is-current' : ''));
            var a = el('a'); a.href = m.url; a.setAttribute('data-label', m.name); a.title = m.path || m.name;
            a.appendChild(el('i', m.icon || 'bi bi-dot'));
            a.appendChild(el('span', 'nav-label', m.name));
            li.appendChild(a); ul.appendChild(li);
        });
    }

    /* ---------- favorites: order + drag / Alt+Arrow reordering ---------- */
    function favList() { return document.getElementById('hxFavList'); }
    function favItems() { var ul = favList(); return ul ? Array.prototype.slice.call(ul.querySelectorAll(':scope > li[data-fav-id]')) : []; }
    function applyFavOrder() {
        var ul = favList(); if (!ul) return;
        var order = load(K_FAVORDER), items = favItems();
        items.sort(function (a, b) {
            var ia = order.indexOf(a.getAttribute('data-fav-id')), ib = order.indexOf(b.getAttribute('data-fav-id'));
            return (ia < 0 ? 9999 : ia) - (ib < 0 ? 9999 : ib);
        });
        items.forEach(function (li) { ul.appendChild(li); });
    }
    function saveFavOrder() { save(K_FAVORDER, favItems().map(function (li) { return li.getAttribute('data-fav-id'); })); }

    (function initFavDrag() {
        var ul = favList(); if (!ul) return;
        var dragged = null;
        ul.addEventListener('mousedown', function (e) {
            var h = e.target.closest && e.target.closest('.fav-handle');
            if (h) h.closest('li').setAttribute('draggable', 'true');
        });
        ul.addEventListener('dragstart', function (e) {
            var li = e.target.closest && e.target.closest('li[data-fav-id]'); if (!li) return;
            dragged = li; li.classList.add('hx-dragging');
            try { e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', li.getAttribute('data-fav-id')); } catch (x) { }
        });
        ul.addEventListener('dragover', function (e) {
            if (!dragged) return;
            var li = e.target.closest && e.target.closest('li[data-fav-id]'); if (!li || li === dragged) return;
            e.preventDefault();
            var r = li.getBoundingClientRect(), after = e.clientY > r.top + r.height / 2;
            favItems().forEach(function (x) { x.classList.remove('hx-drop-before', 'hx-drop-after'); });
            li.classList.add(after ? 'hx-drop-after' : 'hx-drop-before');
        });
        ul.addEventListener('drop', function (e) {
            if (!dragged) return;
            var li = e.target.closest && e.target.closest('li[data-fav-id]'); if (!li || li === dragged) return;
            e.preventDefault();
            if (li.classList.contains('hx-drop-after')) ul.insertBefore(dragged, li.nextSibling); else ul.insertBefore(dragged, li);
            saveFavOrder();
        });
        ul.addEventListener('dragend', function () {
            if (dragged) { dragged.classList.remove('hx-dragging'); dragged.removeAttribute('draggable'); }
            favItems().forEach(function (x) { x.classList.remove('hx-drop-before', 'hx-drop-after'); });
            dragged = null;
        });
        // keyboard: focus a favorite and press Alt+ArrowUp / Alt+ArrowDown
        ul.addEventListener('keydown', function (e) {
            if (!e.altKey || (e.key !== 'ArrowUp' && e.key !== 'ArrowDown')) return;
            var li = e.target.closest && e.target.closest('li[data-fav-id]'); if (!li) return;
            e.preventDefault();
            if (e.key === 'ArrowUp' && li.previousElementSibling && li.previousElementSibling.hasAttribute('data-fav-id')) ul.insertBefore(li, li.previousElementSibling);
            if (e.key === 'ArrowDown' && li.nextElementSibling) ul.insertBefore(li.nextElementSibling, li);
            saveFavOrder(); var a = li.querySelector('a'); if (a) a.focus();
        });
        // a handle must not navigate
        ul.addEventListener('click', function (e) { if (e.target.closest && e.target.closest('.fav-handle')) e.preventDefault(); });
    })();

    /* ---------- Ctrl+K command palette ---------- */
    var pal = document.getElementById('hxPalette');
    var input = document.getElementById('hxPaletteInput');
    var listEl = document.getElementById('hxPaletteList');
    var shown = [], sel = 0, lastFocus = null;

    function norm(s) { return (s || '').toLowerCase(); }
    function hay(m) { return norm(m.name + ' ' + (m.path || []).join(' ') + ' ' + (m.section || '') + ' ' + (m.kw || '')); }
    function search(q) {
        var toks = norm(q).split(/\s+/).filter(Boolean);
        if (!toks.length) return [];
        var out = [];
        index.forEach(function (m) {
            var h = hay(m), ok = toks.every(function (t) { return h.indexOf(t) >= 0; });
            if (!ok) return;
            var n = norm(m.name), score = 0;
            toks.forEach(function (t) { score += n === t ? 50 : n.indexOf(t) === 0 ? 30 : n.indexOf(t) > 0 ? 18 : 6; });
            out.push({ m: m, s: score });
        });
        out.sort(function (a, b) { return b.s - a.s || a.m.name.localeCompare(b.m.name); });
        return out.slice(0, 30).map(function (x) { return x.m; });
    }
    function pathText(m) { var p = (m.path || []).slice(); return p.length ? p.join(' \u203A ') : (m.section || ''); }

    function row(m) {
        var li = el('li'); li.setAttribute('role', 'option');
        var a = el('a'); a.href = m.url;
        a.appendChild(el('i', m.icon || 'bi bi-dot'));
        var main = el('span', 'hx-pl-main'); main.appendChild(el('b', null, m.name));
        var pt = pathText(m); if (pt) main.appendChild(el('small', null, pt));
        a.appendChild(main); a.appendChild(el('i', 'bi bi-arrow-return-left hx-enter'));
        li.appendChild(a); return li;
    }
    function byId(id) { for (var i = 0; i < index.length; i++) if (index[i].id === id) return index[i]; return null; }

    function render() {
        var q = input.value.trim();
        listEl.textContent = ''; shown = [];
        function section(title, items) {
            if (!items.length) return;
            listEl.appendChild(el('li', 'hx-pl-head', title)).setAttribute('role', 'presentation');
            items.forEach(function (m) { var li = row(m); li._m = m; shown.push(li); listEl.appendChild(li); });
        }
        if (q) {
            var res = search(q);
            if (!res.length) { listEl.appendChild(el('li', 'hx-pl-empty', 'No menu matches \u201C' + q + '\u201D')); }
            else section('Results', res);
        } else {
            var rec = load(K_RECENT).map(function (r) { return byId(r.id); }).filter(Boolean).slice(0, 5);
            var fav = load(K_FAVORDER).map(byId).filter(Boolean).slice(0, 5);
            section('Recently visited', rec); section('Favorites', fav);
            if (!rec.length && !fav.length) section('Quick links', index.slice(0, 8));
        }
        sel = 0; mark();
    }
    function mark() {
        shown.forEach(function (li, i) { li.classList.toggle('sel', i === sel); li.setAttribute('aria-selected', i === sel ? 'true' : 'false'); });
        if (shown[sel]) shown[sel].scrollIntoView({ block: 'nearest' });
    }
    function openPalette() {
        if (!pal) return;
        lastFocus = document.activeElement; pal.classList.add('open'); pal.setAttribute('aria-hidden', 'false');
        input.value = ''; render(); setTimeout(function () { input.focus(); }, 0);
    }
    function closePalette() {
        if (!pal || !pal.classList.contains('open')) return;
        pal.classList.remove('open'); pal.setAttribute('aria-hidden', 'true');
        if (lastFocus && lastFocus.focus && lastFocus.id !== 'menuSearchInput') { try { lastFocus.focus(); } catch (e) { } }
    }
    function go() { var li = shown[sel]; if (li) window.location.href = li._m.url; }

    if (pal && input && listEl) {
        input.addEventListener('input', render);
        input.addEventListener('keydown', function (e) {
            if (e.key === 'ArrowDown') { e.preventDefault(); if (shown.length) { sel = (sel + 1) % shown.length; mark(); } }
            else if (e.key === 'ArrowUp') { e.preventDefault(); if (shown.length) { sel = (sel - 1 + shown.length) % shown.length; mark(); } }
            else if (e.key === 'Enter') { e.preventDefault(); go(); }
            else if (e.key === 'Escape') { e.preventDefault(); closePalette(); }
            else if (e.key === 'Tab') { e.preventDefault(); }
        });
        listEl.addEventListener('mousemove', function (e) {
            var li = e.target.closest && e.target.closest('li[role="option"]'); var i = shown.indexOf(li);
            if (i >= 0 && i !== sel) { sel = i; mark(); }
        });
        listEl.addEventListener('click', function () { closePalette(); });
        pal.querySelector('.hx-palette-backdrop').addEventListener('click', closePalette);
    }

    document.addEventListener('keydown', function (e) {
        if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && (e.key === 'k' || e.key === 'K')) { e.preventDefault(); openPalette(); return; }
        if (e.key === '/' && !/^(input|textarea|select)$/i.test(e.target.tagName) && !e.target.isContentEditable && !(pal && pal.classList.contains('open'))) {
            e.preventDefault(); openPalette();
        }
        if (e.key === 'Escape') closePalette();
    });
    Array.prototype.forEach.call(document.querySelectorAll('[data-hx-palette]'), function (t) {
        t.addEventListener('click', function (e) { e.preventDefault(); openPalette(); });
        t.addEventListener('focus', function () { if (t.tagName === 'INPUT') { openPalette(); } });
    });

    /* ---------- init ---------- */
    recordVisit();
    renderRecent();
    applyFavOrder();
    revealActive();
})();
