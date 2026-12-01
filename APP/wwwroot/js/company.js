/* Company Management scripts. Pages call CompanyList.init / CompanyWizard.init. */
var CompanyList = (function () {
    // Standard Index behaviour: sorting, paging and page size come from DataTables (enterprise-index.js defaults);
    // the filter boxes just drive column searches on that same table.
    function init() {
        var dt = $('#companyTable').DataTable({
            order: [[2, 'asc']],
            columnDefs: [{ orderable: false, targets: [0, 1, 9] }]
        });
        function bind(id, col, exact) {
            $('#' + id).on('input change', function () {
                var v = this.value.trim();
                dt.column(col).search(v ? (exact ? '^' + v + '$' : v) : '', !!exact, !exact).draw();
            });
        }
        bind('fName', 2); bind('fCode', 3); bind('fGst', 7); bind('fLoc', 6); bind('fStatus', 8, true);
        $('#fReset').on('click', function () {
            $('.ei-filters input, .ei-filters select').val('');
            dt.columns().search('').draw();
        });
    }
    return { init: init };
})();

var CompanyWizard = (function () {
    var cur = 0, panes, steps, form;
    var MAX = 2 * 1024 * 1024;
    var rx = { gst: /^\d{2}[A-Z]{5}\d{4}[A-Z][1-9A-Z]Z[0-9A-Z]$/, pan: /^[A-Z]{5}\d{4}[A-Z]$/, cin: /^[LU]\d{5}[A-Z]{2}\d{4}[A-Z]{3}\d{6}$/, phone: /^\+?[0-9][0-9\- ]{6,14}$/ };

    function fld(n) { return form.querySelector('[name="' + n + '"]'); }
    function val(n) { var e = fld(n); return e ? e.value.trim() : ''; }
    function setErr(n, msg) {
        var e = fld(n); if (!e) return;
        var host = e.closest('.cmp-f') || e.parentElement, m = host.querySelector('.cmp-err');
        e.classList.toggle('is-invalid', !!msg);
        if (!m) { m = document.createElement('div'); m.className = 'cmp-err text-danger small mt-1'; host.appendChild(m); }
        m.textContent = msg || '';
    }
    // returns true when the step has no errors
    function check(i) {
        var ok = true;
        function need(n, label) { if (!val(n)) { setErr(n, label + ' is required'); ok = false; } else setErr(n, ''); }
        function pat(n, r, msg, up) {
            var v = val(n); if (up) v = v.toUpperCase();
            if (v && !r.test(v)) { setErr(n, msg); ok = false; } else if (val(n)) setErr(n, '');
        }
        if (i === 0) {
            need('Name', 'Company name'); need('Code', 'Company code');
            var lf = fld('LogoFile');
            if (lf && lf.files.length) {
                var f = lf.files[0], ext = f.name.split('.').pop().toLowerCase();
                if (['jpg', 'jpeg', 'png'].indexOf(ext) < 0) { setErr('LogoFile', 'Only JPG, JPEG or PNG allowed'); ok = false; }
                else if (f.size > MAX) { setErr('LogoFile', 'Logo must be 2 MB or smaller'); ok = false; }
                else setErr('LogoFile', '');
            }
        }
        if (i === 1) {
            pat('GSTNumber', rx.gst, 'Enter a valid 15-character GSTIN', true);
            pat('PANNumber', rx.pan, 'Enter a valid PAN (e.g. ABCDE1234F)', true);
            pat('CINNumber', rx.cin, 'Enter a valid 21-character CIN', true);
        }
        if (i === 2) {
            need('Phone', 'Phone'); pat('Phone', rx.phone, 'Enter a valid phone (7-15 digits)');
            pat('AlternatePhone', rx.phone, 'Enter a valid phone (7-15 digits)');
            var em = val('Email'); if (em && !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(em)) { setErr('Email', 'Enter a valid email'); ok = false; } else setErr('Email', '');
            need('CountryId', 'Country'); need('StateId', 'State'); need('CityId', 'City'); need('Pincode', 'Pincode');
        }
        if (i === 3) {
            need('OwnershipType', 'Ownership type'); need('BusinessCategory', 'Business category');
            var w = val('WebsiteUrl'); if (w && !/^https?:\/\/\S+\.\S+/i.test(w)) { setErr('WebsiteUrl', 'Must start with http:// or https://'); ok = false; } else setErr('WebsiteUrl', '');
            var d = val('IncorporationDate'); if (d && new Date(d) > new Date()) { setErr('IncorporationDate', 'Cannot be in the future'); ok = false; } else setErr('IncorporationDate', '');
        }
        steps[i].classList.toggle('error', !ok);
        return ok;
    }
    function show(i) {
        cur = i;
        panes.forEach(function (p, k) { p.classList.toggle('active', k === i); });
        steps.forEach(function (s, k) { s.classList.toggle('active', k === i); });
        if (i === panes.length - 1) buildReview();
        document.getElementById('wzPrev').style.visibility = i === 0 ? 'hidden' : 'visible';
        document.getElementById('wzNext').style.display = i === panes.length - 1 ? 'none' : '';
        document.getElementById('wzSave').style.display = i === panes.length - 1 ? '' : 'none';
        window.scrollTo({ top: 0, behavior: 'smooth' });
    }
    function txt(n) {
        var e = fld(n); if (!e) return '';
        if (e.tagName === 'SELECT') return e.selectedIndex > 0 || e.value ? (e.options[e.selectedIndex] || {}).text || '' : '';
        return e.value.trim();
    }
    function buildReview() {
        var items = [['Company Name', 'Name'], ['Code', 'Code'], ['GST', 'GSTNumber'], ['PAN', 'PANNumber'], ['CIN', 'CINNumber'], ['Phone', 'Phone'], ['Alternate Phone', 'AlternatePhone'],
        ['Email', 'Email'], ['Address', 'Address'], ['Country', 'CountryId'], ['State', 'StateId'], ['City', 'CityId'], ['Pincode', 'Pincode'],
        ['Ownership', 'OwnershipType'], ['Category', 'BusinessCategory'], ['Incorporation Date', 'IncorporationDate'], ['Website', 'WebsiteUrl']];
        var h = '<dl class="row cmp-review">';
        items.forEach(function (x) {
            var v = txt(x[1]); h += '<div class="col-md-4"><dt>' + x[0] + '</dt><dd></dd></div>';
        });
        h += '</dl>';
        var box = document.getElementById('wzReview'); box.innerHTML = h;
        var dds = box.querySelectorAll('dd');
        items.forEach(function (x, k) { dds[k].textContent = txt(x[1]) || '-'; });   // textContent: no HTML injection
        var lf = fld('LogoFile'), rm = fld('RemoveLogo');
        var note = (lf && lf.files.length) ? 'New logo: ' + lf.files[0].name : (rm && rm.value === 'true') ? 'Logo will be removed' : '';
        document.getElementById('wzLogoNote').textContent = note;
    }
    function cascade(sel, url, param, target, ph) {
        form.querySelector(sel).addEventListener('change', function () {
            var t = form.querySelector(target), v = this.value;
            t.innerHTML = '<option value="">' + ph + '</option>';
            if (target === '#StateId') form.querySelector('#CityId').innerHTML = '<option value="">-- Select City --</option>';
            if (!v) return;
            fetch(url + '?' + param + '=' + encodeURIComponent(v), { headers: { 'Accept': 'application/json' } })
                .then(function (r) { if (!r.ok) throw 0; return r.json(); })
                .then(function (list) {
                    list.forEach(function (o) { var op = document.createElement('option'); op.value = o.value; op.textContent = o.text; t.appendChild(op); });
                }).catch(function () { setErr(t.name, 'Could not load list. Try again.'); });
        });
    }
    function logo() {
        var inp = fld('LogoFile'), prev = document.getElementById('logoPrev'), rm = fld('RemoveLogo'), orig = prev.innerHTML;
        var origHasImg = !!prev.querySelector('img');
        inp.addEventListener('change', function () {
            if (!inp.files.length) return;
            if (!check(0)) { inp.value = ''; return; }
            var rd = new FileReader();
            rd.onload = function (e) { prev.innerHTML = '<img alt="Logo preview" src="' + e.target.result + '"/>'; rm.value = 'false'; };
            rd.readAsDataURL(inp.files[0]);
        });
        document.getElementById('logoRemove').addEventListener('click', function () {
            inp.value = ''; rm.value = 'true'; setErr('LogoFile', '');
            prev.innerHTML = '<span>No logo</span>';
        });
        document.getElementById('logoReset').addEventListener('click', function () {
            inp.value = ''; rm.value = 'false'; prev.innerHTML = orig;
        });
    }
    function init() {
        form = document.getElementById('cmpForm');
        panes = Array.prototype.slice.call(form.querySelectorAll('.cmp-pane'));
        steps = Array.prototype.slice.call(document.querySelectorAll('.cmp-step'));
        steps.forEach(function (s, k) {
            s.addEventListener('click', function () {
                if (k <= cur) return show(k);
                for (var i = cur; i < k; i++) if (!check(i)) return show(i);
                show(k);
            });
        });
        document.getElementById('wzNext').addEventListener('click', function () { if (check(cur)) { steps[cur].classList.add('done'); show(cur + 1); } });
        document.getElementById('wzPrev').addEventListener('click', function () { show(cur - 1); });
        form.addEventListener('submit', function (e) {
            for (var i = 0; i < panes.length - 1; i++) if (!check(i)) { e.preventDefault(); show(i); return; }
            var b = document.getElementById('wzSave'); b.disabled = true; b.textContent = 'Saving...';   // double-submit guard
        });
        ['GSTNumber', 'PANNumber', 'CINNumber'].forEach(function (n) { var e = fld(n); if (e) e.addEventListener('input', function () { this.value = this.value.toUpperCase(); }); });
        var u = form.dataset;
        cascade('#CountryId', u.statesUrl, 'countryId', '#StateId', '-- Select State --');
        cascade('#StateId', u.citiesUrl, 'stateId', '#CityId', '-- Select City --');
        logo();
        // jump to first step that holds a server-side error
        var bad = form.querySelector('.field-validation-error, .input-validation-error');
        var start = 0;
        if (bad) { var p = bad.closest('.cmp-pane'); start = Math.max(0, panes.indexOf(p)); }
        show(start);
    }
    return { init: init };
})();
