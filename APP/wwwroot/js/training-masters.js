/* Training masters (categories / types / skills / trainers / locations): list, search, add / edit modal, delete. */
(function ($) {
    'use strict';
    var $root = $('#trnMaster'); if (!$root.length) return;
    var kind = $root.data('kind'), base = $root.data('base');
    var canEdit = String($root.data('can-edit')) === 'true', canDelete = String($root.data('can-delete')) === 'true';
    var page = 1, pageSize = parseInt($('#mPageSize').val(), 10) || 25, total = 0;
    var token = function () { return $('#trnToken input[name="__RequestVerificationToken"]').val(); };
    function esc(s) { return $('<div>').text(s == null ? '' : s).html(); }
    function pick(o, a, b) { return o[a] !== undefined ? o[a] : o[b]; }
    // APP serialises JSON with PascalCase (Program.cs: PropertyNamingPolicy = null); normalise to camelCase once.
    function camel(o) {
        if (Array.isArray(o)) return o.map(camel);
        if (o && typeof o === 'object') { var r = {}; Object.keys(o).forEach(function (k) { r[k.charAt(0).toLowerCase() + k.slice(1)] = camel(o[k]); }); return r; }
        return o;
    }

    function query() { return { kind: kind, search: $.trim($('#mSearch').val()), status: $('#mStatus').val() }; }

    function load() {
        var q = query(); q.page = page; q.pageSize = pageSize;
        $('#mBody').html('<tr><td colspan="12" class="tt-empty">Loading...</td></tr>');
        $.getJSON(base + 'Data', q).done(function (r) {
            r = camel(r);
            var items = pick(r, 'items', 'Items') || []; total = pick(r, 'totalCount', 'TotalCount') || 0;
            var html = '', sr = (page - 1) * pageSize + 1;
            $.each(items, function (i, x) { html += row(x, sr++); });
            if (!items.length) html = '<tr><td colspan="12" class="tt-empty">No records found.</td></tr>';
            $('#mBody').html(html);
            var pages = Math.max(1, Math.ceil(total / pageSize));
            $('#mInfo').text('Showing ' + (total ? (page - 1) * pageSize + 1 : 0) + ' - ' + Math.min(page * pageSize, total) + ' of ' + total);
            $('#mPage').text('Page ' + page + ' of ' + pages);
            $('#mPrev').prop('disabled', page <= 1); $('#mNext').prop('disabled', page >= pages);
            var qs = $.param(query()); $('#mExport').attr('href', base + 'Export?' + qs);
        }).fail(function (xhr) {
            $('#mBody').html('<tr><td colspan="12" class="tt-empty text-danger">' + esc(msg(xhr)) + '</td></tr>');
        });
    }

    function row(x, sr) {
        var cells = '<td>' + sr + '</td><td><span class="ei-code">' + esc(x.code) + '</span></td><td class="text-semibold">' + esc(x.name) + '</td>';
        if (kind === 'skills') cells += '<td>' + esc(x.skillGroup) + '</td>';
        else if (kind === 'locations') cells += '<td>' + esc(x.locationType) + '</td><td>' + esc(x.branchName) + '</td><td class="num">' + (x.capacity == null ? '' : x.capacity) + '</td>';
        else if (kind === 'trainers') cells += '<td>' + esc(x.trainerType) + '</td><td>' + esc(x.trainerType === 'Internal' ? x.employeeName : x.organization) + '</td><td>' + esc(x.expertise) + '</td><td>' + esc([x.email, x.phone].filter(Boolean).join(' / ')) + '</td>';
        else cells += '<td>' + esc(x.description) + '</td>';
        cells += '<td><span class="training-badge ' + (x.isActive ? 'active' : 'inactive') + '">' + (x.isActive ? 'Active' : 'Inactive') + '</span></td>';
        var act = '';
        if (canEdit) act += '<button class="btn btn-default btn-xs m-edit" data-id="' + esc(x.id) + '" title="Edit"><i class="icon-pencil7"></i></button> ';
        if (canDelete) act += '<button class="btn btn-default btn-xs text-danger m-del" data-id="' + esc(x.id) + '" data-name="' + esc(x.name) + '" title="Delete"><i class="icon-trash"></i></button>';
        return '<tr>' + cells + '<td class="text-center">' + act + '</td></tr>';
    }

    function msg(xhr) {
        try { var j = JSON.parse(xhr.responseText); return j.message || j.Message || 'Request failed.'; } catch (e) { return xhr.status === 403 ? 'You do not have permission.' : 'Request failed.'; }
    }

    // ---- modal
    var fields = {
        common: ['Code', 'Name', 'Description', 'SortOrder', 'SkillGroup', 'LocationType', 'BranchId', 'Capacity', 'Address', 'Facilities',
                 'TrainerType', 'EmployeeId', 'Organization', 'Email', 'Phone', 'Expertise', 'Qualification', 'ExperienceYears', 'HourlyRate', 'IsActive']
    };
    function setSel($s, id, text) {
        if (!$s.length) return;
        $s.find('option[value!=""]').remove();
        if (id) { $s.append($('<option>').val(id).text(text || id)); }
        $s.val(id || '').trigger('change');
    }
    function fill(x) {
        x = x || {};
        $('#fId').val(x.id || '');
        $.each(fields.common, function (_, f) {
            var $e = $('#f' + f); if (!$e.length) return;
            var k = f.charAt(0).toLowerCase() + f.slice(1), v = x[k];
            if (f === 'BranchId') { setSel($e, v, x.branchName); return; }
            if (f === 'EmployeeId') { setSel($e, v, x.employeeName); return; }
            if (f === 'IsActive') { $e.val(v === false ? 'false' : 'true'); return; }
            if (f === 'SortOrder') { $e.val(v == null ? 0 : v); return; }
            if (f === 'TrainerType') { $e.val(v || 'Internal').trigger('change'); return; }
            if (f === 'LocationType') { $e.val(v || $e.find('option:first').val()); return; }
            $e.val(v == null ? '' : v);
        });
        toggleTrainer();
        $('#mError').hide();
    }
    function toggleTrainer() {
        if (kind !== 'trainers') return;
        var internal = $('#fTrainerType').val() === 'Internal';
        $('#gEmployee').toggle(internal); $('#gOrg').toggle(!internal);
    }
    function collect() {
        var d = { id: $('#fId').val() || null };
        $.each(fields.common, function (_, f) {
            var $e = $('#f' + f); if (!$e.length) return;
            var k = f.charAt(0).toLowerCase() + f.slice(1), v = $e.val();
            if (f === 'IsActive') v = v === 'true';
            else if (f === 'SortOrder') v = parseInt(v, 10) || 0;
            else if (f === 'Capacity') v = v === '' ? null : parseInt(v, 10);
            else if (f === 'ExperienceYears' || f === 'HourlyRate') v = v === '' ? null : parseFloat(v);
            else if (v === '' || v == null) v = null;
            d[k] = v;
        });
        if (kind === 'trainers') { if ($('#fTrainerType').val() === 'Internal') d.organization = null; else d.employeeId = null; }
        return d;
    }

    $('#mAdd').on('click', function () { $('#mTitle').text('Add ' + $('.ei-title').text().trim()); fill(null); $('#mModal').modal('show'); });
    $('#mBody').on('click', '.m-edit', function () {
        var id = $(this).data('id');
        $.getJSON(base + 'Item', { kind: kind, id: id }).done(function (x) {
            x = camel(x);
            $('#mTitle').text('Edit ' + $('.ei-title').text().trim()); fill(x); $('#mModal').modal('show');
        }).fail(function (xhr) { alert(msg(xhr)); });
    });
    $('#mBody').on('click', '.m-del', function () {
        var id = $(this).data('id'), name = $(this).data('name');
        if (!confirm('Delete "' + name + '"? This cannot be undone from the screen (it is soft-deleted and audited).')) return;
        $.post(base + 'Delete', { kind: kind, id: id, __RequestVerificationToken: token() }).done(load).fail(function (xhr) { alert(msg(xhr)); });
    });
    $('#fTrainerType').on('change', toggleTrainer);
    $('#mSave').on('click', function () {
        var $b = $(this).prop('disabled', true);
        $.ajax({ url: base + 'Save?kind=' + encodeURIComponent(kind), type: 'POST', contentType: 'application/json', data: JSON.stringify(collect()),
                 headers: { RequestVerificationToken: token() } })
            .done(function () { $('#mModal').modal('hide'); load(); })
            .fail(function (xhr) { $('#mError').text(msg(xhr)).show(); })
            .always(function () { $b.prop('disabled', false); });
    });

    $('#mApply').on('click', function () { page = 1; load(); });
    $('#mSearch').on('keydown', function (e) { if (e.which === 13) { e.preventDefault(); page = 1; load(); } });
    $('#mPageSize').on('change', function () { pageSize = parseInt(this.value, 10) || 25; page = 1; load(); });
    $('#mReset').on('click', function () { $('#mSearch').val(''); $('#mStatus').val('').trigger('change'); page = 1; load(); });
    $('#mPrev').on('click', function () { if (page > 1) { page--; load(); } });
    $('#mNext').on('click', function () { page++; load(); });
    load();
})(jQuery);
