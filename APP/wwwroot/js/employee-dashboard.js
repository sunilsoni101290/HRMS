/* Employee Self-Service dashboard.
 * The page shell is server-rendered with skeletons; this script loads the widgets from
 * EmployeeDashboard/Data in two independent groups (core first, extra after) and renders each card
 * on its own, so a slow or failed group never blocks the others.
 * Widgets are declared in the WIDGETS registry below (id, group, element, render) - add a card by
 * adding an element with data-widget="<id>" and one registry entry; hide one with
 * window.EDASH_CONFIG = { hidden: ['<id>'] } before this script runs.
 */
(function () {
    'use strict';
    var root = document.getElementById('ed');
    if (!root) return;
    var DATA_URL = root.getAttribute('data-url');
    var CONFIG = window.EDASH_CONFIG || {};
    var S = { core: null, extra: null };
    var PALETTE = ['#2563eb', '#16a34a', '#f59e0b', '#8b5cf6', '#ef4444', '#0891b2', '#db2777', '#64748b'];

    /* ---------- helpers ---------- */
    function esc(v) {
        return String(v == null ? '' : v).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }
    function num(n, max) { return Number(n || 0).toLocaleString('en-IN', { maximumFractionDigits: max == null ? 1 : max }); }
    function money(n) { return '₹ ' + Number(n || 0).toLocaleString('en-IN', { maximumFractionDigits: 2 }); }
    function hhmm(h) {
        h = Number(h || 0); var m = Math.round(h * 60);
        return ('0' + Math.floor(m / 60)).slice(-2) + ':' + ('0' + (m % 60)).slice(-2);
    }
    function icons() { if (window.lucide && window.lucide.createIcons) { try { window.lucide.createIcons(); } catch (e) { } } }
    function ic(name, cls) { return '<i data-lucide="' + name + '"' + (cls ? ' class="' + cls + '"' : '') + '></i>'; }
    function empty(icon, text, link) {
        return '<div class="ed-empty">' + ic(icon) + '<p>' + esc(text) + '</p>' + (link ? link : '') + '</div>';
    }
    function slot(card, name) { return card.querySelector('[data-slot="' + name + '"]'); }
    function btn(url, label, cls, icon) {
        if (!url) return '';
        return '<a class="ed-btn ' + (cls || '') + '" href="' + esc(url) + '">' + (icon ? ic(icon) : '') + '<span>' + esc(label) + '</span></a>';
    }
    function viewAll(url, label) { return url ? '<a class="ed-link" href="' + esc(url) + '">' + esc(label || 'View All') + ' ' + ic('arrow-right') + '</a>' : ''; }
    function done(card, html, head) {
        card.setAttribute('aria-busy', 'false');
        slot(card, 'body').innerHTML = html;
        if (head !== undefined && slot(card, 'head')) slot(card, 'head').innerHTML = head;
    }

    /* ---------- tiny SVG charts (no chart library to download) ---------- */
    function donut(parts, centerTop, centerSub) {
        var r = 52, c = 2 * Math.PI * r, total = parts.reduce(function (a, p) { return a + p.v; }, 0), off = 0, seg = '';
        if (total <= 0) seg = '<circle cx="70" cy="70" r="' + r + '" fill="none" stroke="#e5eaf2" stroke-width="14"/>';
        else parts.forEach(function (p) {
            if (p.v <= 0) return;
            var len = (p.v / total) * c;
            seg += '<circle cx="70" cy="70" r="' + r + '" fill="none" stroke="' + p.color + '" stroke-width="14" stroke-dasharray="' +
                len.toFixed(2) + ' ' + (c - len).toFixed(2) + '" stroke-dashoffset="' + (-off).toFixed(2) + '" transform="rotate(-90 70 70)"/>';
            off += len;
        });
        return '<svg class="ed-donut" viewBox="0 0 140 140" role="img" aria-label="' + esc(centerTop + ' ' + centerSub) + '">' + seg +
            '<text x="70" y="68" text-anchor="middle" class="d-top">' + esc(centerTop) + '</text>' +
            '<text x="70" y="86" text-anchor="middle" class="d-sub">' + esc(centerSub) + '</text></svg>';
    }
    function bars(points) {
        var max = Math.max.apply(null, points.map(function (p) { return p.value; }).concat([1]));
        var w = 360, h = 150, bw = 28, gap = (w - points.length * bw) / (points.length + 1), x = gap, out = '';
        points.forEach(function (p) {
            var bh = Math.round((p.value / max) * (h - 40));
            out += '<g><rect x="' + x.toFixed(1) + '" y="' + (h - 22 - bh) + '" width="' + bw + '" height="' + bh + '" rx="5" fill="#38bdf8"/>' +
                '<text x="' + (x + bw / 2).toFixed(1) + '" y="' + (h - 27 - bh) + '" text-anchor="middle" class="b-val">' + p.value + '</text>' +
                '<text x="' + (x + bw / 2).toFixed(1) + '" y="' + (h - 6) + '" text-anchor="middle" class="b-lbl">' + esc(p.label) + '</text></g>';
            x += bw + gap;
        });
        return '<svg class="ed-bars" viewBox="0 0 ' + w + ' ' + h + '" role="img" aria-label="Attendance trend">' + out + '</svg>';
    }

    /* ---------- KPI strip (ESS) ---------- */
    function renderKpis(card, d) {
        var k = d.kpis;
        if (!k || !d.profile.hasEmployee) { card.hidden = true; return; }
        function money(v) { return '\u20b9' + Number(v).toLocaleString('en-IN', { maximumFractionDigits: 0 }); }
        function tile(icon, cls, label, value, sub, url) {
            var inner = '<span class="kpi-ic">' + ic(icon) + '</span><span class="kpi-b"><span class="kpi-l">' + esc(label) +
                '</span><strong class="kpi-v">' + value + '</strong><span class="kpi-s">' + esc(sub) + '</span></span>';
            return url ? '<a class="kpi ' + cls + '" href="' + esc(url) + '">' + inner + '</a>' : '<div class="kpi ' + cls + '">' + inner + '</div>';
        }
        var html =
            tile('percent', 'k-blue', 'Attendance', k.attendancePercent + '%', 'This month', k.attendanceUrl) +
            tile('calendar-check', 'k-green', 'Present Days', k.presentDays + '<small> / ' + k.workingDays + '</small>', 'Working days so far', k.attendanceUrl) +
            tile('calendar-days', 'k-teal', 'Leave Balance', Number(k.leaveBalance).toString(), 'Days available', k.leaveUrl) +
            tile('wallet', 'k-violet', 'Net Salary', k.netSalary == null ? '\u2014' : money(k.netSalary),
                k.netSalary == null ? 'Request payslip to view' : k.netSalaryMonth, k.payslipUrl) +
            tile('clipboard-list', 'k-orange', 'Pending Requests', String(k.pendingRequests), 'Awaiting approval', k.requestsUrl) +
            tile('list-checks', 'k-pink', 'Pending Tasks', String(k.pendingTasks), 'Assigned to me', k.tasksUrl) +
            tile('graduation-cap', 'k-slate', 'Upcoming Training', String(k.upcomingTraining || 0), (k.upcomingTraining ? 'Nominated batches' : 'No nominations yet'), k.trainingUrl);
        card.setAttribute('aria-busy', 'false');
        card.innerHTML = html;
        if (window.lucide) { lucide.createIcons(); }
    }

    /* ---------- core renderers ---------- */
    function renderBanner(card, d) {
        var p = d.profile;
        if (!p.hasEmployee) {
            done(card, '<div class="ban-flex"><div><h2>' + esc(p.greeting) + ', ' + esc(p.fullName || 'there') + '</h2>' +
                '<p class="ban-sub">Your login is not linked to an employee record yet. Please contact HR.</p></div></div>');
            return;
        }
        var meta = [p.code ? ic('badge-check') + '<span>' + esc(p.code) + '</span>' : '',
        p.designation ? ic('briefcase') + '<span>' + esc(p.designation) + '</span>' : '',
        p.department ? ic('building-2') + '<span>' + esc(p.department) + '</span>' : '',
        p.joiningDate ? ic('calendar-check') + '<span>Joined ' + esc(p.joiningDate) + '</span>' : ''].filter(Boolean)
            .map(function (m) { return '<span class="ban-chip">' + m + '</span>'; }).join('');
        var name = p.profileUrl ? '<a href="' + esc(p.profileUrl) + '">' + esc(p.fullName) + '</a>' : esc(p.fullName);
        done(card,
            '<div class="ban-flex">' +
            '<img class="ban-photo" src="' + esc(p.photo) + '" alt="' + esc(p.fullName) + '"/>' +
            '<div class="ban-main"><p class="ban-greet">' + esc(p.greeting) + ',</p><h2>' + name + '</h2>' +
            '<div class="ban-meta">' + meta + '</div>' +
            '<div class="ban-prof"><span>Profile ' + p.completion + '% complete</span><div class="ed-prog"><i style="width:' + Math.min(100, p.completion) + '%"></i></div></div></div>' +
            '<div class="ban-date">' + ic('calendar-days') + '<div><strong>' + esc(p.dateLong) + '</strong><span>Week ' + p.week + ', ' + esc(p.financialYear) + '</span></div></div>' +
            '</div>');
    }

    function renderQuick(card, d) {
        var q = d.quickActions || [], more = d.moreActions || [];
        var html = '<span class="qa-title">Quick Actions</span>' + q.map(function (a) {
            return '<a class="qa qa-' + esc(a.accent) + '" href="' + esc(a.url) + '"><span class="qa-ic">' + ic(a.icon) + '</span><span class="qa-t">' + esc(a.label) + '</span></a>';
        }).join('');
        if (more.length) html += '<div class="qa-more"><button type="button" class="qa qa-more-btn" aria-haspopup="true" aria-expanded="false">' + ic('plus') + '<span>More</span>' + ic('chevron-down') + '</button>' +
            '<div class="qa-menu" hidden>' + more.map(function (a) { return '<a href="' + esc(a.url) + '">' + ic(a.icon) + esc(a.label) + '</a>'; }).join('') + '</div></div>';
        if (!q.length && !more.length) { card.hidden = true; return; }
        card.setAttribute('aria-busy', 'false');
        card.innerHTML = html;
        var b = card.querySelector('.qa-more-btn'), m = card.querySelector('.qa-menu');
        if (b) {
            // the strip scrolls horizontally (overflow clips children), so the menu is placed with position:fixed
            var close = function () { m.hidden = true; b.setAttribute('aria-expanded', 'false'); };
            b.addEventListener('click', function (e) {
                e.stopPropagation();
                if (m.hidden) {
                    m.hidden = false;
                    var r = b.getBoundingClientRect(), w = m.offsetWidth || 220;
                    m.style.top = (r.bottom + 6) + 'px';
                    m.style.left = Math.max(8, Math.min(r.right - w, window.innerWidth - w - 8)) + 'px';
                } else m.hidden = true;
                b.setAttribute('aria-expanded', String(!m.hidden));
            });
            document.addEventListener('click', close);
            window.addEventListener('resize', close);
            window.addEventListener('scroll', close, true);
        }
    }

    var STATUS_CLS = { present: 'ok', late: 'warn', halfday: 'warn', absent: 'bad', leave: 'info', workfromhome: 'ok', onduty: 'ok', overtime: 'ok', compoff: 'ok', earlyexit: 'warn' };
    function renderAttendance(card, d) {
        var a = d.attendance;
        var cls = a.status ? (STATUS_CLS[String(a.status).toLowerCase()] || 'info') : 'mute';
        var head = '<span class="ed-chip ' + cls + '">' + esc(a.status || 'Not Marked') + '</span>';
        var stats = [];
        stats.push(['timer', a.workingHours != null ? hhmm(a.workingHours) + ' hrs' : (a.punchedIn ? 'In progress' : '—'), 'Working Hrs']);
        if (a.breakHours != null) stats.push(['coffee', hhmm(a.breakHours) + ' hrs', 'Break Hrs']);
        if (a.workingDays > 0) stats.push(['calendar-check', a.presentDays + '/' + a.workingDays + ' days', 'This Month']);
        var punch;
        if (a.punchUrl && !(a.checkIn && a.checkOut)) punch = btn(a.punchUrl, a.punchedIn ? 'Punch Out' : 'Punch In', a.punchedIn ? 'ed-btn-go' : 'ed-btn-primary', 'fingerprint');
        else if (a.checkIn && a.checkOut) punch = '<span class="ed-btn ed-btn-off">' + ic('check') + '<span>Day completed</span></span>';
        else punch = '';
        done(card,
            '<div class="att-tiles"><div class="att-tile in"><span class="at-ic">' + ic('log-in') + '</span><div><b>' + esc(a.checkIn || '--:--') + '</b><small>' + (a.checkIn ? 'Checked In' : 'Not checked in') + '</small></div></div>' +
            '<div class="att-tile out"><div><b>' + esc(a.checkOut || '--:--') + '</b><small>' + (a.checkOut ? 'Checked Out' : 'Check Out') + '</small></div></div></div>' +
            '<div class="att-stats cols' + stats.length + '">' + stats.map(function (s) { return '<div>' + ic(s[0]) + '<b>' + esc(s[1]) + '</b><small>' + s[2] + '</small></div>'; }).join('') + '</div>' +
            '<div class="ed-actions">' + punch + (a.regularizeUrl ? '<a class="ed-link" href="' + esc(a.regularizeUrl) + '">' + ic('clipboard-pen-line') + ' Regularize</a>' : '') + '</div>', head);
    }

    function renderLeave(card, d) {
        var l = d.leave, items = l.items || [];
        if (!items.length && !l.total) { done(card, empty('calendar-x', 'No leave balance has been allocated yet.')); return; }
        var rows = items.map(function (it, i) {
            return '<li><i class="dot" style="background:' + PALETTE[i % PALETTE.length] + '"></i><span class="lv-n">' + esc(it.name) + '</span><b>' + num(it.balance) + '</b></li>';
        }).join('');
        done(card,
            '<div class="lv-flex">' + donut(items.map(function (it, i) { return { v: Math.max(it.balance, 0), color: PALETTE[i % PALETTE.length] }; }), num(l.available), 'Available') +
            '<ul class="lv-list">' + rows + '</ul></div>' +
            '<div class="lv-sum"><span>Used <b>' + num(l.used) + '</b></span><span>Available <b>' + num(l.available) + '</b></span><span>Total <b>' + num(l.total) + '</b></span></div>' +
            '<div class="ed-actions">' + btn(l.applyUrl, 'Apply Leave', 'ed-btn-primary', 'calendar-plus') + btn(l.historyUrl, 'Leave History', 'ed-btn-ghost', 'history') + '</div>',
            viewAll(l.historyUrl));
    }

    function renderPayroll(card, d) {
        var p = d.payroll;
        if (!p && d.payrollLocked) {
            var L = d.payrollLocked, s = String(L.status || '');
            var msg = !s ? 'Request your payslip to view this month\u2019s salary summary.'
                : /^Rejected/.test(s) ? 'Your last payslip request was rejected. You can request it again.'
                : 'Your payslip request is awaiting approval. The salary summary will appear once it is approved.';
            var act = btn(L.requestUrl, 'Request Payslip', 'ed-btn-primary', 'file-plus') + (s ? btn(L.myRequestsUrl, 'My Requests', 'ed-btn-ghost', 'list') : '');
            done(card, empty('lock', msg, act ? '<div class="ed-actions">' + act + '</div>' : ''), '');
            return;
        }
        if (!p) { done(card, empty('wallet', 'No payslip has been generated for you yet.')); return; }
        var chips = [['Gross', p.gross > 0 ? p.gross : null], ['PF', p.pf], ['PT', p.pt], ['ESI', p.esi], ['TDS', p.tds]]
            .filter(function (x) { return x[1] != null; })
            .map(function (x) { return '<div><b>' + money(x[1]).replace('₹ ', '₹') + '</b><small>' + x[0] + '</small></div>'; }).join('');
        var st = String(p.status || '');
        done(card,
            '<div class="pay-net"><div><strong>' + money(p.net) + '</strong><small>Net Salary</small></div>' + ic('hand-coins', 'pay-ic') + '</div>' +
            (chips ? '<div class="pay-chips">' + chips + '</div>' : '') +
            '<div class="ed-actions">' + btn(p.payslipUrl || p.detailsUrl, 'Download Payslip', 'ed-btn-primary', 'download') + btn(p.detailsUrl, 'Salary Details', 'ed-btn-ghost', 'chart-column') + '</div>',
            '<span class="ed-chip info">' + esc(p.month) + '</span>' + (st && st !== 'Paid' ? '<span class="ed-chip mute">' + esc(st) + '</span>' : ''));
    }

    /* ---------- extra renderers ---------- */
    function whenCore(fn) { return function (card, e) { return S.corePromise.then(function (c) { fn(card, e, c); }, function () { fn(card, e, null); }); }; }

    var renderTrend = whenCore(function (card, e, c) {
        var t = e.trend || [], hasData = t.some(function (p) { return p.value > 0; });
        var a = c && c.attendance, html;
        if (!hasData) html = empty('chart-no-axes-column', 'No attendance recorded in the last 6 months.');
        else html = bars(t);
        if (a && a.workingDays > 0) {
            var pr = Math.round(a.presentDays * 100 / a.workingDays), ab = Math.min(100 - pr, Math.round(a.absentDays * 100 / a.workingDays));
            html += '<div class="wd"><div class="wd-h"><span>Working vs Absent days (this month)</span><b>' + a.presentDays + ' / ' + a.workingDays + '</b></div>' +
                '<div class="wd-bar"><i class="p" style="width:' + pr + '%"></i><i class="a" style="width:' + ab + '%"></i></div>' +
                '<div class="wd-l"><span><i class="dot" style="background:#16a34a"></i>Present ' + a.presentDays + '</span><span><i class="dot" style="background:#ef4444"></i>Absent ' + a.absentDays + '</span></div></div>';
        }
        done(card, html);
    });

    var renderUtil = whenCore(function (card, e, c) {
        var l = c && c.leave;
        if (!l || !l.total) { done(card, empty('pie-chart', 'No leave data available.')); return; }
        var pct = Math.round(l.used * 100 / l.total), types = e.leaveUsed || [];
        done(card,
            '<div class="lv-flex">' + donut([{ v: l.used, color: '#10b981' }, { v: Math.max(l.available, 0), color: '#38bdf8' }], pct + '%', 'Used') +
            '<ul class="lv-list"><li><i class="dot" style="background:#10b981"></i><span class="lv-n">Used</span><b>' + num(l.used) + ' Days</b></li>' +
            '<li><i class="dot" style="background:#38bdf8"></i><span class="lv-n">Available</span><b>' + num(l.available) + ' Days</b></li>' +
            '<li><i class="dot" style="background:#cbd5e1"></i><span class="lv-n">Total</span><b>' + num(l.total) + ' Days</b></li></ul></div>' +
            (types.length ? '<p class="lv-types">' + types.map(function (t) { return esc(t.name) + ' ' + num(t.value); }).join(' · ') + ' used</p>' : ''));
    });

    function renderHolidays(card, e) {
        var h = e.holidays || [];
        done(card, h.length ? '<ul class="hol">' + h.map(function (x) {
            return '<li><div class="hol-d"><b>' + x.day + '</b><small>' + esc(x.month) + '</small></div><div class="hol-t"><b>' + esc(x.name) + '</b><small>' + esc(x.weekday) +
                (x.daysAway === 0 ? ' · Today' : x.daysAway === 1 ? ' · Tomorrow' : ' · in ' + x.daysAway + ' days') + '</small></div></li>';
        }).join('') + '</ul>' : empty('palm-tree', 'No upcoming holidays.'), viewAll(e.holidayUrl, 'View Calendar'));
    }

    function prio(p) { p = String(p || '').toLowerCase(); return p === 'high' ? 'bad' : p === 'low' ? 'info' : 'warn'; }
    function renderTasks(card, e) {
        var t = e.tasks || [];
        done(card, t.length ? '<ul class="tk">' + t.map(function (x) {
            var due = x.overdue ? '<span class="ed-chip bad">Overdue</span>' : x.dueToday ? '<span class="ed-chip warn">Due Today</span>' : (x.due ? '<span class="tk-due">Due ' + esc(x.due) + '</span>' : '');
            return '<li><div class="tk-t"><b>' + esc(x.title) + '</b><div class="tk-m"><span class="ed-chip ' + prio(x.priority) + '">' + esc(x.priority || 'Normal') + '</span><span class="ed-chip mute">' + esc(x.status || '') + '</span></div></div>' + due + '</li>';
        }).join('') + '</ul>' : empty('list-checks', 'No pending tasks. You are all caught up.'),
            (e.taskCount ? '<span class="ed-count">' + e.taskCount + '</span>' : '') + viewAll(e.tasksUrl));
    }

    function renderApprovals(card, e) {
        var rows = '', n = (e.pendingLeaves || []).length + (e.payslipRequest ? 1 : 0);
        (e.pendingLeaves || []).forEach(function (l) {
            rows += '<li><span class="ap-ic">' + ic('calendar-days') + '</span><div class="ap-t"><b>' + esc(l.type) + ' Leave – ' + num(l.days) + ' Day(s)</b><small>' + esc(l.from) + ' – ' + esc(l.to) + '</small></div><span class="ed-chip warn">Pending</span></li>';
        });
        var r = e.payslipRequest;
        if (r) rows += '<li><span class="ap-ic">' + ic('receipt') + '</span><div class="ap-t"><b>' + esc(r.title) + '</b><small>' + esc(String(r.status || '').replace(/([A-Z])/g, ' $1').trim()) + '</small></div>' +
            (r.url ? '<a class="ed-link" href="' + esc(r.url) + '">View</a>' : '') + '</li>';
        done(card, rows ? '<ul class="ap">' + rows + '</ul>' : empty('badge-check', 'No pending requests.'),
            (n ? '<span class="ed-count">' + n + '</span>' : '') + viewAll(e.leaveUrl));
    }

    function renderAnnouncements(card, e) {
        var a = e.announcements || [], ev = e.events || [], html = '';
        if (a.length) html += '<ul class="an">' + a.slice(0, 3).map(function (x) {
            return '<li><span class="an-ic">' + ic('megaphone') + '</span><div><b>' + esc(x.title) + '</b>' + (x.message ? '<small>' + esc(x.message) + '</small>' : '') + '<em>' + esc(x.date) + '</em></div></li>';
        }).join('') + '</ul>';
        if (ev.length) html += '<h4 class="ed-sub">Upcoming Events</h4><ul class="an">' + ev.slice(0, 3).map(function (x) {
            return '<li><span class="an-ic ev">' + ic('calendar-heart') + '</span><div><b>' + esc(x.title) + '</b><em>' + esc(x.date) + (x.location ? ' · ' + esc(x.location) : '') + '</em></div></li>';
        }).join('') + '</ul>';
        done(card, html || empty('megaphone-off', 'No announcements or events right now.'), viewAll(e.announcementUrl));
    }

    function renderCelebrations(card, e) {
        var b = e.birthdays || [], w = e.anniversaries || [], html = '';
        if (b.length) html += '<ul class="cb">' + b.slice(0, 3).map(function (x) {
            return '<li><span class="cb-ic bd">' + ic('cake') + '</span><div><b>' + esc(x.name) + '</b><small>Birthday on ' + esc(x.date) + '</small></div></li>';
        }).join('') + '</ul>';
        if (w.length) html += '<ul class="cb">' + w.slice(0, 3).map(function (x) {
            return '<li><span class="cb-ic an">' + ic('trophy') + '</span><div><b>' + esc(x.name) + '</b><small>Work Anniversary – ' + x.years + ' Year' + (x.years === 1 ? '' : 's') + ' on ' + esc(x.date) + '</small></div></li>';
        }).join('') + '</ul>';
        done(card, html || empty('party-popper', 'No birthdays or anniversaries this month.'));
    }

    function actIcon(t) {
        t = String(t || '').toLowerCase();
        return t.indexOf('payslip') >= 0 ? 'receipt' : t.indexOf('leave') >= 0 ? 'calendar-days' : t.indexOf('document') >= 0 ? 'file-check' : 'fingerprint';
    }
    function renderActivity(card, e) {
        var a = e.activity || [];
        done(card, a.length ? '<ul class="act">' + a.map(function (x) {
            return '<li><span class="act-ic">' + ic(actIcon(x.text)) + '</span><div><b>' + esc(x.text) + '</b><small>' + esc(x.date) + '</small></div></li>';
        }).join('') + '</ul>' : empty('history', 'No recent activity.'), viewAll(e.notificationUrl, 'Notifications'));
    }

    /* ---------- registry + loader ---------- */
    var WIDGETS = [
        { id: 'banner', group: 'core', render: renderBanner },
        { id: 'quick', group: 'core', render: renderQuick, bare: true },
        { id: 'kpis', group: 'core', render: renderKpis, bare: true },
        { id: 'attendance', group: 'core', render: renderAttendance },
        { id: 'leave', group: 'core', render: renderLeave },
        { id: 'payroll', group: 'core', render: renderPayroll },
        { id: 'trend', group: 'extra', render: renderTrend, lazy: true },
        { id: 'util', group: 'extra', render: renderUtil, lazy: true },
        { id: 'holidays', group: 'extra', render: renderHolidays, lazy: true },
        { id: 'tasks', group: 'extra', render: renderTasks, lazy: true },
        { id: 'approvals', group: 'extra', render: renderApprovals, lazy: true },
        { id: 'announcements', group: 'extra', render: renderAnnouncements, lazy: true },
        { id: 'celebrations', group: 'extra', render: renderCelebrations, lazy: true },
        { id: 'activity', group: 'extra', render: renderActivity, lazy: true }
    ];
    var hidden = CONFIG.hidden || [];
    WIDGETS.forEach(function (w) {
        w.el = root.querySelector('[data-widget="' + w.id + '"]');
        if (!w.el || hidden.indexOf(w.id) >= 0) { if (w.el) w.el.hidden = true; w.off = true; }
    });

    function load(part) {
        return fetch(DATA_URL + '?part=' + part, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
            .then(function (r) {
                return r.json().catch(function () { return {}; }).then(function (j) {
                    if (!r.ok) { var err = new Error(j.message || 'Failed'); err.status = r.status; throw err; }
                    return j;
                });
            });
    }
    function fail(group, err) {
        WIDGETS.forEach(function (w) {
            if (w.group !== group || w.off) return;
            if (err.status === 403) { w.el.hidden = true; return; }           // no access: hide, never a fake zero
            if (err.status === 401) { window.location.reload(); return; }
            w.el.setAttribute('aria-busy', 'false');
            var body = slot(w.el, 'body') || w.el;
            body.innerHTML = '<div class="ed-empty ed-err">' + ic('triangle-alert') + '<p>' + esc(err.message || 'Could not load.') + '</p><button type="button" class="ed-btn ed-btn-ghost" data-retry="' + group + '">Retry</button></div>';
        });
        icons();
    }
    function run(group) {
        var p = load(group);
        if (group === 'core') {
            S.corePromise = p.then(function (d) { S.core = d; return d; });
            S.corePromise.catch(function () { });
        }
        return p.then(function (d) {
            WIDGETS.forEach(function (w) {
                if (w.group !== group || w.off) return;
                var go = function () { try { w.render(w.el, d); } catch (x) { fail(group, { message: 'Could not display this section.' }); } icons(); };
                if (w.lazy && 'IntersectionObserver' in window) {
                    // below-the-fold cards render only when they approach the viewport
                    var io = new IntersectionObserver(function (en) { if (en[0].isIntersecting) { io.disconnect(); go(); } }, { rootMargin: '300px' });
                    io.observe(w.el);
                } else go();
            });
        }).catch(function (err) { fail(group, err); });
    }

    root.addEventListener('click', function (e) {
        var b = e.target.closest('[data-retry]');
        if (!b) return;
        var g = b.getAttribute('data-retry');
        WIDGETS.forEach(function (w) { if (w.group === g && !w.off) { w.el.setAttribute('aria-busy', 'true'); } });
        window.location.reload();
    });

    // Core first; extra widgets start right after, independently.
    run('core');
    setTimeout(function () { run('extra'); }, 120);

    /* ---------- global search (Ctrl+K): jumps to any quick action or menu item ---------- */
    var box = root.querySelector('#ed-search'), list = root.querySelector('#ed-search-res');
    if (box && list) {
        var index = null;
        function build() {
            var seen = {}, out = [];
            document.querySelectorAll('.sidebar a[href], .sidebar-category a[href], .navigation a[href], #ed [data-widget="quick"] a[href], #ed .qa-menu a[href]').forEach(function (a) {
                var h = a.getAttribute('href'), t = (a.textContent || '').replace(/\s+/g, ' ').trim();
                if (!h || h === '#' || h.indexOf('javascript') === 0 || !t || seen[h]) return;
                seen[h] = 1; out.push({ t: t, h: h });
            });
            return out;
        }
        function show(q) {
            q = q.trim().toLowerCase(); index = index || build();
            if (!q) { list.hidden = true; return; }
            var m = index.filter(function (x) { return x.t.toLowerCase().indexOf(q) >= 0; }).slice(0, 7);
            list.innerHTML = m.length ? m.map(function (x) { return '<a href="' + esc(x.h) + '">' + ic('corner-down-right') + esc(x.t) + '</a>'; }).join('') : '<span class="none">No matching page</span>';
            list.hidden = false; icons();
        }
        box.addEventListener('input', function () { show(box.value); });
        box.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') { list.hidden = true; box.blur(); }
            if (e.key === 'Enter') { var a = list.querySelector('a'); if (a) window.location.href = a.getAttribute('href'); }
        });
        document.addEventListener('keydown', function (e) { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); box.focus(); box.select(); } });
        document.addEventListener('click', function (e) { if (!e.target.closest('.ed-search')) list.hidden = true; });
    }
})();
