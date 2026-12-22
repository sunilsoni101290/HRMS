/* Batch details: enrol-trainee picker (search + load more), remove-trainee and status modals. */
(function ($) {
    'use strict';
    var $p = $('#batchPage'); if (!$p.length) return;
    var url = $p.data('eligible'), page = 1, term = '', timer = null;
    // APP serialises JSON with PascalCase (Program.cs: PropertyNamingPolicy = null); normalise to camelCase once.
    function camel(o) {
        if (Array.isArray(o)) return o.map(camel);
        if (o && typeof o === 'object') { var r = {}; Object.keys(o).forEach(function (k) { r[k.charAt(0).toLowerCase() + k.slice(1)] = camel(o[k]); }); return r; }
        return o;
    }
    function esc(s) { return $('<div>').text(s == null ? '' : s).html(); }

    function load(reset) {
        if (reset) { page = 1; $('#enrollList').html('<div class="tt-empty" style="padding:20px;text-align:center">Loading...</div>'); }
        $.getJSON(url, { search: term, page: page }).done(function (items) {
            items = camel(items);
            var html = '';
            $.each(items, function (_, t) {
                html += '<label><input type="checkbox" name="traineeIds" value="' + esc(t.id) + '" /><span class="tp-code">' + esc(t.traineeCode) + '</span><span>' + esc(t.fullName) +
                        '</span><span class="text-muted small" style="margin-left:auto">' + esc(t.categoryName || '') + ' · ' + esc(t.status) + '</span></label>';
            });
            if (reset) $('#enrollList').empty();
            if (!items.length && reset) html = '<div class="tt-empty" style="padding:20px;text-align:center">No eligible trainees found.</div>';
            $('#enrollList').append(html);
            $('#enrollMore').toggle(items.length === 30);
            count();
        }).fail(function (x) {
            var m = 'Could not load trainees.'; try { m = (function (j) { return j.message || j.Message; })(JSON.parse(x.responseText)) || m; } catch (e) { }
            $('#enrollList').html('<div class="tt-empty text-danger" style="padding:20px;text-align:center">' + esc(m) + '</div>');
        });
    }
    function count() { var n = $('#enrollList input:checked').length; $('#enrollCount').text(n); $('#enrollSubmit').prop('disabled', n === 0); }

    $('#btnEnroll').on('click', function () { term = ''; $('#enrollSearch').val(''); $('#enrollModal').modal('show'); load(true); });
    $('#enrollSearch').on('input', function () { var v = $.trim(this.value); clearTimeout(timer); timer = setTimeout(function () { term = v; load(true); }, 300); });
    $('#enrollMore').on('click', function (e) { e.preventDefault(); page++; load(false); });
    $('#enrollList').on('change', 'input', count);

    $('.js-remove').on('click', function () { $('#rmTrainee').val($(this).data('id')); $('#rmName').text($(this).data('name')); $('#removeModal').modal('show'); });

    $('.js-batch-status').on('click', function () {
        var s = $(this).data('status');
        $('#stValue').val(s); $('#stTitle').text(s === 'Ongoing' ? 'Start batch' : s === 'Completed' ? 'Complete batch' : 'Cancel batch');
        $('#stReq').text(s === 'Cancelled' ? '(required)' : '(optional)'); $('#stRemarks').prop('required', s === 'Cancelled').val('');
        $('#statusModal').modal('show');
    });
})(jQuery);
