/*!
 * PROSAEC Total HRMS - global Searchable Dropdown (Select2 4.x wrapper).
 *
 * ZERO-CONFIG: every plain <select> (single-select, 7+ options) on every page becomes a searchable dropdown
 * automatically - also selects added later (modals, AJAX partials). Short fixed lists (Yes/No, Status ...) stay native.
 *
 * Opt-out : class "no-search" or data-no-search="true"
 * Force   : class "js-searchable" (any option count)      data-search-min="N" changes the 7-option threshold
 * Server-side (AJAX, paged) search:
 *   <select class="js-searchable" data-search-type="employees" data-placeholder="Select employee">
 *       <option value="@Model.EmployeeId" selected>@Model.EmployeeCode - @Model.EmployeeName</option>  (edit: preselected)
 *   </select>
 *   data-search-type : employees | departments | designations | branches | companies
 *   data-depends-on  : "#CompanyId" or "#CompanyId:companyId,#BranchId:branchId"  (selector[:queryParam]) -> cascading filter;
 *                      when a parent changes the child is cleared (stale selection removed) and reloads with the new filter.
 *   data-min-chars   : minimum characters before a search is sent (default 0)
 *   data-page-size   : default 20 (more load on scroll)
 *   data-on-select-employee="fnName" : optional global callback (employeeRelatedData) after an employee is picked.
 * Employee rows: the option VALUE is always the real EmployeeId; Employee Code is only for display/search.
 * Public API: SearchableDropdown.init(root), SearchableDropdown.employeeRelated(idOrCode)
 */
(function (window, $) {
    'use strict';
    if (!$ || !$.fn || !$.fn.select2) { if (window.console) console.warn('SearchableDropdown: select2 not loaded'); return; }

    var ENDPOINT = '/DropdownSearch/Search';
    var DEFAULT_MIN_OPTIONS = 7;
    var seq = 0;

    function esc(s) { return $('<div>').text(s == null ? '' : s).html(); }

    function isCandidate($s) {
        if (!$s.is('select') || $s.prop('multiple')) return false;
        if ($s.hasClass('select2-hidden-accessible') || $s.data('select2')) return false;
        if ($s.hasClass('no-search') || $s.attr('data-no-search') === 'true') return false;
        if ($s.closest('.dataTables_length, .dataTables_wrapper .dataTables_filter, .no-search-scope').length) return false;
        if ($s.is('[name$="_length"]')) return false;
        if ($s.attr('data-search-type') || $s.hasClass('js-searchable')) return true;
        var min = parseInt($s.attr('data-search-min'), 10); if (isNaN(min)) min = DEFAULT_MIN_OPTIONS;
        return $s.find('option').length >= min;
    }

    function parseDepends($s) {
        var raw = ($s.attr('data-depends-on') || '').trim(); if (!raw) return [];
        return raw.split(',').map(function (part) {
            var bits = part.trim().split(':');
            var sel = bits[0], prm = bits[1];
            if (!prm) { prm = sel.replace(/^[#.]/, ''); prm = prm.charAt(0).toLowerCase() + prm.slice(1); }
            return { sel: sel, param: prm };
        });
    }

    function formatResult(item) {
        if (!item.id && !item.text) return item.text;
        if (item.loading) return item.text;
        var code = item.code, text = item.text || '', desc = item.description;
        if (code) {
            var $r = $('<div class="sd-row"></div>');
            $r.append('<span class="sd-code">' + esc(code) + '</span>');
            $r.append('<span class="sd-name">' + esc(text) + '</span>');
            if (desc) $r.append('<span class="sd-desc">' + esc(desc) + '</span>');
            return $r;
        }
        return text;
    }

    function formatSelection(item) {
        if (item.code && item.text) return item.code + ' - ' + item.text;
        return item.text;
    }

    function build($s) {
        var type = $s.attr('data-search-type');
        var $first = $s.find('option').first();
        var hasEmpty = $first.length && ($first.val() === '' || $first.val() == null);
        var placeholder = $s.attr('data-placeholder') || (hasEmpty ? $.trim($first.text()) : '') || 'Select...';
        var $modal = $s.closest('.modal');

        var opts = {
            width: '100%',
            placeholder: placeholder,
            allowClear: hasEmpty || !!type || $s.attr('data-allow-clear') === 'true',
            dropdownParent: $modal.length ? $modal : $(document.body),
            dropdownAutoWidth: false,
            language: {
                noResults: function () { return 'No records found'; },
                searching: function () { return 'Loading...'; },
                loadingMore: function () { return 'Loading more...'; },
                errorLoading: function () { return 'Could not load results. Please try again.'; },
                inputTooShort: function (a) { return 'Type ' + (a.minimum - a.input.length) + ' or more characters'; }
            }
        };
        if (opts.allowClear && !hasEmpty && !type) opts.allowClear = false;

        if (type) {
            var deps = parseDepends($s);
            var pageSize = parseInt($s.attr('data-page-size'), 10) || 20;
            var minChars = parseInt($s.attr('data-min-chars'), 10) || 0;
            opts.minimumInputLength = minChars;
            opts.templateResult = formatResult;
            opts.templateSelection = formatSelection;
            opts.escapeMarkup = function (m) { return m; };
            opts.ajax = {
                url: ENDPOINT, dataType: 'json', delay: 250, cache: false,
                data: function (p) {
                    var d = { type: type, search: p.term || '', page: p.page || 1, pageSize: pageSize };
                    deps.forEach(function (x) { var v = $(x.sel).val(); if (v) d[x.param] = v; });
                    return d;
                },
                processResults: function (data, p) {
                    var items = (data && (data.items || data.Items)) || [];
                    return {
                        results: items.map(function (i) {
                            return { id: i.id || i.Id, text: i.text || i.Text, code: i.code || i.Code, description: i.description || i.Description };
                        }),
                        pagination: { more: !!(data && (data.hasMore || data.HasMore)) }
                    };
                }
            };
        }
        $s.select2(opts);

        // keep the native select usable for validation / form posts; show error style via wrapper class
        $s.next('.select2-container').addClass('sd-container');

        if (type) {
            // cascading: parent changes -> clear stale child selection
            parseDepends($s).forEach(function (x) {
                $(document).on('change.sd' + (++seq), x.sel, function () {
                    if ($s.val()) { $s.empty().append(hasEmpty ? $first.clone().prop('selected', true) : '').trigger('change'); }
                });
            });
            // employee picked -> load related data for dependent controls
            var cb = $s.attr('data-on-select-employee');
            if (type === 'employees') {
                $s.on('select2:select change', function () {
                    var id = $s.val(); if (!id) return;
                    var fn = cb && window[cb];
                    SearchableDropdown.employeeRelated(id).done(function (d) {
                        $s.trigger('sd:employee-loaded', [d]);
                        if (typeof fn === 'function') fn(d, $s);
                    });
                });
            }
        }

        // option list rewritten by page scripts -> refresh the displayed selection
        if (window.MutationObserver) {
            var t;
            new MutationObserver(function () { clearTimeout(t); t = setTimeout(function () { $s.trigger('change.select2'); }, 30); })
                .observe($s[0], { childList: true });
        }
        $s.on('select2:open', function () {
            setTimeout(function () { var f = document.querySelector('.select2-container--open .select2-search__field'); if (f) f.focus(); }, 0);
        });
    }

    var SearchableDropdown = {
        init: function (root) {
            $(root || document).find('select').each(function () {
                var $s = $(this);
                if (isCandidate($s)) { try { build($s); } catch (e) { if (window.console) console.error('SearchableDropdown', e); } }
            });
        },
        employeeRelated: function (idOrCode) {
            return $.getJSON('/DropdownSearch/EmployeeRelated', { employeeId: idOrCode });
        }
    };
    window.SearchableDropdown = SearchableDropdown;

    $(function () {
        SearchableDropdown.init(document);
        if (window.MutationObserver) {
            var timer;
            new MutationObserver(function (muts) {
                var found = false;
                for (var i = 0; i < muts.length && !found; i++)
                    for (var j = 0; j < muts[i].addedNodes.length; j++) {
                        var n = muts[i].addedNodes[j];
                        if (n.nodeType === 1 && (n.tagName === 'SELECT' || n.querySelector && n.querySelector('select'))) { found = true; break; }
                    }
                if (found) { clearTimeout(timer); timer = setTimeout(function () { SearchableDropdown.init(document); }, 50); }
            }).observe(document.body, { childList: true, subtree: true });
        }
    });
})(window, window.jQuery);
