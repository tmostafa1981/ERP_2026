/**
 * ERP Centralized Number Precision & Date/Time Formatting Helper
 * Synchronized with server-side ISystemFormatService settings.
 */
(function (window) {
    'use strict';

    var defaultSettings = {
        amountDecimals: 5,
        quantityDecimals: 5,
        unitPriceDecimals: 5,
        costDecimals: 5,
        percentageDecimals: 5,
        exchangeRateDecimals: 5,
        dateFormat: 'dd/MM/yyyy',
        timeFormat: '24',
        decimalSeparator: '.',
        thousandsSeparator: ',',
        defaultCulture: 'ar-EG',
        excessDecimalsPolicy: 'Round'
    };

    function getSettings() {
        return Object.assign({}, defaultSettings, window.__erpFormatSettings || {});
    }

    function normalizeArabicDigits(str) {
        if (str === null || str === undefined) return '';
        return String(str)
            .replace(/[\u0660-\u0669]/g, function (d) { return String(d.charCodeAt(0) - 0x0660); })
            .replace(/[\u06F0-\u06F9]/g, function (d) { return String(d.charCodeAt(0) - 0x06F0); });
    }

    function parseDecimal(val) {
        if (typeof val === 'number') return isFinite(val) ? val : 0;
        if (val === null || val === undefined) return 0;
        var s = getSettings();
        var str = normalizeArabicDigits(String(val)).trim().replace(/[\u00A0\s]/g, '');
        if (!str) return 0;
        if (s.thousandsSeparator && s.thousandsSeparator !== s.decimalSeparator) {
            str = str.split(s.thousandsSeparator).join('');
        }
        if (s.decimalSeparator === ',') {
            str = str.replace(/,/g, '.');
        }
        var num = parseFloat(str);
        return isNaN(num) ? 0 : num;
    }

    function roundTo(val, decimals) {
        var d = Math.max(0, Math.min(8, parseInt(decimals, 10) || 0));
        var factor = Math.pow(10, d);
        return Math.round((Number(val || 0) + Number.EPSILON) * factor) / factor;
    }

    function formatNumber(val, decimals) {
        var s = getSettings();
        var d = Math.max(0, Math.min(8, parseInt(decimals, 10)));
        if (isNaN(d)) d = s.amountDecimals;

        var num = parseDecimal(val);
        var rounded = roundTo(num, d);
        var fixed = rounded.toFixed(d);
        var parts = fixed.split('.');
        var intPart = parts[0];
        var fracPart = parts.length > 1 ? parts[1] : '';

        if (s.thousandsSeparator) {
            intPart = intPart.replace(/\B(?=(\d{3})+(?!\d))/g, s.thousandsSeparator);
        }

        return d > 0 ? intPart + s.decimalSeparator + fracPart : intPart;
    }

    function pad2(n) { return n < 10 ? '0' + n : String(n); }

    var monthsEn = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
    var monthsAr = ['يناير', 'فبراير', 'مارس', 'أبريل', 'مايو', 'يونيو', 'يوليو', 'أغسطس', 'سبتمبر', 'أكتوبر', 'نوفمبر', 'ديسمبر'];

    function formatDate(val, emptyText) {
        if (!val) return emptyText !== undefined ? emptyText : '-';
        var dt = val instanceof Date ? val : new Date(val);
        if (isNaN(dt.getTime())) {
            var m = String(val).match(/^(\d{4})-(\d{2})-(\d{2})/);
            if (!m) return String(val);
            dt = new Date(parseInt(m[1], 10), parseInt(m[2], 10) - 1, parseInt(m[3], 10));
        }

        var s = getSettings();
        var dd = pad2(dt.getDate());
        var MM = pad2(dt.getMonth() + 1);
        var yyyy = String(dt.getFullYear());
        var isAr = (s.defaultCulture || '').toLowerCase().startsWith('ar');
        var MMM = (isAr ? monthsAr : monthsEn)[dt.getMonth()];

        switch (s.dateFormat) {
            case 'MM/dd/yyyy': return MM + '/' + dd + '/' + yyyy;
            case 'yyyy/MM/dd': return yyyy + '/' + MM + '/' + dd;
            case 'yyyy-MM-dd': return yyyy + '-' + MM + '-' + dd;
            case 'dd-MM-yyyy': return dd + '-' + MM + '-' + yyyy;
            case 'dd MMM yyyy': return dd + ' ' + MMM + ' ' + yyyy;
            case 'dd/MM/yyyy':
            default:
                return dd + '/' + MM + '/' + yyyy;
        }
    }

    function formatTime(val) {
        var dt = val instanceof Date ? val : new Date(val);
        if (isNaN(dt.getTime())) return '';
        var s = getSettings();
        var h = dt.getHours();
        var m = pad2(dt.getMinutes());
        var sec = pad2(dt.getSeconds());
        if (s.timeFormat === '12') {
            var isAr = (s.defaultCulture || '').toLowerCase().startsWith('ar');
            var ampm = h >= 12 ? (isAr ? 'م' : 'PM') : (isAr ? 'ص' : 'AM');
            var h12 = h % 12;
            if (h12 === 0) h12 = 12;
            return pad2(h12) + ':' + m + ':' + sec + ' ' + ampm;
        }
        return pad2(h) + ':' + m + ':' + sec;
    }

    function countDecimals(val) {
        var s = normalizeArabicDigits(String(val || '')).trim();
        var cfg = getSettings();
        var idx = s.lastIndexOf(cfg.decimalSeparator);
        if (idx < 0 && cfg.decimalSeparator !== '.') idx = s.lastIndexOf('.');
        return idx >= 0 ? Math.max(0, s.length - idx - 1) : 0;
    }

    function validateInputPrecision(val, maxDecimals) {
        var s = getSettings();
        var decCount = countDecimals(val);
        var num = parseDecimal(val);
        if (decCount > maxDecimals) {
            if (s.excessDecimalsPolicy === 'Reject') {
                return {
                    valid: false,
                    value: num,
                    message: 'عدد المنازل العشرية المدخل (' + decCount + ') يتجاوز الحد المسموح (' + maxDecimals + ').'
                };
            }
            return { valid: true, value: roundTo(num, maxDecimals), wasRounded: true };
        }
        return { valid: true, value: num, wasRounded: false };
    }

    window.ErpFormat = {
        get settings() { return getSettings(); },
        parseDecimal: parseDecimal,
        roundTo: roundTo,
        formatNumber: formatNumber,
        formatAmount: function (v) { return formatNumber(v, getSettings().amountDecimals); },
        formatQuantity: function (v) { return formatNumber(v, getSettings().quantityDecimals); },
        formatUnitPrice: function (v) { return formatNumber(v, getSettings().unitPriceDecimals); },
        formatCost: function (v) { return formatNumber(v, getSettings().costDecimals); },
        formatPercentage: function (v) { return formatNumber(v, getSettings().percentageDecimals); },
        formatExchangeRate: function (v) { return formatNumber(v, getSettings().exchangeRateDecimals); },
        formatDate: formatDate,
        formatTime: formatTime,
        formatDateTime: function (v) { return formatDate(v) + ' ' + formatTime(v); },
        validateInputPrecision: validateInputPrecision,
        enhanceDateInputs: enhanceDateInputs
    };

    function enhanceSingleDateInput(input) {
        if (!input || input.dataset.erpDateEnhanced === '1' || input.type !== 'date') return;
        input.dataset.erpDateEnhanced = '1';

        var parent = input.parentNode;
        if (!parent) return;

        // Avoid wrapping if already inside .erp-date-wrap
        var wrapper = document.createElement('div');
        wrapper.className = 'erp-date-wrap position-relative d-flex align-items-center';
        if (input.classList.contains('w-100') || !parent.classList.contains('input-group')) {
            wrapper.style.width = '100%';
        } else {
            wrapper.style.flex = '1 1 auto';
        }

        parent.insertBefore(wrapper, input);
        wrapper.appendChild(input);

        var overlay = document.createElement('span');
        overlay.className = 'erp-date-overlay font-monospace';
        overlay.style.cssText = 'position:absolute;top:50%;transform:translateY(-50%);pointer-events:none;font-size:inherit;color:inherit;z-index:2;white-space:nowrap;direction:ltr;text-align:left;left:0.65rem;right:2.4rem;overflow:hidden;text-overflow:ellipsis;';
        wrapper.appendChild(overlay);

        input.style.direction = 'ltr';
        input.style.textAlign = 'left';
        input.style.color = 'transparent';
        input.style.caretColor = 'transparent';

        function sync() {
            var val = input.value;
            overlay.textContent = val ? formatDate(val, '') : (input.placeholder || getSettings().dateFormat);
            overlay.style.opacity = val ? '1' : '0.55';
        }

        input.addEventListener('input', sync);
        input.addEventListener('change', sync);
        input.addEventListener('click', function () {
            if (typeof input.showPicker === 'function') {
                try { input.showPicker(); } catch (e) { }
            }
        });

        // Observe programmatic value changes (e.g. Vue v-model updates)
        var lastVal = input.value;
        setInterval(function () {
            if (input.value !== lastVal) {
                lastVal = input.value;
                sync();
            }
        }, 250);

        sync();
    }

    function enhanceDateInputs(root) {
        var scope = root || document;
        var inputs = scope.querySelectorAll('input[type="date"]');
        for (var i = 0; i < inputs.length; i++) {
            enhanceSingleDateInput(inputs[i]);
        }
    }

    if (typeof document !== 'undefined') {
        document.addEventListener('DOMContentLoaded', function () {
            enhanceDateInputs(document);
            if (typeof MutationObserver !== 'undefined') {
                var obs = new MutationObserver(function (mutations) {
                    for (var i = 0; i < mutations.length; i++) {
                        var added = mutations[i].addedNodes;
                        for (var j = 0; j < added.length; j++) {
                            if (added[j].nodeType === 1) {
                                if (added[j].matches && added[j].matches('input[type="date"]')) {
                                    enhanceSingleDateInput(added[j]);
                                } else if (added[j].querySelectorAll) {
                                    enhanceDateInputs(added[j]);
                                }
                            }
                        }
                    }
                });
                obs.observe(document.body, { childList: true, subtree: true });
            }
        });
    }
})(window);
