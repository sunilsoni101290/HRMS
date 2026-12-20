/* Shared Training UI behaviour: detail tabs (no framework dependency), clear-form, page-size change. */
(function ($) {
    'use strict';
    // tabs: <ul class="training-tabs"><li><a data-tab="#pane">..  panes: .training-tab-pane
    $(document).on('click', '.training-tabs a[data-tab]', function (e) {
        e.preventDefault();
        var $a = $(this), t = $a.data('tab');
        $a.closest('.training-tabs').find('li').removeClass('active'); $a.parent().addClass('active');
        $('.training-tab-pane').removeClass('active'); $(t).addClass('active');
        try { sessionStorage.setItem('trn-tab:' + location.pathname, t); } catch (x) { }
    });
    $(function () {
        var t = null; try { t = sessionStorage.getItem('trn-tab:' + location.pathname); } catch (x) { }
        var $a = t ? $('.training-tabs a[data-tab="' + t + '"]') : $();
        if ($a.length) $a.trigger('click');
    });
    // "Clear" on forms: reset to blank values and refresh select2
    $(document).on('click', '.js-clear-form', function () {
        var $f = $(this).closest('form');
        $f.find('input:not([type=hidden]):not([type=file]), textarea').val('');
        $f.find('input[type=file]').val('');
        $f.find('select').each(function () { $(this).val($(this).find('option:first').val()).trigger('change'); });
    });
    // page-size selector on index pages submits the filter form
    $(document).on('change', '.js-page-size', function () { var u = new URL(location.href); u.searchParams.set('PageSize', this.value); u.searchParams.set('Page', 1); location.href = u.toString(); });
})(jQuery);
