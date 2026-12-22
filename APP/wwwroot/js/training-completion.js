/* Training Phase 5 helpers (completion / certificates / conversion). No inline scripts in views. */
(function ($) {
  'use strict';
  $(function () {
    var $p = $('#completionPage'); if (!$p.length) return;

    // generic modal opener: button[data-modal] copies data-id / data-name / data-* into the modal
    $p.on('click', '.js-open', function () {
      var $b = $(this), $m = $($b.data('modal'));
      $m.find('.js-id').val($b.data('id'));
      $m.find('.js-name').text($b.data('name') || '');
      $m.find('.js-grade').val($b.data('grade') || '');
      $m.find('.js-remarks').val('');
      $m.modal('show');
    });
    $p.on('change', '.js-submit-on-change', function () { $(this).closest('form').trigger('submit'); });
    $p.on('click', '.js-print', function () { window.print(); });
    $p.on('change', '.js-page-size', function () {
      var u = new URL(window.location.href); u.searchParams.set('PageSize', $(this).val()); u.searchParams.set('Page', 1); window.location.href = u.toString();
    });
  });
})(window.jQuery);
