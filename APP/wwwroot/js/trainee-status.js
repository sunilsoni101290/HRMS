/* Opens the shared change-status modal (Views/Trainee/_StatusModal.cshtml) from any .js-change-status button. */
(function ($) {
    'use strict';
    $(document).on('click', '.js-change-status', function () {
        var $b = $(this);
        $('#stId').val($b.data('id')); $('#stName').text($b.data('name')); $('#stCurrent').text($b.data('status'));
        $('#stNew').val('').trigger('change'); $('#stModal').modal('show');
    });
})(jQuery);
