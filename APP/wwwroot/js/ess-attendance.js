/* ESS Attendance Calendar: loads one month from EssAttendance/CalendarData (own record only - the server resolves the employee). */
(function () {
    'use strict';
    var root = document.getElementById('eac');
    if (!root) return;
    var URLS = { data: root.dataset.url, trend: root.dataset.trend, reg: root.dataset.regularize };
    // HR portal: the calendar belongs to a chosen employee (the server re-checks permission) and has no apply actions unless it is the viewer's own.
    var EMP = root.dataset.employee ? 'employeeId=' + encodeURIComponent(root.dataset.employee) : '';
    var READONLY = root.dataset.readonly === '1';
    // key -> [label, css class, short code]
    var STATUS = {
        Present: ['Present', 's-present', 'P'], WorkFromHome: ['Work From Home', 's-wfh', 'WFH'], OnDuty: ['On Duty', 's-present', 'OD'], Overtime: ['Overtime', 's-present', 'OT'], CompOff: ['Comp Off', 's-present', 'CO'],
        Late: ['Late', 's-late', 'LT'], EarlyExit: ['Early Exit', 's-late', 'EE'], HalfDay: ['Half Day', 's-half', 'HD'], Absent: ['Absent', 's-absent', 'A'], MissPunch: ['Missing Punch', 's-absent', 'MP'],
        Leave: ['Leave', 's-leave', 'LV'], WeekOff: ['Weekly Off', 's-weekoff', 'WO'], Holiday: ['Holiday', 's-holiday', 'H'], None: ['', 's-none', '']
    };
    var LEGEND = [['s-present', 'P', 'Present'], ['s-absent', 'A', 'Absent'], ['s-half', 'HD', 'Half Day'], ['s-leave', 'LV', 'Leave'], ['s-weekoff', 'WO', 'Weekly Off'], ['s-holiday', 'H', 'Holiday'],
        ['s-wfh', 'WFH', 'Work From Home'], ['f-ot', 'OT', 'Overtime'], ['s-late', 'LT', 'Late Arrival'], ['f-miss', 'MP', 'Missing Punch'], ['f-pend', 'PR', 'Pending Regularization'], ['f-reg', 'R', 'Regularized']];
    var ICONS = {
        ok: '<path d="M22 11.08V12a10 10 0 1 1-5.93-9.14"/><polyline points="22 4 12 14.01 9 11.01"/>',
        bad: '<circle cx="12" cy="12" r="10"/><line x1="15" y1="9" x2="9" y2="15"/><line x1="9" y1="9" x2="15" y2="15"/>',
        leave: '<circle cx="12" cy="12" r="4"/><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4"/>',
        off: '<path d="M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z"/>',
        hol: '<polygon points="12 2 15.09 8.26 22 9.27 17 14.14 18.18 21.02 12 17.77 5.82 21.02 7 14.14 2 9.27 8.91 8.26 12 2"/>',
        late: '<circle cx="12" cy="12" r="10"/><polyline points="12 6 12 12 16 14"/>',
        ot: '<polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"/>',
        pct: '<line x1="19" y1="5" x2="5" y2="19"/><circle cx="6.5" cy="6.5" r="2.5"/><circle cx="17.5" cy="17.5" r="2.5"/>'
    };
    var state = { y: 0, m: 0, view: 'month', sel: null, data: null, tab: 'overview', filter: '' };

    function $(id) { return document.getElementById(id); }
    function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
    function hrs(h) { h = Number(h) || 0; var m = Math.round(h * 60); return String(Math.floor(m / 60)).padStart(2, '0') + ':' + String(m % 60).padStart(2, '0'); }
    function st(s) { return STATUS[s] || [s, 's-none', String(s || '').slice(0, 2).toUpperCase()]; }
    function tag(s, cls) { var x = st(s); return '<span class="eac-tag ' + (cls || x[1]) + '" title="' + esc(x[0]) + '"><span class="code" aria-hidden="true">' + esc(x[2]) + '</span><span class="full">' + esc(x[0]) + '</span></span>'; }
    function pad(n) { return String(n).padStart(2, '0'); }
    function iso(dt) { return dt.getFullYear() + '-' + pad(dt.getMonth() + 1) + '-' + pad(dt.getDate()); }
    function parse(s) { return new Date(s + 'T00:00:00'); }

    function load(y, m, after) {
        $('eac-grid').setAttribute('aria-busy', 'true');
        $('eac-grid').style.opacity = state.data ? '.55' : '';
        $('eac-error').hidden = true;
        fetch(URLS.data + '?' + (EMP ? EMP + '&' : '') + 'year=' + y + '&month=' + m, { credentials: 'same-origin', headers: { Accept: 'application/json' } })
            .then(function (r) { if (!r.ok) throw new Error('Could not load attendance (' + r.status + '). Please try again.'); return r.json(); })
            .then(function (d) {
                state.data = d; state.y = d.year; state.m = d.month;
                var days = d.days || [];
                var keep = state.sel && days.some(function (x) { return x.date === state.sel; });
                if (!keep) { var t = days.filter(function (x) { return x.date === d.today; })[0]; state.sel = (t || days[0] || {}).date || null; }
                render();
                if (after) after();
            })
            .catch(function (e) { $('eac-error').textContent = e.message; $('eac-error').hidden = false; $('eac-grid').innerHTML = '<div class="ess-empty">Attendance could not be loaded.</div>'; })
            .then(function () { $('eac-grid').setAttribute('aria-busy', 'false'); $('eac-grid').style.opacity = ''; });
    }

    function kpi(l, v, c, ic) { return '<div class="eac-kpi ' + c + '"><span class="ic" aria-hidden="true"><svg viewBox="0 0 24 24">' + ICONS[ic] + '</svg></span><div class="tx"><div class="l">' + l + '</div><div class="v">' + v + '</div></div></div>'; }
    function renderKpis(d) {
        if (!d.hasEmployee) { $('eac-kpis').innerHTML = '<div class="alert alert-warning" style="grid-column:1/-1;margin:0">Your login is not linked to an employee record. Please contact HR.</div>'; return; }
        var k = d.kpis;
        $('eac-kpis').innerHTML = kpi('Present Days', k.presentDays, 'k-ok', 'ok') + kpi('Absent Days', k.absentDays, 'k-bad', 'bad') + kpi('Leave Days', k.leaveDays, 'k-info', 'leave') +
            kpi('Weekly Off', k.weekOffDays, 'k-mute', 'off') + kpi('Holidays', k.holidays, 'k-purple', 'hol') + kpi('Late Arrivals', k.lateArrivals, 'k-warn', 'late') +
            kpi('Overtime', hrs(k.overtimeHours) + ' h', 'k-orange', 'ot') + kpi('Attendance %', Number(k.attendancePercent).toFixed(1) + '%', 'k-info', 'pct');
        $('eac-kpis').setAttribute('aria-busy', 'false');
    }

    function isPendingReg(x) { return x.regularizationStatus === 'Pending' || x.regularizationStatus === 'Returned'; }
    function matches(x) {
        switch (state.filter) {
            case '': return true;
            case 'present': return ['Present', 'WorkFromHome', 'OnDuty', 'Overtime', 'CompOff', 'Late'].indexOf(x.status) >= 0;
            case 'absent': return x.status === 'Absent';
            case 'half': return x.status === 'HalfDay';
            case 'leave': return x.status === 'Leave';
            case 'weekoff': return x.status === 'WeekOff';
            case 'holiday': return x.status === 'Holiday';
            case 'wfh': return x.status === 'WorkFromHome';
            case 'ot': return Number(x.overtimeHours) > 0 || x.status === 'Overtime';
            case 'late': return !!x.isLate;
            case 'missing': return !!x.missingPunch;
            case 'pending': return isPendingReg(x);
        }
        return true;
    }

    function cell(x, today) {
        var key = x.isLate && x.status === 'Present' ? 'Late' : x.status, s = st(key), flags = '';
        if (x.missingPunch) flags += '<span class="eac-flag f-miss" title="Missing punch">MP</span>';
        if (isPendingReg(x)) flags += '<span class="eac-flag f-pend" title="Regularization ' + esc(x.regularizationStatus) + '">PR</span>';
        else if (x.isRegularized) flags += '<span class="eac-flag f-reg" title="Regularized">R</span>';
        var times = (x.firstIn || x.lastOut) ? '<span class="t">IN ' + esc(x.firstIn || '--:--') + ' OUT ' + esc(x.lastOut || '--:--') + '</span>' : '';
        var ot = Number(x.overtimeHours) > 0 ? '<span class="ot" title="Overtime">OT ' + hrs(x.overtimeHours) + '</span>' : (x.status === 'Overtime' ? '<span class="ot" title="Overtime">OT</span>' : '');
        var wd = parse(x.date).getDay();
        var aria = parse(x.date).toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long' }) + (s[0] ? ', ' + s[0] : '') + (x.isLate ? ', late arrival' : '') + (x.missingPunch ? ', missing punch' : '');
        var cls = 'eac-cell' + (x.date === state.sel ? ' sel' : '') + (x.date === today ? ' today' : '') + (x.status === 'None' ? ' future' : '') + (matches(x) ? '' : ' dim');
        return '<button type="button" class="' + cls + '" data-date="' + x.date + '" aria-label="' + esc(aria) + '" aria-pressed="' + (x.date === state.sel) + '" tabindex="' + (x.date === state.sel ? 0 : -1) + '">' +
            '<span class="top"><span class="d' + (wd === 0 ? ' red' : '') + '"><span>' + x.day + '</span></span><span class="eac-flags">' + flags + '</span></span>' +
            (s[0] ? tag(key) : '') + times + ot + '</button>';
    }

    function renderGrid(d) {
        var days = d.days || [];
        $('eac-title').textContent = d.monthName || '';
        if (!days.length) { $('eac-grid').innerHTML = '<div class="ess-empty">No attendance data for this month.</div>'; return; }
        var html = '<div class="eac-grid' + (state.view === 'week' ? ' eac-week' : '') + '" role="group" aria-label="' + esc(d.monthName) + '">';
        ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'].forEach(function (n, i) { html += '<div class="eac-dow' + (i === 0 ? ' sun' : i === 6 ? ' sat' : '') + '">' + n + '</div>'; });
        var list = days, lead = parse(days[0].date).getDay();
        if (state.view === 'week') {
            var idx = Math.max(0, days.findIndex(function (x) { return x.date === state.sel; }));
            var start = idx - parse(days[idx].date).getDay();
            lead = 0; list = [];
            for (var i = 0; i < 7; i++) { var j = start + i; list.push(j >= 0 && j < days.length ? days[j] : null); }
        }
        for (var b = 0; b < lead; b++) html += '<div class="eac-cell blank" aria-hidden="true"></div>';
        list.forEach(function (x) { html += x ? cell(x, d.today) : '<div class="eac-cell blank" aria-hidden="true"></div>'; });
        $('eac-grid').innerHTML = html + '</div>';
    }

    function renderInsights(d) {
        var i = d.insights || {};
        function r(k, v) { return '<div class="r"><dt>' + k + '</dt><dd>' + v + '</dd></div>'; }
        $('eac-ins-month').textContent = d.monthName || '';
        $('eac-insights').innerHTML = '<dl class="eac-ins">' + r('Working Days', i.workingDays) + r('Total Working Hours', hrs(i.totalWorkingHours)) + r('Avg. Daily Hours', hrs(i.avgDailyHours)) +
            r('Late Arrival (Days)', i.lateDays) + r('Early Departure (Days)', i.earlyDepartureDays) + r('Overtime Hours', hrs(i.overtimeHours)) +
            r('Missing Punch (Days)', i.missingPunchDays) + r('Pending Regularization', i.pendingRegularization) + '</dl>';
    }

    function renderDetail() {
        var d = state.data, x = d && (d.days || []).filter(function (r) { return r.date === state.sel; })[0], box = $('eac-detail');
        if (!x) { box.innerHTML = '<header><h5>Attendance Details</h5></header><div class="body"><div class="ess-empty">Select a day to see its details.</div></div>'; return; }
        var key = x.status, s = st(key), dt = parse(x.date);
        var title = dt.toLocaleDateString('en-GB', { weekday: 'short', day: '2-digit', month: 'short', year: 'numeric' });
        function row(k, v, wide) { return '<div class="r' + (wide ? ' wide' : '') + '"><dt>' + k + '</dt><dd>' + v + '</dd></div>'; }
        var late = x.isLate && x.lateMinutes ? '<span class="eac-tag s-late">Late (' + hrs(x.lateMinutes / 60) + ')</span>' : '';
        var body;
        if (state.tab === 'punches') {
            var items = '';
            if (x.originalFirstIn || x.originalLastOut) items += '<li><i class="miss"></i><div>Original punches<small>IN ' + esc(x.originalFirstIn || '--:--') + ' &middot; OUT ' + esc(x.originalLastOut || '--:--') + '</small></div></li>';
            items += '<li><i' + (x.firstIn ? '' : ' class="miss"') + '></i><div>First IN &mdash; <b>' + esc(x.firstIn || 'Missing') + '</b> ' + late + '<small>' + esc(x.shiftTime ? 'Shift ' + x.shiftTime : '') + '</small></div></li>';
            items += '<li><i class="' + (x.lastOut ? 'out' : 'miss') + '"></i><div>Last OUT &mdash; <b>' + esc(x.lastOut || 'Missing') + '</b>' + (x.isEarlyExit ? ' <span class="eac-tag s-late">Early exit</span>' : '') + '</div></li>';
            body = (x.firstIn || x.lastOut ? '' : '') + '<ul class="eac-timeline">' + items + '</ul><dl class="eac-info" style="margin-top:8px">' + row('Break Duration', hrs(x.breakHours)) + row('Net Working Hours', hrs(x.workingHours)) + '</dl>' +
                (x.missingPunch ? '<p class="eac-note">A punch is missing for this day. You can request a correction.</p>' : '');
        } else if (state.tab === 'reg') {
            body = '<dl class="eac-info">' + row('Request No.', esc(x.regularizationRequestNo || 'None')) + row('Status', esc(x.regularizationStatus || (x.isRegularized ? 'Regularized' : '-'))) +
                row('Can Regularize', x.canRegularize ? 'Yes' : 'No') + '</dl>' + (x.canRegularize ? '' : '<p class="eac-note">Regularization is not available for this day.</p>');
        } else if (state.tab === 'history') {
            body = x.regularizationRequestNo || x.isRegularized
                ? '<dl class="eac-info">' + row('Request No.', esc(x.regularizationRequestNo || '-')) + row('Status', esc(x.regularizationStatus || 'Regularized')) +
                    row('Original IN / OUT', esc(x.originalFirstIn || '-') + ' / ' + esc(x.originalLastOut || '-')) + row('Current IN / OUT', esc(x.firstIn || '-') + ' / ' + esc(x.lastOut || '-')) + '</dl>'
                : '<div class="ess-empty">No regularization history for this day.</div>';
        } else {
            body = '<dl class="eac-info">' + row('Shift', esc(x.shiftName || '-')) + row('Break Duration', hrs(x.breakHours)) + row('Shift Time', esc(x.shiftTime || '-')) + row('Net Working Hours', hrs(x.workingHours)) +
                row('First IN', esc(x.firstIn || '-') + ' ' + late) + row('Overtime', hrs(x.overtimeHours)) + row('Last OUT', esc(x.lastOut || '-')) + row('Status', tag(key)) +
                row('Remarks', esc(x.remarks || '-'), true) + '</dl>';
        }
        var acts = '';
        if (x.canRegularize && !READONLY) acts += '<a class="btn bg-primary" href="' + URLS.reg + '?date=' + x.date + '">Apply Regularization</a>';
        if (x.missingPunch && x.canRegularize && !READONLY) acts += '<a class="btn btn-default" href="' + URLS.reg + '?date=' + x.date + '">Report Missing Punch</a>';
        function tab(id, label) { return '<button type="button" role="tab" data-tab="' + id + '" class="' + (state.tab === id ? 'on' : '') + '" aria-selected="' + (state.tab === id) + '">' + label + '</button>'; }
        box.innerHTML = '<header><h5>Attendance Details</h5></header><div class="body"><div class="eac-dhead"><b>' + esc(title) + '</b>' + (s[0] ? tag(key) : '') + '</div>' +
            '<div class="eac-tabs" role="tablist">' + tab('overview', 'Overview') + tab('punches', 'Punch Timeline') + tab('reg', 'Regularization') + tab('history', 'History') + '</div>' +
            body + (acts ? '<div class="eac-actions">' + acts + '</div>' : '') + '</div>';
    }

    function renderTrend(points) {
        if (!points || !points.length) { $('eac-trend').innerHTML = '<div class="ess-empty">No data.</div>'; return; }
        var W = 330, H = 160, pad2 = 22, bw = 24, max = Math.max.apply(null, points.map(function (p) { return p.presentDays; }).concat([1]));
        var gap = (W - pad2 * 2 - points.length * bw) / (points.length + 1), out = '', line = '';
        points.forEach(function (p, i) {
            var x = pad2 + gap + i * (bw + gap), h = Math.round((p.presentDays / max) * (H - 62)), y = H - 22 - h, py = 18 + (100 - Math.min(100, p.percent)) / 100 * (H - 62);
            out += '<rect x="' + x + '" y="' + y + '" width="' + bw + '" height="' + h + '" rx="4" fill="#22c55e"/><text x="' + (x + bw / 2) + '" y="' + (y + 12) + '" font-size="10" font-weight="600" text-anchor="middle" fill="#fff">' + p.presentDays + '</text>' +
                '<text x="' + (x + bw / 2) + '" y="' + (H - 7) + '" font-size="10" text-anchor="middle" fill="#64748b">' + esc(p.label) + '</text>' +
                '<circle cx="' + (x + bw / 2) + '" cy="' + py + '" r="3.2" fill="#2563eb"/><text x="' + (x + bw / 2) + '" y="' + (py - 6) + '" font-size="9" text-anchor="middle" fill="#1d4ed8">' + Math.round(p.percent) + '%</text>';
            line += (i ? ' L' : 'M') + (x + bw / 2) + ' ' + py;
        });
        $('eac-trend').innerHTML = '<svg class="eac-trend-svg" viewBox="0 0 ' + W + ' ' + H + '" role="img" aria-label="Attendance percentage and present days for the last 6 months"><path d="' + line + '" fill="none" stroke="#2563eb" stroke-width="1.5"/>' + out + '</svg>' +
            '<div class="eac-trend-legend"><span style="color:#2563eb">&#9679;</span> Attendance % &nbsp; <span style="color:#22c55e">&#9632;</span> Present days</div>';
    }

    function render() {
        var d = state.data; if (!d) return;
        $('eac-month').value = d.year + '-' + pad(d.month);
        renderKpis(d); renderGrid(d); renderInsights(d); renderDetail();
        root.classList.toggle('eac-day-only', state.view === 'day');
    }

    function select(date, focus) {
        state.sel = date; state.tab = 'overview';
        if (state.view === 'week') renderGrid(state.data); else renderGrid(state.data);
        renderDetail();
        if (focus) { var c = root.querySelector('.eac-cell.sel'); if (c) c.focus(); }
    }
    function moveDay(n, focus) {
        if (!state.sel) return;
        var dt = parse(state.sel); dt.setDate(dt.getDate() + n);
        var target = iso(dt);
        if ((state.data.days || []).some(function (x) { return x.date === target; })) { select(target, focus); return; }
        state.sel = target; state.tab = 'overview';
        load(dt.getFullYear(), dt.getMonth() + 1, function () { if (focus) { var c = root.querySelector('.eac-cell.sel'); if (c) c.focus(); } });
    }
    function step(n) {
        if (state.view === 'day') { moveDay(n, false); return; }
        var dt = new Date(state.y, state.m - 1 + n, 1); state.sel = null; load(dt.getFullYear(), dt.getMonth() + 1);
    }
    function goToday() {
        var t = new Date(); state.sel = iso(t); state.tab = 'overview';
        if (state.data && state.y === t.getFullYear() && state.m === t.getMonth() + 1) { select(state.sel, false); render(); } else load(t.getFullYear(), t.getMonth() + 1);
    }

    function csv() {
        var d = state.data; if (!d) return;
        var rows = [['Date', 'Day', 'Status', 'First In', 'Last Out', 'Working Hours', 'Overtime Hours', 'Late', 'Missing Punch', 'Regularization']];
        (d.days || []).forEach(function (x) { rows.push([x.date, x.weekday, x.status, x.firstIn || '', x.lastOut || '', hrs(x.workingHours), hrs(x.overtimeHours), x.isLate ? 'Yes' : '', x.missingPunch ? 'Yes' : '', x.regularizationStatus || '']); });
        var text = rows.map(function (r) { return r.map(function (c) { return '"' + String(c).replace(/"/g, '""') + '"'; }).join(','); }).join('\r\n');
        var a = document.createElement('a'); a.href = URL.createObjectURL(new Blob(['\ufeff' + text], { type: 'text/csv;charset=utf-8' }));
        a.download = 'attendance-' + d.year + '-' + pad(d.month) + '.csv'; document.body.appendChild(a); a.click(); a.remove();
    }

    $('eac-legend').innerHTML = '<b>Attendance Legend:</b>' + LEGEND.map(function (l) { return '<span><span class="eac-' + (l[0].charAt(0) === 'f' ? 'flag ' : 'tag ') + l[0] + '">' + l[1] + '</span>' + l[2] + '</span>'; }).join('');
    $('eac-prev').addEventListener('click', function () { step(-1); });
    $('eac-next').addEventListener('click', function () { step(1); });
    $('eac-today').addEventListener('click', goToday);
    $('eac-month').addEventListener('change', function (e) { var p = e.target.value.split('-'); if (p.length === 2 && p[0]) { state.sel = null; load(+p[0], +p[1]); } });
    $('eac-status').addEventListener('change', function (e) { state.filter = e.target.value; if (state.data) renderGrid(state.data); });
    $('eac-export').addEventListener('click', csv);
    $('eac-print').addEventListener('click', function () { window.print(); });
    root.querySelector('.eac-views').addEventListener('click', function (e) {
        var b = e.target.closest('button[data-view]'); if (!b) return;
        state.view = b.dataset.view;
        root.querySelectorAll('.eac-views button').forEach(function (x) { x.classList.toggle('active', x === b); });
        render();
    });
    $('eac-grid').addEventListener('click', function (e) { var c = e.target.closest('.eac-cell[data-date]'); if (c) select(c.dataset.date, false); });
    $('eac-grid').addEventListener('keydown', function (e) {
        var map = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -7, ArrowDown: 7 };
        if (!(e.key in map)) return;
        e.preventDefault(); moveDay(map[e.key], true);
    });
    $('eac-detail').addEventListener('click', function (e) { var b = e.target.closest('button[data-tab]'); if (!b) return; state.tab = b.dataset.tab; renderDetail(); });

    var now = new Date(); load(now.getFullYear(), now.getMonth() + 1);
    fetch(URLS.trend + (EMP ? '?' + EMP : ''), { credentials: 'same-origin', headers: { Accept: 'application/json' } }).then(function (r) { return r.ok ? r.json() : []; }).then(renderTrend)
        .catch(function () { $('eac-trend').innerHTML = '<div class="ess-empty">Trend not available.</div>'; });
})();
