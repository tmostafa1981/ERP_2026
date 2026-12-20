(function () {
    'use strict';

    if (window.ErpTxNav) return;

    const state = {
        barEl: null,
        navData: null,
        isLoading: false,
        isNavigating: false,
        autoDirty: false,
        dirtyGuard: null // { isDirty: () => bool, onSave: async () => bool }
    };

    function isRtl() {
        return state.barEl && state.barEl.dataset.isRtl === 'true';
    }

    function setLoading(loading) {
        state.isLoading = loading;
        const spinner = document.getElementById('txNavSpinner');
        if (spinner) {
            spinner.classList.toggle('d-none', !loading);
        }
        if (loading) {
            ['txNavBtnFirst', 'txNavBtnPrev', 'txNavBtnNext', 'txNavBtnLast', 'txNavSearchBtn'].forEach(id => {
                const el = document.getElementById(id);
                if (el) el.disabled = true;
            });
        } else {
            applyButtonsState();
            const searchBtn = document.getElementById('txNavSearchBtn');
            if (searchBtn) searchBtn.disabled = false;
        }
    }

    function showFeedback(message, type) {
        const box = document.getElementById('txNavFeedback');
        const txt = document.getElementById('txNavFeedbackText');
        if (!box || !txt) return;

        box.classList.remove('d-none', 'alert-warning', 'alert-danger', 'alert-info');
        box.classList.add(type === 'danger' ? 'alert-danger' : (type === 'info' ? 'alert-info' : 'alert-warning'));
        txt.textContent = message;
    }

    function hideFeedback() {
        const box = document.getElementById('txNavFeedback');
        if (box) box.classList.add('d-none');
    }

    function applyButtonsState() {
        const d = state.navData;
        const btnFirst = document.getElementById('txNavBtnFirst');
        const btnPrev = document.getElementById('txNavBtnPrev');
        const btnNext = document.getElementById('txNavBtnNext');
        const btnLast = document.getElementById('txNavBtnLast');
        const emptyHint = document.getElementById('txNavEmptyHint');

        if (!d || !d.hasAnyDocuments) {
            if (btnFirst) btnFirst.disabled = true;
            if (btnPrev) btnPrev.disabled = true;
            if (btnNext) btnNext.disabled = true;
            if (btnLast) btnLast.disabled = true;
            if (emptyHint) emptyHint.classList.remove('d-none');
            return;
        }

        if (emptyHint) emptyHint.classList.add('d-none');

        if (btnFirst) {
            btnFirst.disabled = !d.firstUrl || d.isFirst === true;
            btnFirst.dataset.targetUrl = d.firstUrl || '';
        }
        if (btnPrev) {
            btnPrev.disabled = !d.previousUrl || !d.hasPrevious;
            btnPrev.dataset.targetUrl = d.previousUrl || '';
        }
        if (btnNext) {
            btnNext.disabled = !d.nextUrl || !d.hasNext;
            btnNext.dataset.targetUrl = d.nextUrl || '';
        }
        if (btnLast) {
            btnLast.disabled = !d.lastUrl || d.isLast === true;
            btnLast.dataset.targetUrl = d.lastUrl || '';
        }

        // Hydrate metadata strip if returned from server
        if (d.currentNumber) {
            const el = document.getElementById('txNavDocNumber');
            if (el) el.textContent = d.currentNumber;
        }
        if (d.currentDate) {
            const el = document.getElementById('txNavDocDate');
            const wrap = document.getElementById('txNavDocDateWrap');
            if (el) el.textContent = d.currentDate;
            if (wrap) wrap.classList.remove('d-none');
        }
        if (d.transactionTypeName) {
            const el = document.getElementById('txNavTypeName');
            const wrap = document.getElementById('txNavTypeWrap');
            if (el) el.textContent = d.transactionTypeName;
            if (wrap) wrap.classList.remove('d-none');
        }
        if (d.branchName) {
            const el = document.getElementById('txNavBranchName');
            const wrap = document.getElementById('txNavBranchWrap');
            if (el) el.textContent = d.branchName;
            if (wrap) wrap.classList.remove('d-none');
        }
    }

    function hasUnsavedChanges() {
        if (state.dirtyGuard && typeof state.dirtyGuard.isDirty === 'function') {
            try {
                if (state.dirtyGuard.isDirty()) return true;
            } catch { /* ignore */ }
        }
        return state.autoDirty === true;
    }

    async function confirmUnsavedBeforeNavigate(targetUrl) {
        if (!hasUnsavedChanges()) {
            performNavigate(targetUrl);
            return;
        }

        const rtl = isRtl();
        const canSave = !!(state.dirtyGuard && typeof state.dirtyGuard.onSave === 'function');

        if (window.Swal && typeof window.Swal.fire === 'function') {
            const result = await window.Swal.fire({
                icon: 'warning',
                title: rtl ? 'توجد تعديلات غير محفوظة' : 'Unsaved Changes',
                text: rtl
                    ? 'لقد قمت بتعديل هذا المستند ولم تقم بالحفظ بعد. ماذا تريد أن تفعل قبل الانتقال؟'
                    : 'You have unsaved changes on this document. What would you like to do before navigating?',
                showDenyButton: true,
                showCancelButton: true,
                showConfirmButton: canSave,
                confirmButtonText: rtl ? 'حفظ والانتقال' : 'Save & Navigate',
                denyButtonText: rtl ? 'تجاهل التعديلات والانتقال' : 'Discard & Navigate',
                cancelButtonText: rtl ? 'إلغاء' : 'Cancel',
                confirmButtonColor: '#0d6efd',
                denyButtonColor: '#dc3545',
                cancelButtonColor: '#6c757d',
                reverseButtons: rtl
            });

            if (result.isConfirmed && canSave) {
                setLoading(true);
                try {
                    const saved = await state.dirtyGuard.onSave();
                    if (saved !== false) {
                        state.autoDirty = false;
                        performNavigate(targetUrl);
                    } else {
                        setLoading(false);
                    }
                } catch {
                    setLoading(false);
                }
            } else if (result.isDenied) {
                state.autoDirty = false;
                performNavigate(targetUrl);
            }
            // If cancelled, stay on page
            return;
        }

        // Fallback if SweetAlert2 is unavailable
        const msg = rtl
            ? 'توجد تعديلات غير محفوظة. هل تريد تجاهل التعديلات والانتقال إلى المستند الآخر؟'
            : 'You have unsaved changes. Discard changes and navigate?';
        if (window.confirm(msg)) {
            state.autoDirty = false;
            performNavigate(targetUrl);
        }
    }

    function performNavigate(targetUrl) {
        if (!targetUrl || state.isNavigating) return;
        state.isNavigating = true;
        setLoading(true);
        window.location.href = targetUrl;
    }

    async function loadNavigationState() {
        const bar = state.barEl;
        if (!bar) return;

        const params = new URLSearchParams();
        params.set('entityKind', bar.dataset.entityKind || '');
        if (bar.dataset.currentId) params.set('currentId', bar.dataset.currentId);
        if (bar.dataset.transactionTypeId) params.set('transactionTypeId', bar.dataset.transactionTypeId);
        if (bar.dataset.voucherType) params.set('voucherType', bar.dataset.voucherType);
        if (bar.dataset.fiscalYearId) params.set('fiscalYearId', bar.dataset.fiscalYearId);
        params.set('mode', bar.dataset.mode || 'Details');

        setLoading(true);
        try {
            const resp = await fetch(`/api/transaction-navigation/state?${params.toString()}`, {
                method: 'GET',
                headers: { 'Accept': 'application/json' },
                credentials: 'same-origin'
            });

            if (!resp.ok) {
                state.navData = null;
                setLoading(false);
                return;
            }

            state.navData = await resp.json();
        } catch {
            state.navData = null;
        } finally {
            setLoading(false);
        }
    }

    async function executeSearch() {
        const bar = state.barEl;
        const input = document.getElementById('txNavSearchInput');
        if (!bar || !input || state.isLoading || state.isNavigating) return;

        const term = (input.value || '').trim();
        if (!term) {
            showFeedback(isRtl() ? 'يرجى إدخال رقم المستند للبحث.' : 'Please enter a document number.', 'warning');
            input.focus();
            return;
        }

        hideFeedback();
        setLoading(true);

        const params = new URLSearchParams();
        params.set('entityKind', bar.dataset.entityKind || '');
        params.set('documentNumber', term);
        if (bar.dataset.transactionTypeId) params.set('transactionTypeId', bar.dataset.transactionTypeId);
        if (bar.dataset.voucherType) params.set('voucherType', bar.dataset.voucherType);
        if (bar.dataset.fiscalYearId) params.set('fiscalYearId', bar.dataset.fiscalYearId);
        params.set('mode', bar.dataset.mode || 'Details');

        try {
            const resp = await fetch(`/api/transaction-navigation/search?${params.toString()}`, {
                method: 'GET',
                headers: { 'Accept': 'application/json' },
                credentials: 'same-origin'
            });

            if (!resp.ok) {
                setLoading(false);
                showFeedback(isRtl() ? 'تعذر تنفيذ البحث حالياً.' : 'Unable to perform search right now.', 'danger');
                return;
            }

            const result = await resp.json();
            setLoading(false);

            if (result && result.found && result.targetUrl) {
                await confirmUnsavedBeforeNavigate(result.targetUrl);
            } else {
                showFeedback(
                    (result && result.errorMessage) || (isRtl() ? 'المستند غير موجود.' : 'Document not found.'),
                    'warning'
                );
            }
        } catch {
            setLoading(false);
            showFeedback(isRtl() ? 'حدث خطأ أثناء الاتصال بالخادم.' : 'Network error while searching.', 'danger');
        }
    }

    function attachAutoDirtyTracking() {
        const bar = state.barEl;
        if (!bar) return;

        const screenMode = (bar.dataset.screenMode || '').toLowerCase();
        if (screenMode !== 'create' && screenMode !== 'edit') return;

        // Track user edits on any input/select/textarea outside the navigation bar itself
        const onUserEdit = function (e) {
            const target = e.target;
            if (!target || bar.contains(target)) return;
            if (target.closest && target.closest('.modal')) return;
            if (target.matches && target.matches('input, select, textarea')) {
                if (target.type === 'hidden') return;
                state.autoDirty = true;
            }
        };

        document.addEventListener('change', onUserEdit, true);
        document.addEventListener('input', onUserEdit, true);
    }

    function init() {
        const bar = document.getElementById('erpTxNavBar');
        if (!bar) return;

        state.barEl = bar;

        ['txNavBtnFirst', 'txNavBtnPrev', 'txNavBtnNext', 'txNavBtnLast'].forEach(id => {
            const btn = document.getElementById(id);
            if (!btn) return;
            btn.addEventListener('click', function () {
                if (btn.disabled || state.isLoading || state.isNavigating) return;
                const url = btn.dataset.targetUrl;
                if (!url) return;
                confirmUnsavedBeforeNavigate(url);
            });
        });

        const searchBtn = document.getElementById('txNavSearchBtn');
        const searchInput = document.getElementById('txNavSearchInput');

        if (searchBtn) {
            searchBtn.addEventListener('click', executeSearch);
        }
        if (searchInput) {
            searchInput.addEventListener('keydown', function (e) {
                if (e.key === 'Enter') {
                    e.preventDefault();
                    executeSearch();
                }
            });
            searchInput.addEventListener('input', hideFeedback);
        }

        attachAutoDirtyTracking();
        attachNavigationShortcuts();
        loadNavigationState();
    }

    function attachNavigationShortcuts() {
        if (window.ErpUI && typeof window.ErpUI.registerShortcut === 'function') {
            window.ErpUI.registerShortcut({ keys: 'Alt + PageUp', descriptionAr: 'الانتقال للمستند السابق', descriptionEn: 'Go to Previous Document', scopeAr: 'شريط التنقل', scopeEn: 'Doc Nav', group: 'nav' });
            window.ErpUI.registerShortcut({ keys: 'Alt + PageDown', descriptionAr: 'الانتقال للمستند التالي', descriptionEn: 'Go to Next Document', scopeAr: 'شريط التنقل', scopeEn: 'Doc Nav', group: 'nav' });
            window.ErpUI.registerShortcut({ keys: 'Alt + Home', descriptionAr: 'الانتقال لأول مستند', descriptionEn: 'Go to First Document', scopeAr: 'شريط التنقل', scopeEn: 'Doc Nav', group: 'nav' });
            window.ErpUI.registerShortcut({ keys: 'Alt + End', descriptionAr: 'الانتقال لآخر مستند', descriptionEn: 'Go to Last Document', scopeAr: 'شريط التنقل', scopeEn: 'Doc Nav', group: 'nav' });
        }

        document.addEventListener('keydown', function (e) {
            if (!e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
            var btnId = null;
            if (e.code === 'PageUp' || e.key === 'PageUp') btnId = 'txNavBtnPrev';
            else if (e.code === 'PageDown' || e.key === 'PageDown') btnId = 'txNavBtnNext';
            else if (e.code === 'Home' || e.key === 'Home') btnId = 'txNavBtnFirst';
            else if (e.code === 'End' || e.key === 'End') btnId = 'txNavBtnLast';

            if (!btnId) return;
            var btn = document.getElementById(btnId);
            if (btn && !btn.disabled) {
                e.preventDefault();
                btn.click();
            }
        });
    }

    window.ErpTxNav = {
        init: init,
        reload: loadNavigationState,
        markDirty: function () { state.autoDirty = true; },
        markClean: function () { state.autoDirty = false; },
        isDirty: hasUnsavedChanges,
        registerDirtyGuard: function (guard) {
            state.dirtyGuard = guard;
        }
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
