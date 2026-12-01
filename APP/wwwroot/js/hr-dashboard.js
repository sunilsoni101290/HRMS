/* HRMS dashboard: loads each widget independently from Dashboard/Widget
   (proxy to api/dashboard-insights). A failing or forbidden widget never
   affects the others: errors show a Retry, 403 hides the card. */
(function () {
    'use strict';
    var root = document.getElementById('hrd');
    if (!root) return;
    var WIDGET_URL = root.getAttribute('data-widget-url'), BASE = root.getAttribute('data-base') || '/';
    var charts = {}, actsPage = 1;
    var PALETTE = ['#1677F2', '#16a34a', '#f59e0b', '#7c3aed', '#0891b2', '#e11d74', '#64748b', '#e5484d'];

    function camel(o) {
        if (Array.isArray(o)) return o.map(camel);
        if (o && typeof o === 'object') { var r = {}; Object.keys(o).forEach(function (k) { r[k.charAt(0).toLowerCase() + k.slice(1)] = camel(o[k]); }); return r; }
        return o;
    }
    function esc(s) { var d = document.createElement('div'); d.textContent = s == null ? '' : String(s); return d.innerHTML; }
    function q(id) { return document.getElementById(id); }
    function card(el) { return el.closest('[data-widget]'); }
    function path(p) { return (BASE.replace(/\/$/, '')) + (p && p.charAt(0) === '/' ? p : '/' + (p || '')); }
    function initials(n) { var p = String(n || '?').trim().split(/\s+/); return (p[0].charAt(0) + (p.length > 1 ? p[p.length - 1].charAt(0) : '')).toUpperCase(); }
    function avatar(name, photo) {
        return '<span class="hrd-avatar">' + (photo ? '<img src="' + esc(photo) + '" alt="" onerror="this.remove()">' : '') + (photo ? '' : esc(initials(name))) + '</span>';
    }

    function fetchWidget(name, params) {
        var qs = $.param(params || {});
        return $.ajax({ url: WIDGET_URL + '?name=' + encodeURIComponent(name) + (qs ? '&' + qs : ''), type: 'GET', dataType: 'json', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (d) { return camel(d); });
    }
    function skeleton(el, n) { var h = ''; for (var i = 0; i < (n || 3); i++) h += '<li class="hrd-skel" style="list-style:none"></li>'; el.innerHTML = h; }
    function state(el, html) { el.innerHTML = '<li class="hrd-state" style="list-style:none;display:block">' + html + '</li>'; }

    // Runs one widget: render(data) on success, empty/error/forbidden handled here.
    function run(name, params, target, render, emptyText, isEmpty) {
        var host = card(target);
        if (host) host.hidden = false;
        if (target.tagName === 'UL') skeleton(target, 3);
        fetchWidget(name, params).done(function (d) {
            if (isEmpty && isEmpty(d)) { target.tagName === 'UL' ? state(target, esc(emptyText)) : (target.innerHTML = '<div class="hrd-state">' + esc(emptyText) + '</div>'); return; }
            render(d);
        }).fail(function (x) {
            if (x.status === 403) { if (host) host.hidden = true; return; }
            var msg = x.status === 401 ? 'Your session has expired. Please sign in again.' : 'This widget could not be loaded.';
            var html = esc(msg) + (x.status === 401 ? '' : '<br><button type="button" class="btn-retry">Retry</button>');
            if (target.tagName === 'UL') state(target, html); else target.innerHTML = '<div class="hrd-state">' + html + '</div>';
            var b = target.querySelector('.btn-retry'); if (b) b.onclick = function () { run(name, params, target, render, emptyText, isEmpty); };
        });
    }

    function relTime(iso) {
        if (!iso) return '';
        var s = String(iso); if (!/[zZ]|[+-]\d\d:?\d\d$/.test(s)) s += 'Z';      // API sends UTC
        var d = new Date(s); if (isNaN(d)) return '';
        var sec = Math.max(0, Math.round((Date.now() - d.getTime()) / 1000));
        if (sec < 60) return 'Just now';
        var m = Math.round(sec / 60); if (m < 60) return m + (m === 1 ? ' minute ago' : ' minutes ago');
        var h = Math.round(m / 60); if (h < 24) return h + (h === 1 ? ' hour ago' : ' hours ago');
        var dd = Math.round(h / 24); if (dd < 30) return dd + (dd === 1 ? ' day ago' : ' days ago');
        return d.toLocaleDateString();
    }
    function fmtDate(iso) { var d = new Date(iso); return isNaN(d) ? '' : d.toLocaleDateString(undefined, { day: '2-digit', month: 'short' }); }

    // ---------------- clock ----------------
    function tick() {
        var n = new Date();
        q('hrdDate').textContent = n.toLocaleDateString(undefined, { weekday: 'long', day: '2-digit', month: 'long', year: 'numeric' });
        q('hrdTime').textContent = n.toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' });
    }
    tick(); setInterval(tick, 30000);

    // ---------------- KPIs ----------------
    var KPI_STYLE = { total: ['blue', 'bi-person-fill'], active: ['green', 'bi-person-check-fill'], joiners: ['violet', 'bi-person-plus-fill'], resigned: ['red', 'bi-person-dash-fill'],
                      present: ['teal', 'bi-check-lg'], absent: ['orange', 'bi-x-lg'], onleave: ['violet', 'bi-calendar2-week'], pending: ['pink', 'bi-hourglass-split'] };
    // Empty KPIs mean the API answered but no metric feature is viewable.
    // Ask the diagnostics endpoint WHY so the message is specific, not generic.
    function showNoAccess(body) {
        var shell = function (inner) { body.innerHTML = '<div class="hrd-card" style="grid-column:1/-1"><div class="hrd-state">' + inner + '</div></div>'; };
        shell('No dashboard metrics are available for your account.<br><small>Checking your access&hellip;</small>');
        $.ajax({ url: WIDGET_URL.replace(/Widget$/i, 'Access'), type: 'GET', dataType: 'json' }).done(function (d) {
            var feats = (d && (d.features || d.Features)) || [];
            var roles = (d && (d.activeRoles || d.ActiveRoles)) || [];
            if (!roles.length) { shell('No dashboard metrics are available.<br><small>Your account has no active role. Ask an administrator to assign one.</small>'); return; }
            var denied = feats.filter(function (f) { return !(f.allowed != null ? f.allowed : f.Allowed); });
            var li = denied.slice(0, 6).map(function (f) { return '<li><b>' + esc(f.feature || f.Feature) + '</b>: ' + esc(f.reason || f.Reason) + '</li>'; }).join('');
            shell('No dashboard metrics are available for your account.<br><small>Roles: ' + esc(roles.join(', ')) + '. Metrics need View permission on Employee, Attendance or Leave Application.</small><ul style="text-align:left;display:inline-block;margin-top:8px;font-size:12px">' + li + '</ul>');
        }).fail(function () { shell('No dashboard metrics are available for your account.'); });
    }

    function loadKpis() {
        var body = q('hrdKpisBody'), sec = q('hrdKpis');
        body.innerHTML = new Array(9).join('<div class="hrd-kpi"><div class="hrd-skel" style="width:100%;height:46px"></div></div>');
        fetchWidget('kpis').done(function (d) {
            var cards = d.cards || [];
            if (!cards.length) { showNoAccess(body); return; }
            body.innerHTML = cards.map(function (c) {
                var st = KPI_STYLE[c.key] || ['blue', 'bi-bar-chart'];
                var t = '';
                if (c.trendPercent != null) {
                    var up = c.trendPercent > 0, dn = c.trendPercent < 0;
                    // For resigned/absent an increase is not "good", but colour only encodes direction.
                    t = '<span class="hrd-trend ' + (up ? 'up' : dn ? 'down' : 'flat') + '">' + (up ? '&uarr; +' : dn ? '&darr; ' : '') + c.trendPercent + '%<small>' + esc(c.trendLabel || '') + '</small></span>';
                }
                var tag = c.url ? 'a href="' + esc(path(c.url)) + '"' : 'div';
                return '<' + tag + ' class="hrd-kpi"><span class="hrd-ico ' + st[0] + '"><i class="bi ' + st[1] + '"></i></span>' +
                    '<span class="hrd-kpi-body"><span class="hrd-kpi-value">' + Number(c.value).toLocaleString() + '</span><br><span class="hrd-kpi-label">' + esc(c.label) + '</span>' +
                    (c.note ? '<br><span class="hrd-kpi-note">' + esc(c.note) + '</span>' : '') + (t ? '<br>' + t : '') + '</span></' + (c.url ? 'a' : 'div') + '>';
            }).join('');
        }).fail(function (x) {
            body.innerHTML = '<div class="hrd-card" style="grid-column:1/-1"><div class="hrd-state">' + (x.status === 401 ? 'Your session has expired. Please sign in again.' : 'Metrics could not be loaded.<br><button type="button" class="btn-retry">Retry</button>') + '</div></div>';
            var b = body.querySelector('.btn-retry'); if (b) b.onclick = loadKpis;
        });
    }

    // ---------------- charts ----------------
    function chartTarget(id) { return q(id).parentElement; }
    function drawChart(id, cfg) {
        if (charts[id]) charts[id].destroy();
        var host = chartTarget(id);
        host.innerHTML = '<canvas id="' + id + '"></canvas>' + (host.querySelector('.hrd-center') ? '' : '');
        charts[id] = new Chart(q(id), cfg);
    }
    function loadTrend(year) {
        var host = chartTarget('hrdTrend'), keep = host.innerHTML;
        host.innerHTML = '<div class="hrd-skel" style="height:200px"></div>';
        fetchWidget('employee-trend', year ? { year: year } : {}).done(function (d) {
            var sel = q('hrdYear');
            if (!sel.options.length || sel.getAttribute('data-ready') !== '1') {
                sel.innerHTML = (d.availableYears || [d.year]).map(function (y) { return '<option>' + y + '</option>'; }).join(''); sel.setAttribute('data-ready', '1');
            }
            sel.value = d.year;
            var pts = d.points || [];
            if (!pts.some(function (p) { return p.total != null && (p.total > 0 || p.newJoiners > 0); })) { host.innerHTML = '<div class="hrd-state">No employee data for ' + d.year + '.</div>'; return; }
            host.innerHTML = '<canvas id="hrdTrend" role="img" aria-label="Employee trend by month"></canvas>';
            if (charts.hrdTrend) charts.hrdTrend.destroy();
            var ds = function (label, key, color) { return { label: label, data: pts.map(function (p) { return p[key]; }), backgroundColor: color, borderRadius: 3, maxBarThickness: 14 }; };
            charts.hrdTrend = new Chart(q('hrdTrend'), { type: 'bar',
                data: { labels: pts.map(function (p) { return p.label; }), datasets: [ds('Total', 'total', '#1677F2'), ds('Active', 'active', '#22c55e'), ds('New Joiners', 'newJoiners', '#8b5cf6'), ds('Resigned', 'resigned', '#ef4444')] },
                options: { responsive: true, maintainAspectRatio: false, interaction: { mode: 'index', intersect: false },
                    plugins: { legend: { position: 'top', labels: { usePointStyle: true, boxWidth: 8 } } }, scales: { y: { beginAtZero: true, ticks: { precision: 0 } }, x: { grid: { display: false } } } } });
        }).fail(function (x) {
            if (x.status === 403) { card(host).hidden = true; return; }
            host.innerHTML = '<div class="hrd-state">This widget could not be loaded.<br><button type="button" class="btn-retry">Retry</button></div>';
            host.querySelector('.btn-retry').onclick = function () { loadTrend(year); };
        });
    }
    q('hrdYear').addEventListener('change', function () { loadTrend(this.value); });

    function loadDepts() {
        var host = chartTarget('hrdDept'), legend = q('hrdDeptLegend');
        legend.innerHTML = '<div class="hrd-skel" style="width:100%"></div>';
        fetchWidget('departments').done(function (d) {
            var s = d.slices || [];
            q('hrdDeptTotal').textContent = d.total;
            if (!s.length) { legend.innerHTML = '<div class="hrd-state">No employees assigned yet.</div>'; if (charts.hrdDept) { charts.hrdDept.destroy(); delete charts.hrdDept; } return; }
            legend.innerHTML = s.map(function (x, i) {
                return '<div><span class="dot" style="background:' + PALETTE[i % PALETTE.length] + '"></span><span>' + esc(x.name) + '</span><span class="n">' + x.count + '</span><span class="p">(' + x.percent + '%)</span></div>';
            }).join('');
            if (charts.hrdDept) charts.hrdDept.destroy();
            charts.hrdDept = new Chart(q('hrdDept'), { type: 'doughnut',
                data: { labels: s.map(function (x) { return x.name; }), datasets: [{ data: s.map(function (x) { return x.count; }), backgroundColor: s.map(function (x, i) { return PALETTE[i % PALETTE.length]; }), borderWidth: 2 }] },
                options: { responsive: true, maintainAspectRatio: false, cutout: '66%', plugins: { legend: { display: false } } } });
        }).fail(function (x) {
            if (x.status === 403) { card(host).hidden = true; return; }
            legend.innerHTML = '<div class="hrd-state">This widget could not be loaded.<br><button type="button" class="btn-retry">Retry</button></div>';
            legend.querySelector('.btn-retry').onclick = loadDepts;
        });
    }

    function range(v) {
        var t = new Date(); t.setHours(0, 0, 0, 0);
        var mon = new Date(t); mon.setDate(t.getDate() - ((t.getDay() + 6) % 7));
        function iso(d) { return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0'); }
        var f, e;
        if (v === 'lastweek') { f = new Date(mon); f.setDate(f.getDate() - 7); e = new Date(f); e.setDate(e.getDate() + 6); }
        else if (v === 'last7') { e = t; f = new Date(t); f.setDate(f.getDate() - 6); }
        else if (v === 'thismonth') { f = new Date(t.getFullYear(), t.getMonth(), 1); e = new Date(t.getFullYear(), t.getMonth() + 1, 0); }
        else { f = mon; e = new Date(mon); e.setDate(e.getDate() + 6); }
        return { from: iso(f), to: iso(e) };
    }
    function loadAttendance() {
        var host = chartTarget('hrdAtt');
        host.innerHTML = '<div class="hrd-skel" style="height:200px"></div>';
        fetchWidget('attendance', range(q('hrdRange').value)).done(function (d) {
            var days = d.days || [];
            if (!days.some(function (x) { return x.present || x.absent || x.onLeave; })) { host.innerHTML = '<div class="hrd-state">No attendance data for this period.</div>'; return; }
            host.innerHTML = '<canvas id="hrdAtt" role="img" aria-label="Attendance overview"></canvas>';
            if (charts.hrdAtt) charts.hrdAtt.destroy();
            var ds = function (label, key, color, fill) { return { label: label, data: days.map(function (x) { return x[key]; }), borderColor: color, backgroundColor: fill, fill: fill ? true : false, tension: .35, pointRadius: 3 }; };
            charts.hrdAtt = new Chart(q('hrdAtt'), { type: 'line',
                data: { labels: days.map(function (x) { return x.label; }), datasets: [ds('Present', 'present', '#16a34a', 'rgba(34,197,94,.15)'), ds('Absent', 'absent', '#e11d74'), ds('On Leave', 'onLeave', '#1677F2')] },
                options: { responsive: true, maintainAspectRatio: false, interaction: { mode: 'index', intersect: false },
                    plugins: { legend: { position: 'top', labels: { usePointStyle: true, boxWidth: 8 } } }, scales: { y: { beginAtZero: true, ticks: { precision: 0 } }, x: { grid: { display: false } } } } });
        }).fail(function (x) {
            if (x.status === 403) { card(host).hidden = true; return; }
            host.innerHTML = '<div class="hrd-state">This widget could not be loaded.<br><button type="button" class="btn-retry">Retry</button></div>';
            host.querySelector('.btn-retry').onclick = loadAttendance;
        });
    }
    q('hrdRange').addEventListener('change', loadAttendance);

    // ---------------- lists ----------------
    var ACT_ICON = { employee: 'bi-person-plus-fill', leave: 'bi-calendar2-check', attendance: 'bi-fingerprint', payroll: 'bi-currency-rupee', rbac: 'bi-shield-check', document: 'bi-file-earmark-arrow-up' };
    function actRow(a) {
        var inner = '<span class="hrd-act-ico ' + esc(a.type) + '"><i class="bi ' + (ACT_ICON[a.type] || 'bi-activity') + '"></i></span>' +
            '<span class="hrd-grow"><div class="t" title="' + esc(a.title) + '">' + esc(a.title) + '</div><div class="s">' + esc(a.module) + '</div></span><span class="hrd-time">' + esc(relTime(a.occurredOn)) + '</span>';
        return '<li>' + (a.url ? '<a href="' + esc(path(a.url)) + '">' + inner + '</a>' : inner) + '</li>';
    }
    function loadActs(append) {
        var ul = q('hrdActs'), more = q('hrdActsMore');
        if (!append) { actsPage = 1; skeleton(ul, 4); }
        fetchWidget('activities', { page: actsPage, pageSize: 6 }).done(function (d) {
            var items = d.items || [];
            if (!append && !items.length) { state(ul, 'No recent activity yet.'); more.hidden = true; return; }
            var html = items.map(actRow).join('');
            if (append) ul.insertAdjacentHTML('beforeend', html); else ul.innerHTML = html;
            more.hidden = !d.hasMore;
        }).fail(function (x) {
            if (x.status === 403) { card(ul).hidden = true; return; }
            if (append) return;
            state(ul, 'This widget could not be loaded.<br><button type="button" class="btn-retry">Retry</button>');
            ul.querySelector('.btn-retry').onclick = function () { loadActs(false); };
        });
    }
    q('hrdActsMore').addEventListener('click', function () { actsPage++; loadActs(true); });

    function loadApprovals() {
        run('pending-approvals', {}, q('hrdApprovals'), function (d) {
            q('hrdApprovals').innerHTML = d.items.map(function (i) {
                return '<li><a href="' + esc(path(i.url)) + '"><span class="hrd-grow"><div class="t">' + esc(i.label) + '</div></span><span class="' + (i.count ? 'hrd-count' : 'hrd-pill') + '">' + i.count + '</span></a></li>';
            }).join('');
        }, 'No approval queues are available for your account.', function (d) { return !d.items || !d.items.length; });
    }
    function loadLeaveToday() {
        run('leave-today', {}, q('hrdLeave'), function (d) {
            q('hrdLeave').innerHTML = d.items.map(function (i) {
                return '<li>' + avatar(i.employeeName, i.photo) + '<span class="hrd-grow"><div class="t">' + esc(i.employeeName) + '</div><div class="s">' + esc(i.leaveType || '') + (i.isHalfDay ? ' (Half day)' : '') + (i.department ? ' &middot; ' + esc(i.department) : '') + '</div></span><span class="hrd-pill">Today</span></li>';
            }).join('') + (d.total > d.items.length ? '<li class="hrd-state" style="display:block;list-style:none">+' + (d.total - d.items.length) + ' more</li>' : '');
        }, 'No one is on leave today.', function (d) { return !d.items || !d.items.length; });
    }
    function loadBirthdays() {
        run('birthdays', { days: 30 }, q('hrdBirthdays'), function (d) {
            q('hrdBirthdays').innerHTML = d.items.map(function (i) {
                var tag = i.daysLeft === 0 ? 'Today' : i.daysLeft === 1 ? 'Tomorrow' : fmtDate(i.date);
                return '<li>' + avatar(i.employeeName, i.photo) + '<span class="hrd-grow"><div class="t">' + esc(i.employeeName) + '</div><div class="s">' + esc(i.department || '') + '</div></span><span class="hrd-pill">' + esc(tag) + '</span></li>';
            }).join('');
        }, 'No upcoming birthdays in the next 30 days.', function (d) { return !d.items || !d.items.length; });
    }
    function loadAnnouncements() {
        run('announcements', { take: 4 }, q('hrdAnn'), function (d) {
            q('hrdAnn').innerHTML = d.items.map(function (i) {
                return '<li><span class="hrd-grow"><div class="t" title="' + esc(i.title) + '">' + esc(i.title) + '</div><div class="s">' + esc(i.summary || i.category) + '</div></span><span class="hrd-time">' + esc(fmtDate(i.publishDate)) + '</span></li>';
            }).join('');
        }, 'No announcements right now.', function (d) { return !d.items || !d.items.length; });
    }

    // Parallel, independent loads.
    loadKpis(); loadTrend(); loadDepts(); loadAttendance(); loadActs(false);
    loadApprovals(); loadLeaveToday(); loadBirthdays(); loadAnnouncements();

    var deptAll = q('hrdDeptAll'); if (deptAll) deptAll.setAttribute('href', path('/Department/Index'));
})();
