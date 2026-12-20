/* Training Phase 3 helpers: attendance mark-all, assessment marks preview + status modal. No inline scripts in views. */
(function ($) {
  'use strict';
  $(function () {
    // attendance: mark all
    $(document).on('click', '.js-mark-all', function () {
      var st = $(this).data('status');
      $('.js-att-status').val(st).trigger('change');
    });

    // assessment: live percentage / result preview (server recomputes on save)
    var $page = $('#asmPage');
    if ($page.length) {
      var max = parseFloat($page.data('max')) || 0, pass = parseFloat($page.data('pass')) || 0;
      var badge = function (t) { return '<span class="training-badge ' + t.toLowerCase() + '">' + t + '</span>'; };
      var refresh = function ($tr) {
        var absent = $tr.find('.js-absent').is(':checked'), $m = $tr.find('.js-marks');
        $m.prop('disabled', absent); if (absent) $m.val('');
        var v = parseFloat($m.val());
        if (absent) { $tr.find('.js-pct').text('-'); $tr.find('.js-res').html(badge('Absent')); }
        else if (isNaN(v)) { $tr.find('.js-pct').text('-'); $tr.find('.js-res').html(badge('Pending')); }
        else { $tr.find('.js-pct').text(max ? (Math.round(v / max * 1000) / 10) : '-'); $tr.find('.js-res').html(badge(v >= pass ? 'Pass' : 'Fail')); }
      };
      $page.on('input change', '.js-marks, .js-absent', function () { refresh($(this).closest('tr')); });
      $page.find('tr[data-row]').each(function () { var $tr = $(this); if ($tr.find('.js-absent').is(':checked')) $tr.find('.js-marks').prop('disabled', true); });

      $page.on('click', '.js-asm-status', function () {
        var st = $(this).data('status');
        $('#stValue').val(st); $('#stTitle').text(st === 'Completed' ? 'Complete assessment' : 'Cancel assessment');
        $('#stReq').text(st === 'Cancelled' ? '(required)' : '(optional)'); $('#stRemarks').prop('required', st === 'Cancelled').val('');
        $('#statusModal').modal('show');
      });
    }
  });
})(window.jQuery);
