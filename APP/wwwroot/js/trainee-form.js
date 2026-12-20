/* Trainee registration form: repeatable education / document rows, date -> duration helpers, double-submit guard. */
(function ($) {
    'use strict';
    var $f = $('#traineeForm'); if (!$f.length) return;

    // ---- education rows (re-index so MVC binds Education[i])
    function reindex() {
        $('#eduRows .training-repeat-row').each(function (i) {
            $(this).find('[name]').each(function () { this.name = this.name.replace(/Education\[\d+\]/, 'Education[' + i + ']'); });
        });
    }
    $('#eduAdd').on('click', function () {
        var $first = $('#eduRows .training-repeat-row:first'), $n = $first.clone();
        $n.find('input').val('');
        $('#eduRows').append($n); reindex();
    });
    $('#eduRows').on('click', '.edu-del', function () {
        if ($('#eduRows .training-repeat-row').length > 1) $(this).closest('.training-repeat-row').remove();
        else $(this).closest('.training-repeat-row').find('input[type!=hidden]').val('');
        reindex();
    });

    // ---- documents
    $('#docAdd').on('click', function () {
        var $n = $('#docRows .training-repeat-row:first').clone(); $n.find('input[type=file]').val('');
        $('#docRows').append($n);
    });
    $('#docRows').on('click', '.doc-del', function () {
        if ($('#docRows .training-repeat-row').length > 1) $(this).closest('.training-repeat-row').remove();
        else $(this).closest('.training-repeat-row').find('input[type=file]').val('');
    });

    // ---- duration <-> dates (inclusive days). The user can still override the value.
    var $s = $('#StartDate'), $e = $('#EndDate'), $d = $('#DurationDays'), $j = $('#JoiningDate');
    function fmt(dt) { return dt.toISOString().slice(0, 10); }
    function diff() {
        if ($s.val() && $e.val()) {
            var n = Math.round((new Date($e.val()) - new Date($s.val())) / 86400000) + 1;
            $d.val(n > 0 ? n : '');
        }
    }
    $s.add($e).on('change', diff);
    $d.on('change', function () {
        var n = parseInt($d.val(), 10);
        if ($s.val() && n > 0) { var dt = new Date($s.val()); dt.setDate(dt.getDate() + n - 1); $e.val(fmt(dt)); }
    });
    $j.on('change', function () { if (!$s.val()) $s.val($j.val()); });

    // ---- client-side required check (server validates everything again)
    $f.on('submit', function (ev) {
        var bad = [];
        $f.find('[required]').each(function () { if (!$.trim($(this).val())) bad.push($(this).closest('div').find('label').first().text().replace('*', '').trim()); });
        if (bad.length) { ev.preventDefault(); alert('Please fill: ' + bad.join(', ')); return; }
        if ($s.val() && $e.val() && $e.val() < $s.val()) { ev.preventDefault(); alert('Expected end date cannot be before the training start date.'); return; }
        $('#traineeSave').prop('disabled', true);
    });
})(jQuery);
