/* CTC Salary Policy module - Index / Create+Edit editor / Details.
   NO salary formula lives here. The editor and details pages send the policy values to the server
   (CtcSalary/PreviewCalculation -> api/ctc-salary/policies/preview -> CtcSalaryCalculationEngine) and only render the reply. */
var CtcPolicy = (function () {
    'use strict';

    var MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
    var NULLABLE = ['BasicPercent', 'BasicFixedMonthly', 'HraPercent', 'HraFixedMonthly'];
    var NUMERIC = ['BasicPercent', 'BasicFixedMonthly', 'HraPercent', 'HraFixedMonthly', 'TransportMonthly', 'MedicalMonthly', 'SpecialMonthly',
        'PfBasicCeiling', 'EmployeePfRate', 'EmployerPfRate', 'EmployeePfMax', 'EmployerPfMax', 'EmployeeEsiRate', 'EmployerEsiRate', 'EsiGrossLimit',
        'GratuityRate', 'OtherEmployerBenefitsMonthly', 'RoundingTolerance'];
    var BOOLS = ['PfEnabled', 'EsiEnabled', 'PreferEsiAtBoundary', 'AllowNegativeOtherAllowance', 'EmployerPtInCtc'];

    function fmt(n) { return Number(n || 0).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
    function trim(s) { return (s == null ? '' : String(s)).replace(/^\s+|\s+$/g, ''); }
    // API JSON may arrive PascalCase or camelCase
    function g(o, name) { if (!o) return undefined; if (o[name] !== undefined) return o[name]; var c = name.charAt(0).toLowerCase() + name.slice(1); return o[c]; }
    function el(tag, text, cls) { var e = document.createElement(tag); if (text != null) e.textContent = text; if (cls) e.className = cls; return e; }
    function clear(n) { while (n && n.firstChild) n.removeChild(n.firstChild); }
    function dmy(iso) { var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso || ''); return m ? (m[3] + '-' + MONTHS[+m[2] - 1] + '-' + m[1]) : ''; }
    function toast(title, text, type) { if (window.swal) window.swal(title, text || '', type || 'info'); else window.alert(title + (text ? '\n' + text : '')); }

    // ---------------------------------------------------------------- workflow actions (POST + anti-forgery)
    function holder() { return document.getElementById('cpToken') || document.getElementById('cpForm'); }

    function post(action, id, remarks, ret) {
        var h = holder(); if (!h) return;
        var tokenEl = h.querySelector('input[name=__RequestVerificationToken]');
        var f = document.createElement('form');
        f.method = 'post'; f.action = (h.getAttribute('data-base') || '/CtcSalary/') + action; f.style.display = 'none';
        function add(n, v) { var i = document.createElement('input'); i.type = 'hidden'; i.name = n; i.value = v; f.appendChild(i); }
        if (tokenEl) add('__RequestVerificationToken', tokenEl.value);
        add('id', id); if (remarks) add('remarks', remarks); if (ret) add('returnTo', ret);
        document.body.appendChild(f); f.submit();
    }

    // opts: { title, text, confirm, remarks:bool, optional:bool, ret }
    function act(action, id, opts) {
        opts = opts || {};
        if (!window.swal) { if (window.confirm(opts.title || 'Are you sure?')) post(action, id, '', opts.ret); return; }
        if (opts.remarks) {
            window.swal({
                title: opts.title, text: opts.text, type: 'input', showCancelButton: true, closeOnConfirm: false,
                confirmButtonText: opts.confirm || 'OK', inputPlaceholder: opts.optional ? 'Remarks (optional)' : 'Remarks (required)'
            }, function (val) {
                if (val === false) return false;
                val = trim(val);
                if (!opts.optional && !val) { window.swal.showInputError('Remarks are required.'); return false; }
                post(action, id, val, opts.ret);
            });
        } else {
            window.swal({ title: opts.title, text: opts.text, type: 'warning', showCancelButton: true, confirmButtonText: opts.confirm || 'OK', closeOnConfirm: true },
                function (ok) { if (ok) post(action, id, '', opts.ret); });
        }
    }

    // ---------------------------------------------------------------- preview (server engine) + rendering
    function addRows(tbody, list) {
        clear(tbody); if (!tbody) return;
        (list || []).forEach(function (l) {
            var tr = document.createElement('tr');
            tr.appendChild(el('td', g(l, 'Name')));
            tr.appendChild(el('td', fmt(g(l, 'Monthly')), 'n'));
            tr.appendChild(el('td', fmt(g(l, 'Annual')), 'n'));
            tbody.appendChild(tr);
        });
    }
    function addFoot(tfoot, label, m, a) {
        clear(tfoot); if (!tfoot) return;
        var tr = document.createElement('tr'); tr.className = 'tot';
        tr.appendChild(el('td', label)); tr.appendChild(el('td', fmt(m), 'n')); tr.appendChild(el('td', fmt(a), 'n'));
        tfoot.appendChild(tr);
    }
    function listBox(box, items) {
        if (!box) return; clear(box);
        if (!items || !items.length) { box.style.display = 'none'; return; }
        items.forEach(function (t) { box.appendChild(el('li', t)); });
        box.style.display = '';
    }

    function render(root, r, empty) {
        function q(n) { return root.querySelector('[data-cp="' + n + '"]'); }
        function set(n, v) { var e = q(n); if (e) e.textContent = v; }
        var errs = (r && g(r, 'Errors')) || [], warns = (r && g(r, 'Warnings')) || [];

        // errs / warns are <div>; build a <ul> inside
        ['errs', 'warns'].forEach(function (k) {
            var box = q(k); if (!box) return; clear(box);
            var arr = k === 'errs' ? errs : warns;
            if (!arr.length) { box.style.display = 'none'; return; }
            var ul = document.createElement('ul'); ul.style.margin = '0'; ul.style.paddingLeft = '16px';
            arr.forEach(function (t) { ul.appendChild(el('li', t)); });
            box.appendChild(ul); box.style.display = '';
        });

        var reco = q('reco');
        if (empty || !r || errs.length) {
            ['earn', 'ded', 'er', 'earnTot', 'dedTot', 'erTot'].forEach(function (n) { clear(q(n)); });
            ['netM', 'netA', 'sumGross', 'sumEr', 'sumCtc'].forEach(function (n) { set(n, '-'); });
            if (reco) { reco.className = 'cp-reco idle'; set('recoText', empty ? 'Enter an Annual CTC to preview' : 'Fix the policy errors to see the breakup'); }
            return;
        }

        addRows(q('earn'), g(r, 'Earnings')); addRows(q('ded'), g(r, 'Deductions')); addRows(q('er'), g(r, 'EmployerBenefits'));
        addFoot(q('earnTot'), 'Gross Salary (A)', g(r, 'MonthlyGross'), g(r, 'AnnualGross'));
        addFoot(q('dedTot'), 'Total Deductions (B)', g(r, 'MonthlyEmployeeDeductions'), g(r, 'AnnualEmployeeDeductions'));
        addFoot(q('erTot'), 'Total Employer Benefits (C)', g(r, 'MonthlyEmployerBenefits'), g(r, 'AnnualEmployerBenefits'));
        set('netM', fmt(g(r, 'MonthlyNet'))); set('netA', fmt(g(r, 'AnnualNet')));
        set('sumGross', '₹ ' + fmt(g(r, 'AnnualGross'))); set('sumEr', '₹ ' + fmt(g(r, 'AnnualEmployerBenefits')));
        set('sumCtc', '₹ ' + fmt(g(r, 'CalculatedAnnualCtc')));
        var ok = !!g(r, 'Reconciled');
        if (reco) {
            reco.className = 'cp-reco ' + (ok ? 'ok' : 'bad');
            set('recoText', (ok ? 'Within tolerance' : 'Not reconciled') + ' (difference ₹ ' + fmt(g(r, 'Difference')) + ')');
        }
    }

    function makePreview(root, getPolicy, ctcInput, ptInput, url) {
        var timer = null, seq = 0;
        function run() {
            var ctc = parseFloat(ctcInput.value) || 0;
            if (ctc <= 0) { render(root, null, true); return; }
            var my = ++seq; root.classList.add('cp-calc-busy');
            fetch(url, {
                method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
                body: JSON.stringify({ AnnualCtc: ctc, ProfessionalTaxMonthly: ptInput ? (parseFloat(ptInput.value) || 0) : 0, Policy: getPolicy() })
            }).then(function (res) { return res.json().then(function (j) { return { ok: res.ok, j: j }; }); })
              .then(function (x) {
                  if (my !== seq) return; root.classList.remove('cp-calc-busy');
                  if (!x.ok) { render(root, { Errors: [g(x.j, 'Message') || 'Calculation failed.'] }, false); return; }
                  render(root, x.j, false);
              })
              .catch(function () { if (my !== seq) return; root.classList.remove('cp-calc-busy'); render(root, { Errors: ['Calculation service is not reachable.'] }, false); });
        }
        function schedule() { clearTimeout(timer); timer = setTimeout(run, 350); }
        return { run: run, schedule: schedule };
    }

    // ---------------------------------------------------------------- editor (Create + Edit)
    function collect(form) {
        var p = {};
        function field(n) { return form.elements[n]; }
        ['Id', 'PolicyCode', 'Name', 'Description', 'RevisionOfId', 'TdsMethod'].forEach(function (n) { var f = field(n); if (f) p[n] = f.value || null; });
        var ef = field('EffectiveFrom'); p.EffectiveFrom = ef && ef.value ? ef.value : null;
        p.Version = parseInt((field('Version') || {}).value, 10) || 0;
        p.PolicyStatus = parseInt((field('PolicyStatus') || {}).value, 10) || 0;
        p.BasicMethod = parseInt(field('BasicMethod').value, 10) || 1;
        p.HraMethod = parseInt(field('HraMethod').value, 10) || 1;
        NUMERIC.forEach(function (n) {
            var f = field(n), v = f && !f.disabled ? parseFloat(f.value) : NaN;
            p[n] = isNaN(v) ? (NULLABLE.indexOf(n) >= 0 ? null : 0) : v;
        });
        BOOLS.forEach(function (n) {
            var list = form.querySelectorAll('[name="' + n + '"]'), v = false;
            for (var i = 0; i < list.length; i++) if (list[i].type === 'checkbox') v = list[i].checked;
            p[n] = v;
        });
        return p;
    }

    function initEditor(o) {
        var form = document.querySelector(o.form); if (!form) return;
        var root = document.getElementById('cpCalc');
        var ctc = document.getElementById('cpCtc'), pt = document.getElementById('cpPt');
        var prev = makePreview(root, function () { return collect(form); }, ctc, pt, o.previewUrl);

        // enable only the input that the chosen method uses
        function syncMethod(sel, pctName, fixName, fixedValue) {
            var fixed = parseInt(sel.value, 10) === fixedValue;
            form.elements[pctName].disabled = fixed; form.elements[fixName].disabled = !fixed;
        }
        var bm = form.elements.BasicMethod, hm = form.elements.HraMethod;
        function syncAll() { syncMethod(bm, 'BasicPercent', 'BasicFixedMonthly', 3); syncMethod(hm, 'HraPercent', 'HraFixedMonthly', 3); }
        syncAll();

        ['EmployeePfRate', 'EmployerPfRate'].forEach(function (n) { form.elements[n].addEventListener('input', function () { prev.schedule(); }); });

        function esiNote() { var n = document.getElementById('cpEsiNote'); if (n) n.textContent = '₹ ' + fmt(form.elements.EsiGrossLimit.value).replace(/\.00$/, ''); }
        esiNote();
        form.elements.EsiGrossLimit.addEventListener('input', esiNote);

        var impact = document.getElementById('cpImpactDate');
        form.elements.EffectiveFrom.addEventListener('change', function () { if (impact) impact.textContent = dmy(this.value) || '-'; });

        bm.addEventListener('change', function () { syncAll(); prev.schedule(); });
        hm.addEventListener('change', function () { syncAll(); prev.schedule(); });
        form.addEventListener('input', prev.schedule); form.addEventListener('change', prev.schedule);
        if (ctc) ctc.addEventListener('input', prev.schedule); if (pt) pt.addEventListener('input', prev.schedule);

        // validate (server)
        function validate(cb) {
            fetch(o.validateUrl, { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest' }, body: JSON.stringify(collect(form)) })
                .then(function (r) { return r.json(); }).then(function (j) { cb(g(j, 'Errors') || [], g(j, 'Message')); })
                .catch(function () { cb(['Validation service is not reachable.']); });
        }
        var vb = document.getElementById('cpValidateBtn');
        if (vb) vb.addEventListener('click', function () {
            validate(function (errs) {
                if (!errs.length) toast('Policy is valid', 'All rules are complete. Save it as a Draft, then submit it for HR approval.', 'success');
                else toast('Please fix the following', errs.join('\n'), 'error');
            });
        });
        var pb = document.getElementById('cpPreviewBtn');
        if (pb) pb.addEventListener('click', function () {
            if (root) root.scrollIntoView({ behavior: 'smooth', block: 'start' });
            if (!(parseFloat(ctc.value) > 0)) { ctc.focus(); } else { prev.run(); }
        });

        // required fields + double-submit guard
        form.addEventListener('submit', function (e) {
            var bad = false;
            ['Name', 'EffectiveFrom'].forEach(function (n) {
                var f = form.elements[n], empty = !trim(f.value);
                f.classList.toggle('cp-invalid', empty);
                var msg = f.parentNode.querySelector('.cp-field-err');
                if (msg) { msg.textContent = empty ? 'This field is required.' : ''; msg.style.display = empty ? 'block' : 'none'; }
                if (empty) bad = true;
            });
            if (bad) { e.preventDefault(); var first = form.querySelector('.cp-invalid'); if (first) first.focus(); return; }
            var sb = document.getElementById('cpSaveBtn'); if (sb) { sb.disabled = true; }
        });

        prev.run();
    }

    // ---------------------------------------------------------------- details (read-only; same engine preview)
    function initDetails(o) {
        var root = document.getElementById('cpCalc'), ctc = document.getElementById('cpCtc');
        var json = document.querySelector(o.policy), policy = {};
        try { policy = JSON.parse(json.textContent); } catch (e) { policy = {}; }
        var prev = makePreview(root, function () { return policy; }, ctc, null, o.previewUrl);
        ctc.addEventListener('input', prev.schedule);
        prev.run();
    }

    // ---------------------------------------------------------------- index
    function esc(s) { return s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'); }

    function initIndex() {
        if (!window.jQuery || !jQuery.fn.DataTable) return;
        var $ = window.jQuery, $t = $('#policyTable');
        var dt = $t.DataTable({
            order: [[4, 'desc']], pageLength: 10, lengthMenu: [10, 25, 50, 100],
            columnDefs: [{ orderable: false, targets: [0, 11] }, { visible: false, targets: [10] }]
        });
        function exact(v) { return v ? '^' + esc(v) + '$' : ''; }
        function apply() {
            dt.column(1).search($('#fName').val());
            dt.column(2).search($('#fCode').val());
            var v = trim($('#fVer').val()).replace(/^v/i, '');
            dt.column(3).search(v ? '^v' + esc(v) + '(\\.|$)' : '', true, false);
            dt.column(9).search(exact($('#fStatus').val()), true, false);
            dt.column(4).search(dmy($('#fDate').val()));
            dt.column(10).search($('#fBy').val());
            dt.draw();
        }
        $('#fName,#fCode,#fVer,#fBy').on('keyup input', apply);
        $('#fStatus,#fDate').on('change', apply);
        $('#fReset').on('click', function () { $('#fName,#fCode,#fVer,#fBy,#fDate').val(''); $('#fStatus').val(''); apply(); });
    }

    // ---------------------------------------------------------------- PT rules
    function initPtRules(o) {
        var btn = document.getElementById('ptSave'); if (!btn) return;
        var msg = document.getElementById('ptMsg');
        function say(t) { clear(msg); if (t) { var d = el('div', t, 'alert alert-danger'); msg.appendChild(d); } }
        btn.addEventListener('click', function () {
            var state = document.getElementById('ptState').value, amt = document.getElementById('ptAmt').value, from = document.getElementById('ptFrom').value;
            if (!state || amt === '' || !from) { say('State, monthly amount and effective date are required.'); return; }
            if (parseFloat(amt) < 0) { say('Professional Tax cannot be negative.'); return; }
            btn.disabled = true; say('');
            fetch(o.saveUrl, {
                method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
                body: JSON.stringify({ StateId: state, MonthlyAmount: parseFloat(amt), EffectiveFrom: from, Remarks: document.getElementById('ptRem').value || null })
            }).then(function (r) { return r.json().then(function (j) { return { ok: r.ok, j: j }; }); })
              .then(function (x) { if (x.ok) window.location.reload(); else { btn.disabled = false; say(g(x.j, 'Message') || 'Save failed.'); } })
              .catch(function () { btn.disabled = false; say('Save failed.'); });
        });
    }

    return { act: act, initEditor: initEditor, initDetails: initDetails, initIndex: initIndex, initPtRules: initPtRules, _render: render, _collect: collect };
})();
