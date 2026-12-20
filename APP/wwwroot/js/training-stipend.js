/* Training Phase 4 (trainee stipend) modal helpers. No inline scripts in views. */
(function ($) {
  'use strict';
  $(function () {
    var $p = $('#stipendPage'); if (!$p.length) return;

    // assignment list
    $p.on('click', '.js-stp-end', function () {
      var $b = $(this); $('#endId').val($b.data('id')); $('#endName').text($b.data('name'));
      $('#endDate').attr('min', $b.data('from')).val(''); $('#endModal').modal('show');
    });
    $p.on('click', '.js-stp-cancel', function () {
      var $b = $(this); $('#cancelId').val($b.data('id')); $('#cancelName').text($b.data('name')); $('#cancelModal').modal('show');
    });

    // run details
    $p.on('click', '.js-run-action', function () { $($(this).data('modal')).modal('show'); });
    $p.on('click', '.js-line-edit', function () {
      var $b = $(this), can = String($b.data('can')) === '1';
      $('#lnId').val($b.data('id')); $('#lnName').text($b.data('name'));
      $('#lnDed').val($b.data('ded')).attr('max', $b.data('gross')); $('#lnDedRem').val($b.data('dedrem') || '');
      $('#lnGross').text('(gross ' + $b.data('gross') + ')');
      $('#lnDedBox').toggle(can); $('#lnNoDed').toggle(!can);
      if (!can) { $('#lnDed').val(0); }
      $('#lnExcl').prop('checked', String($b.data('excl')) === '1'); $('#lnExRem').val($b.data('exrem') || ''); $('#lnRem').val($b.data('rem') || '');
      $('#lineModal').modal('show');
    });
  });
})(window.jQuery);
