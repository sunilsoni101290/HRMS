/* Attendance Regularization form behaviour (Create + Resubmit).
   Shows only the IN/OUT inputs that apply to the chosen type and marks the
   mandatory ones. Mirrors AttendanceRegularizationRules.RequiredTimes on the
   server - the server re-validates everything, this is only for convenience. */
(function ($) {
    // [needsIn, needsOut]; 'any' = either/both shown, at least one required.
    var rules = {
        MissingIn: [1, 0], IncorrectIn: [1, 0],
        MissingOut: [0, 1], IncorrectOut: [0, 1],
        MissingInAndOut: [1, 1], IncorrectInAndOut: [1, 1],
        BiometricDeviceFailure: 'any', AttendanceNotSynchronized: 'any', OtherAuthorizedReason: 'any'
    };

    function setSide($col, visible, required) {
        var $input = $col.find('input');
        $col.toggle(visible);
        $input.prop('disabled', !visible).prop('required', !!required);
        if (!visible) $input.val('');
        $col.find('label .reg-req').remove();
        if (required) $col.find('label').append(' <span class="reg-req text-danger">*</span>');
    }

    function apply() {
        var type = $('#RegularizationType').val();
        var rule = rules[type];
        var $in = $('.reg-col-in'), $out = $('.reg-col-out');

        if (!rule) {              // nothing chosen yet
            setSide($in, false, false);
            setSide($out, false, false);
            $('#regTypeHint').text('Select a regularization type to enter the corrected times.').show();
            return;
        }

        if (rule === 'any') {
            setSide($in, true, false);
            setSide($out, true, false);
            $('#regTypeHint').text('Enter the IN and/or OUT time that should be on record.').show();
            return;
        }

        setSide($in, !!rule[0], !!rule[0]);
        setSide($out, !!rule[1], !!rule[1]);
        $('#regTypeHint').hide();
    }

    $(function () {
        $('#RegularizationType').on('change', apply);
        apply();
    });
})(jQuery);
