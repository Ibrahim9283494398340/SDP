// Azerbaijani messages for jQuery Validation's own checks (required, min,
// max, number ...) used by inputs with HTML attributes like min="0".
(function ($) {
    'use strict';

    if (!$ || !$.validator) {
        return;
    }

    $.extend($.validator.messages, {
        required: 'Bu xana doldurulmalıdır.',
        remote: 'Bu xananı düzəldin.',
        email: 'Düzgün e-poçt ünvanı yazın.',
        url: 'Düzgün URL yazın.',
        date: 'Düzgün tarix yazın.',
        dateISO: 'Düzgün tarix yazın (ISO).',
        number: 'Düzgün rəqəm yazın.',
        digits: 'Yalnız rəqəm yazın.',
        equalTo: 'Eyni dəyəri təkrar yazın.',
        maxlength: $.validator.format('Ən çoxu {0} simvol yazın.'),
        minlength: $.validator.format('Ən azı {0} simvol yazın.'),
        rangelength: $.validator.format('{0} ilə {1} arasında simvol yazın.'),
        range: $.validator.format('{0} ilə {1} arasında dəyər yazın.'),
        max: $.validator.format('{0} və ya daha kiçik dəyər yazın.'),
        min: $.validator.format('{0} və ya daha böyük dəyər yazın.'),
        step: $.validator.format('{0} addımına uyğun dəyər yazın.')
    });
})(window.jQuery);
