/* Enterprise Index standard - loaded once in _LayoutMain after DataTables.
   1. Sets the project-wide DataTables defaults (page size, labels, placeholders).
      Any option a page passes itself still wins; nothing is removed from a page.
   2. Tags every list page ".ei-page" so css/enterprise-index.css normalises it.
   3. Pages that use their own #searchInput with a "searching:false" table get that
      box bound to the DataTable, so search covers ALL pages of the table, not only
      the rows currently displayed.
   Everything is wrapped so a problem here can never break a page's own script. */
(function ($) {
    'use strict';
    if (!$ || !$.fn || !$.fn.dataTable) return;

    try {
        $.extend(true, $.fn.dataTable.defaults, {
            pageLength: 10,
            lengthMenu: [[10, 25, 50, 100], [10, 25, 50, 100]],
            autoWidth: false,
            language: {
                search: '',
                searchPlaceholder: 'Search...',
                lengthMenu: 'Show _MENU_',
                info: 'Showing _START_-_END_ of _TOTAL_',
                infoEmpty: 'No records',
                infoFiltered: '(filtered from _MAX_)',
                emptyTable: 'No records found',
                zeroRecords: 'No matching records found',
                paginate: { first: 'First', last: 'Last', next: 'Next', previous: 'Prev' }
            }
        });
    } catch (e) { if (window.console) console.warn('EI defaults', e); }

    function tag(el) {
        var host = $(el).closest('.panel, .cmp-page, .ei-card, .ent-list-card');
        if (host.length) host.addClass('ei-page');
    }

    // Row-action normaliser: every module's row actions end up in ONE standard "three dots" menu
    // (View, Edit, module extras, Delete last). The ORIGINAL link / button / form elements are moved
    // into the menu - href, onclick, data-* attributes, SweetAlert confirmations and POST forms are
    // untouched, so every existing action keeps working exactly as before.
    function trim(s) { return String(s == null ? '' : s).replace(/^\s+|\s+$/g, ''); }
    var RANK = { view: 1, edit: 2, other: 5, danger: 9 };
    function iconKind(el) {
        var i = el.querySelector('i');
        var c = i ? i.className : '';
        if (/icon-(trash|cross2|bin|x)\b|bi-trash|bi-x/.test(c)) return 'danger';
        if (/icon-(pencil|pencil7|pencil5)|bi-pencil/.test(c)) return 'edit';
        if (/icon-(eye|eye8|file-text2|file-eye)|bi-eye/.test(c)) return 'view';
        return 'other';
    }
    function labelFor(el, kind) {
        var $el = $(el);
        var txt = trim($el.clone().children('i').remove().end().text());
        if (txt) return txt;
        var t = $el.attr('title') || $el.attr('data-original-title') || $el.attr('aria-label') || '';
        if (t) return t;
        return { view: 'View', edit: 'Edit', danger: 'Delete', other: 'Action' }[kind];
    }
    function isActionsCol(table, td) {
        var th = $(table).find('thead th').eq(td.cellIndex);
        return /action|operation/i.test(th.text());
    }
    function buildMenu(cell) {
        var units = [];
        cell.find('form').each(function () {
            var btn = $(this).find('button, input[type=submit]').first();
            if (!btn.length) return;
            units.push({ node: this, probe: btn[0] });
        });
        cell.find('a, button').each(function () {
            if ($(this).closest('form').length || $(this).is('[data-toggle="dropdown"]')) return;
            units.push({ node: this, probe: this });
        });
        if (!units.length) return null;

        units.forEach(function (u) {
            var kind = iconKind(u.probe);
            var label = labelFor(u.probe, kind);
            if (kind === 'other' && /delete|remove|cancel|reject|revoke|deactivate/i.test(label)) kind = /delete|remove/i.test(label) ? 'danger' : 'other';
            u.kind = kind; u.label = label;
            u.hidden = $(u.node).css('display') === 'none';
            u.icon = $(u.probe).find('i').first().attr('class') || '';
        });
        // stable order: View, Edit, others (original order), Delete last
        units = units.map(function (u, i) { u.i = i; return u; })
            .sort(function (a, b) { return (RANK[a.kind] - RANK[b.kind]) || (a.i - b.i); });

        var wrap = $('<div class="dropdown ei-menu ei-rowactions"></div>');
        wrap.append('<button type="button" class="btn btn-default btn-icon ei-dots" data-toggle="dropdown" aria-haspopup="true" aria-expanded="false" aria-label="Row actions">&#8942;</button>');
        var ul = $('<ul class="dropdown-menu dropdown-menu-right"></ul>').appendTo(wrap);
        var dangerSeen = false;
        units.forEach(function (u) {
            if (u.kind === 'danger' && !dangerSeen && ul.children().length) { ul.append('<li class="divider"></li>'); }
            if (u.kind === 'danger') dangerSeen = true;
            var li = $('<li class="ei-mi"></li>');
            if (u.hidden) li.css('display', 'none');
            var $n = $(u.node);
            // move the original element; icon-only ones get a text label next to the icon
            $n.removeAttr('data-popup').removeAttr('data-original-title').removeAttr('title').addClass('ei-mi-item');
            if (u.kind === 'danger') li.addClass('ei-mi-danger');
            var target = $n.is('form') ? $n.find('button, input[type=submit]').first() : $n;
            if (target.is('button, a') && trim(target.clone().children('i').remove().end().text()) === '') {
                target.append('<span class="ei-mi-text"></span>').find('.ei-mi-text').text(u.label);
            }
            li.append($n).appendTo(ul);
        });
        return wrap;
    }
    function normaliseActions(rowNodes, table) {
        $(rowNodes).each(function () {
            var cell = $(this).children('td').last();
            if (!cell.length || cell.data('eiActions')) return;
            // only a real "Actions" column (header says so), or a cell made purely of View/Edit/Delete icons
            var byHeader = table && isActionsCol(table, cell[0]);
            var iconOnly = cell.find('a, button').length > 0 && cell.find('a, button').toArray().every(function (e) {
                return trim($(e).text()) === '' && $(e).find('i').length === 1 && iconKind(e) !== 'other';
            });
            if (!byHeader && !iconOnly) return;
            cell.data('eiActions', true);
            if (cell.find('.ei-rowactions').length) return;     // already built by _IndexRowActions
            var menu = buildMenu(cell);
            if (!menu) return;
            cell.empty().addClass('text-center').append(menu);
        });
    }

    // The row menu is shown in a floating layer on <body> (position:fixed next to its button), so it is never
    // clipped by the table / card / scroll area, and it flips above the button when there is no room below.
    function floatMenu($m) {
        var $menu = $m.children('.dropdown-menu');
        if (!$menu.length) return;
        var r = $m.find('.ei-dots')[0].getBoundingClientRect();
        var $wrap = $('<div class="ei-menu ei-float"></div>').appendTo(document.body);
        $m.data('eiMenu', $menu).data('eiWrap', $wrap);
        $menu.appendTo($wrap).css({ display: 'block', position: 'fixed', margin: 0, right: 'auto', bottom: 'auto', zIndex: 2000 });
        var h = $menu.outerHeight(), w = $menu.outerWidth(), vh = window.innerHeight, vw = window.innerWidth, top;
        if (vh - r.bottom >= h + 8) top = r.bottom + 4;
        else if (r.top >= h + 8) top = r.top - h - 4;
        else top = Math.max(8, vh - h - 8);
        $menu.css({ top: top, left: Math.max(8, Math.min(r.right - w, vw - w - 8)) });
    }
    function restoreMenu($m) {
        var $menu = $m.data('eiMenu'), $wrap = $m.data('eiWrap');
        if (!$menu) return;
        $menu.removeAttr('style').appendTo($m);
        if ($wrap) $wrap.remove();
        $m.removeData('eiMenu').removeData('eiWrap');
    }
    $(document).on('shown.bs.dropdown', '.ei-menu:not(.ei-float)', function () { floatMenu($(this)); });
    $(document).on('hidden.bs.dropdown', '.ei-menu:not(.ei-float)', function () { restoreMenu($(this)); });
    function closeFloating(e) {
        if (e && e.target && $(e.target).closest('.ei-float').length) return;
        $('.ei-menu.open:not(.ei-float)').each(function () { $(this).removeClass('open'); restoreMenu($(this)); });
    }
    window.addEventListener('scroll', closeFloating, true);
    window.addEventListener('resize', function () { closeFloating(); });

    $(document).on('init.dt', function (e, settings) {
        try {
            var api = new $.fn.dataTable.Api(settings);
            var tbl = $(api.table().node());
            tag(tbl);
            normaliseActions(api.rows().nodes(), tbl[0]);
            // the Actions column is never sortable
            tbl.find('thead th').each(function (i) {
                if (/action|operation/i.test($(this).text()) && settings.aoColumns[i]) {
                    settings.aoColumns[i].bSortable = false;
                    $(this).removeClass('sorting sorting_asc sorting_desc').addClass('sorting_disabled');
                }
            });

            // external search box -> real DataTables search (spans all pages)
            var ext = $('#searchInput');
            if (ext.length && !settings.oFeatures.bFilter && !ext.data('eiBound')) {
                settings.oFeatures.bFilter = true;          // enable filtering without rendering the built-in box
                ext.data('eiBound', true).on('input.ei', function () { api.search(this.value).draw(); });
                tbl.closest('.panel, .ei-card').addClass('ei-ext-search');
            }
        } catch (err) { if (window.console) console.warn('EI init', err); }
    });

    // rows (re)created later - ajax reloads, JS-rendered tables - get the same menu on every redraw
    $(document).on('draw.dt', function (e, settings) {
        try {
            var api = new $.fn.dataTable.Api(settings);
            normaliseActions(api.rows({ page: 'current' }).nodes(), api.table().node());
        } catch (err) { if (window.console) console.warn('EI draw', err); }
    });

    // tables that are rendered but never initialised as DataTables still get the look
    $(function () {
        $('table.datatable-basic').each(function () {
            tag(this);
            if (!$.fn.dataTable.isDataTable(this)) normaliseActions($(this).find('tbody tr'), this);
        });
    });
})(window.jQuery);
