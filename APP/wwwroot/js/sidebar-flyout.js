/* ==========================================================================
   Collapsed-sidebar tooltips + nested flyout menus.

   Works on the menu markup the layout already renders (already filtered by
   the user's role/permissions on the server): this script only READS that
   DOM, so it can never show an entry the user isn't allowed to see. Panels
   are built from the DOM and appended to <body> (position: fixed), so no
   ancestor's overflow can clip them. Active only on desktop/tablet widths
   while body.sidebar-xs is set; the expanded accordion and the mobile
   off-canvas drawer are left to the theme.
   ========================================================================== */
(function () {
    'use strict';

    var DESKTOP = window.matchMedia('(min-width: 769px)');
    var body = document.body;
    var nav = document.querySelector('.sidebar-main .navigation-main');
    if (!nav) return;

    var CLOSE_DELAY = 180;
    var closeTimer = null;
    var tipEl = null;
    var panels = [];            // open flyouts, index = depth
    var openedAt = 0;
    var rootLi = null;          // top-level <li> whose flyout is open

    function collapsed() { return body.classList.contains('sidebar-xs') && DESKTOP.matches; }

    // ---------- helpers ----------
    function topLi(el) {
        var li = el && el.closest ? el.closest('.navigation-main > li') : null;
        return li && li.parentNode === nav && !li.classList.contains('navigation-header') ? li : null;
    }
    function subList(li) { return li ? li.querySelector(':scope > ul') : null; }
    function labelOf(li) {
        var a = li.querySelector(':scope > a');
        if (!a) return '';
        return (a.getAttribute('data-label') || a.textContent || '').replace(/\s+/g, ' ').trim();
    }
    function iconClassOf(a) {
        var i = a.querySelector(':scope > i:not(.favorite-star)');
        return i ? i.className : 'bi bi-dot';
    }

    // ---------- accessibility labels (top level) ----------
    Array.prototype.forEach.call(nav.children, function (li) {
        if (li.classList.contains('navigation-header')) return;
        var a = li.querySelector(':scope > a');
        if (!a) return;
        a.setAttribute('aria-label', labelOf(li));
    });

    // ---------- tooltip ----------
    function ensureTip() {
        if (tipEl) return tipEl;
        tipEl = document.createElement('div');
        tipEl.className = 'hx-tooltip';
        tipEl.setAttribute('role', 'tooltip');
        document.body.appendChild(tipEl);
        return tipEl;
    }
    function showTip(li) {
        if (!collapsed()) return;
        var a = li.querySelector(':scope > a');
        if (!a) return;
        var tip = ensureTip();
        tip.textContent = labelOf(li);
        tip.classList.add('show');
        var r = a.getBoundingClientRect();
        var t = tip.getBoundingClientRect();
        var top = r.top + (r.height - t.height) / 2;
        top = Math.max(8, Math.min(top, window.innerHeight - t.height - 8));
        tip.style.left = Math.round(r.right + 12) + 'px';
        tip.style.top = Math.round(top) + 'px';
    }
    function hideTip() { if (tipEl) tipEl.classList.remove('show'); }

    // ---------- flyouts ----------
    function cancelClose() { if (closeTimer) { clearTimeout(closeTimer); closeTimer = null; } }
    function scheduleClose() {
        cancelClose();
        closeTimer = setTimeout(closeAll, CLOSE_DELAY);
    }
    function closeFrom(depth) {
        var removed = panels.length > depth;
        while (panels.length > depth) {
            var p = panels.pop();
            if (p.anchor) { p.anchor.classList.remove('hx-open'); p.anchor.setAttribute('aria-expanded', 'false'); }
            if (p.el.parentNode) p.el.parentNode.removeChild(p.el);
        }
        if (removed && panels.length === 0 && rootLi) {
            var a = rootLi.querySelector(':scope > a');
            if (a) a.setAttribute('aria-expanded', 'false');
            rootLi = null;
        }
    }
    function closeAll() { cancelClose(); closeFrom(0); }

    function buildPanel(ul, title, depth, titleIcon) {
        var el = document.createElement('div');
        el.className = 'hx-flyout';
        el.setAttribute('role', 'menu');
        el.setAttribute('data-depth', String(depth));

        if (title) {
            // Header row like the reference: parent icon, name, chevron.
            var h = document.createElement('div');
            h.className = 'hx-title';
            if (titleIcon) {
                var hi = document.createElement('span');
                hi.className = 'hx-title-icon';
                var hii = document.createElement('i');
                hii.className = titleIcon;
                hi.appendChild(hii);
                h.appendChild(hi);
            }
            var ht = document.createElement('span');
            ht.className = 'hx-title-text';
            ht.textContent = title;
            h.appendChild(ht);
            var hc = document.createElement('i');
            hc.className = 'bi bi-chevron-right hx-arrow';
            h.appendChild(hc);
            el.appendChild(h);
        }

        Array.prototype.forEach.call(ul.children, function (li) {
            var src = li.querySelector(':scope > a');
            if (!src) return;
            var sub = subList(li);
            var a = document.createElement('a');
            a.setAttribute('role', 'menuitem');
            a.setAttribute('tabindex', '-1');
            a.href = sub ? '#' : (src.getAttribute('href') || '#');

            var ic = document.createElement('i');
            ic.className = iconClassOf(src);
            a.appendChild(ic);

            var tx = document.createElement('span');
            tx.className = 'hx-text';
            tx.textContent = (src.getAttribute('data-label') || src.textContent || '').replace(/\s+/g, ' ').trim();
            a.appendChild(tx);

            if (li.classList.contains('active')) a.classList.add(sub ? 'hx-trail' : 'hx-active');

            if (sub) {
                a.setAttribute('aria-haspopup', 'true');
                a.setAttribute('aria-expanded', 'false');
                var ar = document.createElement('i');
                ar.className = 'bi bi-chevron-right hx-arrow';
                a.appendChild(ar);
                a._sub = sub;
                a._title = tx.textContent;
            }
            el.appendChild(a);
        });
        return el;
    }

    function place(el, anchorRect, toSide) {
        // Measure off-screen first, then clamp into the viewport.
        el.style.left = '0px'; el.style.top = '0px'; el.style.visibility = 'hidden';
        var w = el.offsetWidth, h = el.offsetHeight;
        var vw = window.innerWidth, vh = window.innerHeight;

        var left = anchorRect.right + (toSide ? 6 : 10);
        if (left + w > vw - 8) left = Math.max(8, anchorRect.left - w - 6);   // flip to the left

        var top = anchorRect.top - (toSide ? 6 : 0);
        if (top + h > vh - 8) top = vh - h - 8;                                // slide up
        if (top < 8) top = 8;

        el.style.left = Math.round(left) + 'px';
        el.style.top = Math.round(top) + 'px';
        el.style.visibility = '';
    }

    function openPanel(ul, title, anchorEl, anchorRect, depth, titleIcon) {
        closeFrom(depth);
        var el = buildPanel(ul, title, depth, titleIcon);
        document.body.appendChild(el);
        place(el, anchorRect, depth > 0);
        if (anchorEl) { anchorEl.classList.add('hx-open'); anchorEl.setAttribute('aria-expanded', 'true'); }
        panels.push({ el: el, anchor: anchorEl });
        openedAt = Date.now();

        el.addEventListener('mouseenter', cancelClose);
        el.addEventListener('mouseleave', scheduleClose);
        el.addEventListener('mouseover', function (e) {
            var a = e.target.closest ? e.target.closest('a[role="menuitem"]') : null;
            if (!a || a.parentNode !== el) return;
            if (a._sub) {
                if (!a.classList.contains('hx-open')) openPanel(a._sub, null, a, a.getBoundingClientRect(), depth + 1);
            } else {
                closeFrom(depth + 1);
            }
        });
        el.addEventListener('click', function (e) {
            var a = e.target.closest ? e.target.closest('a[role="menuitem"]') : null;
            if (!a || a.parentNode !== el) return;
            if (a._sub) {
                e.preventDefault();
                if (a.classList.contains('hx-open')) closeFrom(depth + 1);
                else openPanel(a._sub, null, a, a.getBoundingClientRect(), depth + 1);
            }
            // plain links navigate normally
        });
        el.addEventListener('keydown', function (e) { panelKey(e, el, depth); });
        return el;
    }

    function openRoot(li, focusFirst) {
        var ul = subList(li);
        if (!ul) return;
        hideTip();
        cancelClose();
        var a = li.querySelector(':scope > a');
        if (rootLi === li && panels.length) return;
        closeFrom(0);
        rootLi = li;
        var panel = openPanel(ul, labelOf(li), a, a.getBoundingClientRect(), 0, iconClassOf(a));
        if (focusFirst) { var first = panel.querySelector('a[role="menuitem"]'); if (first) first.focus(); }
    }

    // ---------- keyboard inside panels ----------
    function panelKey(e, el, depth) {
        var items = Array.prototype.slice.call(el.querySelectorAll(':scope > a[role="menuitem"]'));
        var i = items.indexOf(document.activeElement);

        if (e.key === 'ArrowDown') { e.preventDefault(); (items[(i + 1) % items.length] || items[0]).focus(); }
        else if (e.key === 'ArrowUp') { e.preventDefault(); (items[(i - 1 + items.length) % items.length] || items[0]).focus(); }
        else if (e.key === 'ArrowRight') {
            var cur = items[i];
            if (cur && cur._sub) {
                e.preventDefault();
                var p = openPanel(cur._sub, null, cur, cur.getBoundingClientRect(), depth + 1);
                var f = p.querySelector('a[role="menuitem"]'); if (f) f.focus();
            }
        }
        else if (e.key === 'ArrowLeft') {
            e.preventDefault();
            var anchor = panels[depth] && panels[depth].anchor;
            closeFrom(depth);
            if (anchor) anchor.focus();
        }
    }

    // ---------- events on the rail ----------
    nav.addEventListener('mouseover', function (e) {
        if (!collapsed()) return;
        var li = topLi(e.target);
        if (!li) return;
        cancelClose();
        if (subList(li)) { openRoot(li, false); }
        else { closeFrom(0); showTip(li); }
    });
    nav.addEventListener('mouseleave', function () {
        hideTip();
        if (panels.length) scheduleClose();
    });
    nav.addEventListener('focusin', function (e) {
        if (!collapsed()) return;
        var li = topLi(e.target);
        if (!li) return;
        if (subList(li)) { closeFrom(0); showTip(li); }   // flyout opens on Enter/Space/ArrowRight
        else { closeFrom(0); showTip(li); }
    });
    nav.addEventListener('focusout', hideTip);

    nav.addEventListener('keydown', function (e) {
        if (!collapsed()) return;
        var li = topLi(e.target);
        if (!li || !subList(li)) return;
        if (e.key === 'Enter' || e.key === ' ' || e.key === 'ArrowRight') {
            e.preventDefault();
            closeFrom(0);
            openRoot(li, true);
        } else if (e.key === 'Escape') { closeAll(); }
    });

    // Capture phase: runs before the theme's own click handler (which would
    // otherwise toggle the hidden inline submenu). Parent items open the
    // flyout instead of expanding; leaf links navigate as normal.
    nav.addEventListener('click', function (e) {
        if (!collapsed()) return;
        var li = topLi(e.target);
        if (!li || !subList(li)) return;
        var a = li.querySelector(':scope > a');
        if (!a || !a.contains(e.target)) return;

        e.preventDefault();
        e.stopImmediatePropagation();

        if (rootLi === li && panels.length && Date.now() - openedAt > 450) closeAll();
        else openRoot(li, false);
    }, true);

    // ---------- global closing rules ----------
    document.addEventListener('mousedown', function (e) {
        if (!panels.length) return;
        if (e.target.closest && (e.target.closest('.hx-flyout') || e.target.closest('.sidebar-main'))) return;
        closeAll();
    });
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && panels.length) {
            var anchor = rootLi && rootLi.querySelector(':scope > a');
            closeAll();
            if (anchor) anchor.focus();
        }
    });
    window.addEventListener('resize', function () { closeAll(); hideTip(); });
    var sc = document.querySelector('.sidebar-main .hx-sidebar-scroll') || document.querySelector('.sidebar-main .sidebar-content');
    if (sc) sc.addEventListener('scroll', function () { closeAll(); hideTip(); }, { passive: true });

    // Collapse / expand / breakpoint change: drop any open panel so state
    // never leaks between modes (the expanded accordion state is untouched).
    new MutationObserver(function () { closeAll(); hideTip(); })
        .observe(body, { attributes: true, attributeFilter: ['class'] });
    if (DESKTOP.addEventListener) DESKTOP.addEventListener('change', function () { closeAll(); hideTip(); });
})();
