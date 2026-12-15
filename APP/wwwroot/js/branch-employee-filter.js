/*!
 * PROSAEC Total HRMS - BranchEmployeeFilter (reusable HR/Admin filter: Branch > Department > Employee + Status).
 *
 * Markup comes from the "BranchEmployeeFilter" ViewComponent. Data is loaded lazily and server-side
 * (/BranchEmployeeFilter/Branches|Departments|Employees -> api/branch-employee-filter/*), already limited by the API
 * to the branches the signed-in user may see. Nothing is loaded for the employee list until the dropdown is opened.
 *
 * Page integration:
 *   document.addEventListener('bef:change', function (e) { var v = e.detail; });   // v = {branchIds, branchId, departmentId, employeeId, status}
 *   events (bubble from the .bef element): bef:ready | bef:change | bef:apply | bef:clear
 *   BranchEmployeeFilter.values(elementOrId) -> same object;  BranchEmployeeFilter.reset(elementOrId)
 * Rules: changing Branch clears Department + Employee; changing Department or Status clears Employee.
 */
(function (w, d) {
    'use strict';
    if (w.BranchEmployeeFilter) return;

    var instances = {};

    function pick(o, a, b) { return o == null ? undefined : (o[a] !== undefined ? o[a] : o[b]); }
    function norm(i) {
        return { id: pick(i, 'id', 'Id'), text: pick(i, 'text', 'Text'), code: pick(i, 'code', 'Code'), description: pick(i, 'description', 'Description') };
    }

    function build(root, $) {
        if (root.__bef) return root.__bef;
        var $root = $(root);
        var cfg = {
            multi: root.getAttribute('data-multi') === '1',
            required: root.getAttribute('data-required') === '1',
            defStatus: root.getAttribute('data-default-status') || 'active',
            uBranches: root.getAttribute('data-url-branches'),
            uDepartments: root.getAttribute('data-url-departments'),
            uEmployees: root.getAttribute('data-url-employees')
        };
        var $b = $root.find('.bef-branch'), $d = $root.find('.bef-department'), $s = $root.find('.bef-status'), $e = $root.find('.bef-employee');
        var quiet = 0, allowAll = false, defaultBranch = null, empHint = '';

        function branchIds() {
            if (!$b.length) return '';
            var v = $b.val(); if (!v) return '';
            return Array.isArray(v) ? v.filter(Boolean).join(',') : String(v);
        }
        function values() {
            var ids = branchIds();
            return {
                branchIds: ids, branchId: ids ? ids.split(',')[0] : '',
                departmentId: $d.length ? ($d.val() || '') : '',
                employeeId: $e.length ? ($e.val() || '') : '',
                status: $s.length ? ($s.val() || '') : ''
            };
        }
        function emit(name) {
            if (quiet) return;
            root.dispatchEvent(new CustomEvent(name, { bubbles: true, detail: values() }));
        }
        function silently(fn) { quiet++; try { fn(); } finally { quiet--; } }
        function clearSelect($x) { if ($x.length && $x.val()) silently(function () { $x.empty().append('<option></option>').val(null).trigger('change'); }); }

        function ajax(url, dataFn, mapFn) {
            return {
                url: url, dataType: 'json', delay: 250, cache: false,
                data: dataFn,
                processResults: function (r, p) {
                    empHint = (r && (r.hint || r.Hint)) || '';
                    var items = (r && (r.items || r.Items)) || [];
                    return { results: items.map(mapFn), pagination: { more: !!(r && (r.hasMore || r.HasMore)) } };
                },
                transport: function (params, success, failure) {
                    var req = $.ajax(params);
                    req.then(success); req.fail(function (x) { empHint = x && x.status === 403 ? 'You do not have access to this branch' : ''; failure(); });
                    return req;
                }
            };
        }
        var lang = function (none) {
            return {
                noResults: function () { return empHint || none; },
                searching: function () { return 'Loading...'; },
                loadingMore: function () { return 'Loading more...'; },
                errorLoading: function () { return empHint || 'Could not load results. Please try again.'; }
            };
        };
        function rowTpl(it) {
            if (it.loading) return it.text;
            var $r = $('<div class="bef-row"></div>');
            if (it.code) $r.append($('<span class="bef-code"></span>').text(it.code));
            $r.append($('<span class="bef-name"></span>').text(it.text || ''));
            if (it.description) $r.append($('<span class="bef-desc"></span>').text(it.description));
            return $r;
        }
        function selTpl(it) { return it.code && it.text ? it.code + ' - ' + it.text : (it.text || ''); }

        // ---- branch (small list, loaded once, searched locally)
        function loadBranches() {
            if (!$b.length) return $.Deferred().resolve().promise();
            return $.getJSON(cfg.uBranches).then(function (r) {
                allowAll = !!(r.allowAllBranches || r.AllowAllBranches);
                var items = (r.items || r.Items || []).map(norm);
                silently(function () {
                    $b.empty();
                    if (!cfg.multi) $b.append('<option></option>');
                    items.forEach(function (i) { $b.append($('<option></option>').val(i.id).text(i.text).attr('title', i.code || '')); });
                    $b.select2({
                        width: '100%', minimumResultsForSearch: 6, allowClear: allowAll && !cfg.required && !cfg.multi,
                        placeholder: items.length ? (allowAll ? 'All Branches' : 'Select branch') : 'No branch assigned',
                        language: { noResults: function () { return 'No branches found'; } }
                    });
                    var sel = (root.getAttribute('data-sel-branch') || '').split(',').filter(function (x) { return x && items.some(function (i) { return i.id === x; }); });
                    if (sel.length) $b.val(cfg.multi ? sel : sel[0]);
                    else if (!allowAll && items.length === 1) $b.val(items[0].id);                       // single-branch user: fixed
                    else if (cfg.required && !cfg.multi && items.length) $b.val(items[0].id);
                    else $b.val(null);
                    $b.trigger('change.select2');
                    defaultBranch = $b.val();
                    if (!allowAll && items.length <= 1) $b.prop('disabled', items.length === 1).trigger('change.select2');
                });
            }, function () { silently(function () { $b.empty().select2({ width: '100%', placeholder: 'Could not load branches' }); }); });
        }

        // ---- department / employee (server-side search, depend on the branch)
        function initDept() {
            if (!$d.length) return;
            $d.empty().append('<option></option>');
            $d.select2({
                width: '100%', allowClear: true, placeholder: $d.attr('data-placeholder') || 'All Departments', language: lang('No departments found'),
                ajax: ajax(cfg.uDepartments, function (p) { return { branchIds: branchIds(), search: p.term || '', page: p.page || 1, pageSize: 20 }; }, norm)
            });
            var sel = root.getAttribute('data-sel-department');
            if (sel) {   // resolve the saved department's label (branch-authorized server-side)
                $.getJSON(cfg.uDepartments, { departmentId: sel }).then(function (r) {
                    var it = ((r.items || r.Items || [])[0]); if (!it) return; var n = norm(it);
                    silently(function () { $d.append($('<option></option>').val(n.id).text(n.text)).val(n.id).trigger('change.select2'); });
                });
            }
        }
        function initEmp() {
            if (!$e.length) return;
            if (!$e.find('option').length) $e.append('<option></option>');
            $e.select2({
                width: '100%', allowClear: true, placeholder: $e.attr('data-placeholder') || 'Search by Name / Code...', language: lang('No employees found'),
                templateResult: rowTpl, templateSelection: selTpl,
                ajax: ajax(cfg.uEmployees, function (p) {
                    return { branchIds: branchIds(), departmentId: $d.length ? ($d.val() || '') : '', status: $s.length ? ($s.val() || '') : cfg.defStatus, search: p.term || '', page: p.page || 1, pageSize: 20 };
                }, norm)
            });
            var id = root.getAttribute('data-sel-employee');
            if (id && !$e.val()) {      // resolve a saved employee's label (still branch-authorized server-side)
                $.getJSON(cfg.uEmployees, { employeeId: id, status: 'all' }).then(function (r) {
                    var it = ((r.items || r.Items || [])[0]); if (!it) return; var n = norm(it);
                    silently(function () { $e.append($('<option></option>').val(n.id).text(n.code + ' - ' + n.text)).val(n.id).trigger('change.select2'); });
                });
            }
        }

        // ---- cascade rules
        $b.on('change', function () { if (quiet) return; clearSelect($d); clearSelect($e); emit('bef:change'); });
        $d.on('change', function () { if (quiet) return; clearSelect($e); emit('bef:change'); });
        $s.on('change', function () { if (quiet) return; clearSelect($e); emit('bef:change'); });
        $e.on('change', function () { if (quiet) return; emit('bef:change'); });
        $root.on('click', '.bef-apply', function () { emit('bef:apply'); });
        $root.on('click', '.bef-clear', function () { api.reset(); });

        var api = {
            el: root,
            values: values,
            reset: function () {
                silently(function () {
                    if ($b.length && !$b.prop('disabled')) $b.val(cfg.multi ? [] : (cfg.required ? defaultBranch : null)).trigger('change.select2');
                    clearSelect($d); clearSelect($e);
                    if ($s.length) $s.val(cfg.defStatus).trigger('change.select2');
                });
                emit('bef:clear'); emit('bef:change');
            }
        };
        root.__bef = api;
        if (root.id) instances[root.id] = api;

        initDept(); initEmp();
        if ($s.length && w.jQuery.fn.select2) $s.select2({ width: '100%', minimumResultsForSearch: Infinity });
        loadBranches().always(function () { emit('bef:ready'); });
        return api;
    }

    function start() {
        var $ = w.jQuery;
        d.querySelectorAll('[data-bef]').forEach(function (el) { build(el, $); });
    }
    function boot(tries) {
        if (w.jQuery && w.jQuery.fn && w.jQuery.fn.select2) { start(); return; }
        if (tries > 100) { if (w.console) console.warn('BranchEmployeeFilter: jQuery/select2 not loaded'); return; }
        setTimeout(function () { boot(tries + 1); }, 50);
    }

    function resolve(x) { var el = typeof x === 'string' ? d.getElementById(x) : x; return el && el.__bef ? el.__bef : null; }
    w.BranchEmployeeFilter = {
        init: function () { boot(0); },
        values: function (x) { var a = resolve(x); return a ? a.values() : null; },
        reset: function (x) { var a = resolve(x); if (a) a.reset(); }
    };

    if (d.readyState === 'loading') d.addEventListener('DOMContentLoaded', function () { boot(0); }); else boot(0);
})(window, document);
