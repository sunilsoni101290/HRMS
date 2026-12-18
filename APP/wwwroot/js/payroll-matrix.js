/* Employee-wise CTC & Salary Component Matrix - page script.
   The server returns ready-calculated amounts (one request per Apply / page change); everything here is presentation:
   dynamic columns from the response, Monthly / Annual / Both, frozen identity columns, column visibility, sorting, paging, print. */
(function () {
    'use strict';

    var C = window.PMX_CFG || {};
    var form = document.getElementById('pmxForm');
    if (!form) return;

    var wrap = document.getElementById('pmxWrap');
    var pager = document.getElementById('pmxPager');
    var msgBox = document.getElementById('pmxMessages');
    var statusEl = document.getElementById('pmxStatus');
    var colPanel = document.getElementById('pmxColPanel');
    var HIDDEN_KEY = 'pmxHiddenCols';

    var state = { data: null, rows: [], page: 1, pageSize: 100, sort: null, hidden: loadHidden() };

    // ---------------------------------------------------------------- helpers
    function g(o, n) {                                   // tolerant of camelCase / PascalCase JSON
        if (o == null) return undefined;
        if (n in o) return o[n];
        var p = n.charAt(0).toUpperCase() + n.slice(1);
        return o[p];
    }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    var NF = new Intl.NumberFormat('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    function fmt(v) { return v == null ? '\u2013' : NF.format(v); }
    function fmtDate(s) {
        if (!s) return '';
        var d = new Date(s); if (isNaN(d)) return '';
        return d.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' }).replace(/ /g, '-');
    }
    function loadHidden() { try { return new Set(JSON.parse(localStorage.getItem(HIDDEN_KEY) || '[]')); } catch (e) { return new Set(); } }
    function saveHidden() { try { localStorage.setItem(HIDDEN_KEY, JSON.stringify(Array.from(state.hidden))); } catch (e) { /* storage unavailable: still works for this page view */ } }
    function view() { var r = form.querySelector('input[name="pmxView"]:checked'); return r ? r.value : 'monthly'; }
    function field(name) {
        var el = form.querySelector('[name="' + name + '"]');
        if (!el) return '';
        if (el.multiple) return Array.from(el.selectedOptions).map(function (o) { return o.value; }).join(',');
        return el.value || '';
    }
    function amountMap(row) {                            // case-insensitive component lookup, built once per row
        if (row._m) return row._m;
        var m = {}, a = g(row, 'amounts') || {};
        Object.keys(a).forEach(function (k) {
            var v = a[k];
            m[k.toLowerCase()] = { m: g(v, 'monthly'), a: g(v, 'annual') };
        });
        row._m = m; return m;
    }
    function hasStruct(r) { return !!g(r, 'hasStructure'); }

    function params(forExport) {
        var p = new URLSearchParams();
        var per = document.getElementById('pmxPeriod').value;
        if (per) p.set('Period', per + '-01');
        ['BranchIds', 'DepartmentId', 'EmployeeId', 'EmploymentStatus'].forEach(function (n) { var v = field(n); if (v) p.set(n, v); });
        var d = document.getElementById('pmxDesignation').value; if (d) p.set('DesignationId', d);
                if (!forExport) { p.set('Page', state.page); p.set('PageSize', state.pageSize); }
        return p;
    }
    function updateExportLinks() {
        var q = params(true); q.set('view', view());
        var x = document.getElementById('pmxExcel'); if (x) x.href = C.excelUrl + '?' + q.toString();
        var p = document.getElementById('pmxPdf'); if (p) p.href = C.pdfUrl + '?' + q.toString();
    }

    // ---------------------------------------------------------------- column plan (dynamic)
    var INFO = [
        { k: 'dept', t: 'Department', get: function (r) { return g(r, 'department'); } },
        { k: 'desig', t: 'Designation', get: function (r) { return g(r, 'designation'); } },
        { k: 'branch', t: 'Branch', get: function (r) { return g(r, 'branch'); } },
        { k: 'doj', t: 'Date of Joining', get: function (r) { return g(r, 'dateOfJoining'); }, fmt: fmtDate }
    ];

    function buildPlan(data, mode) {
        function item(id, title, getAmt) {
            var leaves = [];
            if (mode !== 'annual') leaves.push({ title: title, sub: mode === 'both' ? 'Monthly' : null, get: function (r) { var a = getAmt(r); return a ? a.m : null; } });
            if (mode !== 'monthly') leaves.push({ title: title, sub: mode === 'both' ? 'Annual' : null, get: function (r) { var a = getAmt(r); return a ? a.a : null; } });
            return { id: id, title: title, leaves: leaves };
        }
        function comp(key) { var k = String(key).toLowerCase(); return function (r) { return amountMap(r)[k] || null; }; }
        function tot(m, a) { return function (r) { return hasStruct(r) ? { m: g(r, m), a: g(r, a) } : null; }; }

        var cols = g(data, 'columns') || [];
        function groupOf(name) { return cols.filter(function (c) { return g(c, 'group') === name; }).map(function (c) { return item('c:' + g(c, 'key'), g(c, 'name'), comp(g(c, 'key'))); }); }

        var earn = groupOf('Earning'); earn.push(item('t:earn', 'Total Earnings (A)', tot('totalEarnings', 'annualEarnings')));
        var ded = groupOf('Deduction'); ded.push(item('t:ded', 'Employee Deductions (B)', tot('employeeDeductions', 'annualDeductions')));
        var emp = groupOf('Employer'); emp.push(item('t:emp', 'Employer Contributions (C)', tot('employerContributions', 'annualEmployer')));
        var sum = [
            item('t:net', 'Net Salary (A \u2212 B)', tot('netSalary', 'annualNet')),
            item('t:ctc', 'Total CTC (A + C)', tot('totalCtc', 'annualCtc')),
            { id: 't:actc', title: 'Annual CTC', leaves: [{ title: 'Annual CTC', sub: null, get: function (r) { return hasStruct(r) ? g(r, 'annualCtc') : null; } }] }
        ];
        return [
            { title: 'Earnings (A)', cls: 'e', banner: true, items: earn },
            { title: 'Employee Deductions (B)', cls: 'd', banner: true, items: ded },
            { title: 'Employer Cost (Inside CTC) (C)', cls: 'c', banner: true, items: emp },
            { title: 'CTC Summary', cls: 's', banner: false, items: sum }
        ];
    }

    // ---------------------------------------------------------------- render
    function render(data, rows, forPrint) {
        var mode = view();
        var groups = buildPlan(data, mode);
        var H = mode === 'both' ? 3 : 2;
        var visInfo = INFO.filter(function (c) { return !state.hidden.has('i:' + c.k); });
        var leaves = [];                                  // visible leaves, flattened (for body / footer / sort)
        var r1 = [], r2 = [], r3 = [];

        r1.push('<th class="fz fz0" rowspan="' + H + '">#</th>');
        r1.push('<th class="fz fz1 sortable" data-ik="code" rowspan="' + H + '">Emp Code</th>');
        r1.push('<th class="fz fz2 sortable" data-ik="name" rowspan="' + H + '">Employee Name</th>');
        visInfo.forEach(function (c) { r1.push('<th class="info sortable" data-ik="' + c.k + '" rowspan="' + H + '">' + esc(c.t) + '</th>'); });

        groups.forEach(function (gp) {
            var items = gp.items.filter(function (it) { return !state.hidden.has(it.id); });
            var span = items.reduce(function (n, it) { return n + it.leaves.length; }, 0);
            if (!span) return;
            if (gp.banner) r1.push('<th class="gh gh-' + gp.cls + '" colspan="' + span + '">' + esc(gp.title) + '</th>');
            items.forEach(function (it) {
                var n = it.leaves.length;
                if (mode === 'both') {
                    var top = gp.banner ? r2 : r1;
                    top.push('<th class="ch gh-' + gp.cls + '" colspan="' + n + '"' + (gp.banner ? '' : ' rowspan="2"') + '>' + esc(it.title) + '</th>');
                    it.leaves.forEach(function (lf) {
                        r3.push('<th class="sh gh-' + gp.cls + ' sortable" data-lk="' + leaves.length + '">' + esc(lf.sub) + '</th>');
                        leaves.push({ lf: lf, cls: gp.cls });
                    });
                } else {
                    var row = gp.banner ? r2 : r1;
                    row.push('<th class="ch gh-' + gp.cls + ' sortable" data-lk="' + leaves.length + '"' + (gp.banner ? '' : ' rowspan="2"') + '>' + esc(it.title) + '</th>');
                    leaves.push({ lf: it.leaves[0], cls: gp.cls });
                }
            });
        });

        var head = '<tr>' + r1.join('') + '</tr><tr>' + r2.join('') + '</tr>' + (H === 3 ? '<tr>' + r3.join('') + '</tr>' : '');

        var body = [], start = forPrint ? 0 : (state.page - 1) * state.pageSize;
        rows.forEach(function (r, i) {
            var note = g(r, 'note');
            var tr = '<tr class="' + (hasStruct(r) ? '' : 'pmx-nostruct') + '">';
            tr += '<td class="fz fz0 num-c">' + (start + i + 1) + '</td>';
            tr += '<td class="fz fz1">' + esc(g(r, 'employeeCode')) + '</td>';
            tr += '<td class="fz fz2" title="' + esc(g(r, 'employeeName')) + '">' + esc(g(r, 'employeeName')) +
                (note ? ' <i class="bi bi-info-circle text-warning" title="' + esc(note) + '"></i>' : '') + '</td>';
            visInfo.forEach(function (c) { var v = c.get(r); tr += '<td class="info" title="' + esc(c.fmt ? c.fmt(v) : v) + '">' + esc(c.fmt ? c.fmt(v) : v) + '</td>'; });
            leaves.forEach(function (L) {
                var v = L.lf.get(r);
                tr += '<td class="n c-' + L.cls + (v == null ? ' na' : '') + '">' + fmt(v) + '</td>';
            });
            body.push(tr + '</tr>');
        });
        if (!rows.length) body.push('<tr><td colspan="' + (3 + visInfo.length + leaves.length) + '" class="pmx-empty text-muted">No employees match the selected filters.</td></tr>');

        var foot = '';
        var totals = g(data, 'totals');
        if (totals && rows.length) {
            foot = '<tfoot><tr class="pmx-total"><td class="fz fz0 fz-span" colspan="3">Grand Total (' + (g(data, 'employeesWithStructure') || 0) + ' Employees)</td>' +
                (visInfo.length ? '<td class="info" colspan="' + visInfo.length + '"></td>' : '');
            leaves.forEach(function (L) { foot += '<td class="n c-' + L.cls + '">' + fmt(L.lf.get(totals)) + '</td>'; });
            foot += '</tr></tfoot>';
        }
        if (!forPrint) state.leaves = leaves;
        return '<table class="pmx' + (forPrint ? ' pmx-printtable' : '') + '"><thead>' + head + '</thead><tbody>' + body.join('') + '</tbody>' + foot + '</table>';
    }

    function renderMain() {
        if (!state.data) return;
        wrap.innerHTML = render(state.data, state.rows, false);
        renderPager();
        buildColPanel();
    }

    function renderPager() {
        var total = g(state.data, 'totalEmployees') || 0;
        var pages = Math.max(1, Math.ceil(total / state.pageSize));
        var from = total ? (state.page - 1) * state.pageSize + 1 : 0, to = Math.min(total, state.page * state.pageSize);
        var sizes = [50, 100, 250, 500].map(function (s) { return '<option value="' + s + '"' + (s === state.pageSize ? ' selected' : '') + '>' + s + '</option>'; }).join('');
        pager.innerHTML = '<span class="text-muted">Showing ' + from + '\u2013' + to + ' of ' + total + ' employees (totals cover all pages)</span>' +
            '<span class="pmx-pager-ctl"> Rows <select id="pmxSize" class="form-control input-sm">' + sizes + '</select>' +
            ' <button type="button" class="btn btn-default btn-xs" id="pmxPrev"' + (state.page <= 1 ? ' disabled' : '') + '>&lsaquo; Prev</button>' +
            ' Page ' + state.page + ' / ' + pages +
            ' <button type="button" class="btn btn-default btn-xs" id="pmxNext"' + (state.page >= pages ? ' disabled' : '') + '>Next &rsaquo;</button></span>';
    }

    function showMessages(data) {
        var w = (g(data, 'warnings') || []);
        msgBox.innerHTML = w.map(function (t) { return '<div class="alert alert-info pmx-alert">' + esc(t) + '</div>'; }).join('');
        var gen = document.getElementById('pmxFGen');
        if (gen) gen.textContent = new Date().toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });
        var per = document.getElementById('pmxFPeriod');
        if (per) { var d = new Date(g(data, 'period')); per.textContent = isNaN(d) ? '\u2013' : d.toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }); }
    }

    // ---------------------------------------------------------------- data
    function load(resetPage) {
        if (resetPage) state.page = 1;
        statusEl.textContent = 'Loading\u2026';
        updateExportLinks();
        fetch(C.dataUrl + '?' + params(false).toString(), { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
            .then(function (res) {
                if (res.status === 401) { window.location.reload(); return null; }
                return res.json().then(function (j) { return { ok: res.ok, j: j }; });
            })
            .then(function (r) {
                if (!r) return;
                if (!r.ok) { statusEl.textContent = ''; msgBox.innerHTML = '<div class="alert alert-danger pmx-alert">' + esc((r.j && (r.j.message || r.j.Message)) || 'Could not load the report.') + '</div>'; return; }
                state.data = r.j; state.rows = (g(r.j, 'rows') || []).slice(); state.sort = null;
                statusEl.textContent = '';
                showMessages(r.j);
                renderMain();
            })
            .catch(function () { statusEl.textContent = ''; msgBox.innerHTML = '<div class="alert alert-danger pmx-alert">Could not load the report. Please try again.</div>'; });
    }

    // ---------------------------------------------------------------- sorting (current page)
    function sortBy(kind, key) {
        var dir = state.sort && state.sort.kind === kind && state.sort.key === key && state.sort.dir === 1 ? -1 : 1;
        state.sort = { kind: kind, key: key, dir: dir };
        var infoGet = {
            code: function (r) { return g(r, 'employeeCode'); }, name: function (r) { return g(r, 'employeeName'); }
        };
        INFO.forEach(function (c) { infoGet[c.k] = c.get; });
        state.rows.sort(function (a, b) {
            var x, y;
            if (kind === 'i') { x = (infoGet[key](a) || '').toString().toLowerCase(); y = (infoGet[key](b) || '').toString().toLowerCase(); return x < y ? -dir : x > y ? dir : 0; }
            var lf = state.leaves[key].lf;
            x = lf.get(a); y = lf.get(b);
            x = x == null ? -Infinity : x; y = y == null ? -Infinity : y;
            return (x - y) * dir || 0;
        });
        renderMain();
    }

    // ---------------------------------------------------------------- column visibility
    function buildColPanel() {
        var groups = buildPlan(state.data, 'monthly');
        var html = '<div class="pmx-cp-head"><b>Column visibility</b> <a href="#" id="pmxShowAll" class="pull-right">Show all</a></div>';
        html += '<div class="pmx-cp-sec">Employee details</div>';
        INFO.forEach(function (c) { html += chk('i:' + c.k, c.t); });
        groups.forEach(function (gp) {
            html += '<div class="pmx-cp-sec">' + esc(gp.title) + '</div>';
            gp.items.forEach(function (it) { html += chk(it.id, it.title); });
        });
        colPanel.innerHTML = html;
    }
    function chk(id, label) {
        return '<label class="pmx-cp-i"><input type="checkbox" data-col="' + esc(id) + '"' + (state.hidden.has(id) ? '' : ' checked') + '> ' + esc(label) + '</label>';
    }

    // ---------------------------------------------------------------- print
    function doPrint() {
        statusEl.textContent = 'Preparing print\u2026';
        var q = params(true);
        fetch(C.printUrl + '?' + q.toString(), { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
            .then(function (res) { return res.json().then(function (j) { return { ok: res.ok, j: j }; }); })
            .then(function (r) {
                statusEl.textContent = '';
                if (!r.ok) { msgBox.innerHTML = '<div class="alert alert-danger pmx-alert">' + esc((r.j && (r.j.message || r.j.Message)) || 'Could not prepare the print view.') + '</div>'; return; }
                var d = r.j, host = document.getElementById('pmxPrint');
                var per = new Date(g(d, 'period'));
                host.innerHTML = '<h3>Employee-wise CTC &amp; Salary Component Matrix</h3>' +
                    '<div class="pmx-print-sub">Salary period: ' + per.toLocaleDateString('en-GB', { month: 'long', year: 'numeric' }) +
                    ' &nbsp;|&nbsp; View: ' + esc(view()) + ' &nbsp;|&nbsp; ' + (g(d, 'totalEmployees') || 0) + ' employee(s) &nbsp;|&nbsp; Amounts in INR &nbsp;|&nbsp; Generated ' +
                    new Date().toLocaleString('en-GB') + '</div>' + render(d, g(d, 'rows') || [], true);
                var done = function () { host.innerHTML = ''; window.removeEventListener('afterprint', done); };
                window.addEventListener('afterprint', done);
                window.print();
            })
            .catch(function () { statusEl.textContent = ''; });
    }

    // ---------------------------------------------------------------- events
    form.addEventListener('submit', function (e) { e.preventDefault(); load(true); });
    document.getElementById('pmxReset').addEventListener('click', function () {
        var d = new Date();
        document.getElementById('pmxPeriod').value = d.getFullYear() + '-' + ('0' + (d.getMonth() + 1)).slice(-2);
        ['pmxDesignation'].forEach(function (id) { document.getElementById(id).value = ''; });
        form.querySelector('input[name="pmxView"][value="monthly"]').checked = true;
        if (window.BranchEmployeeFilter && BranchEmployeeFilter.reset) { try { BranchEmployeeFilter.reset('pmxBef'); } catch (e) { /* component not ready */ } }
        load(true);
    });
    form.addEventListener('change', function (e) {
        if (e.target && e.target.name === 'pmxView') { updateExportLinks(); renderMain(); }
    });

    wrap.addEventListener('click', function (e) {
        var th = e.target.closest ? e.target.closest('th.sortable') : null;
        if (!th) return;
        if (th.getAttribute('data-ik')) sortBy('i', th.getAttribute('data-ik'));
        else if (th.getAttribute('data-lk') != null) sortBy('l', parseInt(th.getAttribute('data-lk'), 10));
    });
    pager.addEventListener('click', function (e) {
        if (e.target.id === 'pmxPrev' && state.page > 1) { state.page--; load(false); }
        if (e.target.id === 'pmxNext') { state.page++; load(false); }
    });
    pager.addEventListener('change', function (e) { if (e.target.id === 'pmxSize') { state.pageSize = parseInt(e.target.value, 10) || 100; load(true); } });

    document.getElementById('pmxColBtn').addEventListener('click', function (e) { e.stopPropagation(); colPanel.hidden = !colPanel.hidden; });
    document.addEventListener('click', function (e) { if (!colPanel.hidden && !colPanel.contains(e.target)) colPanel.hidden = true; });
    colPanel.addEventListener('change', function (e) {
        var id = e.target.getAttribute('data-col'); if (!id) return;
        if (e.target.checked) state.hidden.delete(id); else state.hidden.add(id);
        saveHidden(); var keep = colPanel.scrollTop; renderMain(); colPanel.hidden = false; colPanel.scrollTop = keep;
    });
    colPanel.addEventListener('click', function (e) {
        if (e.target.id === 'pmxShowAll') { e.preventDefault(); state.hidden.clear(); saveHidden(); renderMain(); colPanel.hidden = false; }
    });

    var pb = document.getElementById('pmxPrintBtn'); if (pb) pb.addEventListener('click', doPrint);

    updateExportLinks();
    load(true);                                           // first load: current month, active employees
})();
