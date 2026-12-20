/**
 * ERP 2026 — Enterprise Design System UI Runtime (ErpUI)
 * Unified Shell, Sidebar Search, Active Route Highlight, Multi-Tab Workspace,
 * Toast Notifications, Confirmation Dialogs, Keyboard Shortcuts & Grid Helpers.
 */
(function (window, document, $) {
    'use strict';

    var isRtl = function () {
        return document.documentElement.getAttribute('dir') === 'rtl';
    };

    var T = function (ar, en) {
        return isRtl() ? ar : en;
    };

    var escapeHtml = function (str) {
        if (str === null || str === undefined) return '';
        return String(str)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    };

    // =========================================================================
    // 1. ERP Toast Notifications (ARIA-live, RTL/LTR aware)
    // =========================================================================
    function ensureToastContainer() {
        var el = document.getElementById('erpToastContainer');
        if (!el) {
            el = document.createElement('div');
            el.id = 'erpToastContainer';
            el.className = 'erp-toast-container';
            el.setAttribute('aria-live', 'polite');
            el.setAttribute('aria-atomic', 'false');
            document.body.appendChild(el);
        }
        return el;
    }

    function toast(type, title, message, durationMs) {
        var variant = type || 'info';
        if (variant === 'error') variant = 'danger';
        var icons = {
            success: 'fa-solid fa-circle-check',
            warning: 'fa-solid fa-triangle-exclamation',
            danger: 'fa-solid fa-circle-exclamation',
            info: 'fa-solid fa-circle-info'
        };
        var container = ensureToastContainer();
        var item = document.createElement('div');
        item.className = 'erp-toast is-' + variant;
        item.setAttribute('role', variant === 'danger' ? 'alert' : 'status');
        item.innerHTML =
            '<span class="erp-toast-icon"><i class="' + (icons[variant] || icons.info) + '"></i></span>' +
            '<div class="erp-toast-body">' +
                (title ? '<div class="erp-toast-title">' + escapeHtml(title) + '</div>' : '') +
                (message ? '<div class="erp-toast-msg">' + escapeHtml(message) + '</div>' : '') +
            '</div>' +
            '<button type="button" class="erp-toast-close" aria-label="' + T('إغلاق', 'Close') + '">&times;</button>';

        var remove = function () {
            if (item.parentNode) item.parentNode.removeChild(item);
        };
        item.querySelector('.erp-toast-close').addEventListener('click', remove);
        container.appendChild(item);

        var timeout = typeof durationMs === 'number' ? durationMs : (variant === 'danger' ? 6500 : 4200);
        if (timeout > 0) {
            setTimeout(remove, timeout);
        }
    }

    // =========================================================================
    // 2. ERP Confirmation Dialog (Promise-based, Accessible)
    // =========================================================================
    function confirmDialog(options) {
        options = options || {};
        var title = options.title || T('تأكيد العملية', 'Confirm Action');
        var message = options.message || T('هل أنت متأكد من المتابعة؟', 'Are you sure you want to continue?');
        var confirmText = options.confirmText || T('تأكيد', 'Confirm');
        var cancelText = options.cancelText || T('إلغاء', 'Cancel');
        var variant = options.variant || 'primary'; // primary | danger | warning

        return new Promise(function (resolve) {
            var modalId = 'erpConfirmDialogModal';
            var existing = document.getElementById(modalId);
            if (existing) existing.remove();

            var iconClass = variant === 'danger'
                ? 'fa-solid fa-triangle-exclamation text-danger'
                : (variant === 'warning' ? 'fa-solid fa-circle-exclamation text-warning' : 'fa-solid fa-circle-question text-primary');
            var btnClass = variant === 'danger' ? 'btn-erp-danger' : 'btn-erp-primary';

            var wrapper = document.createElement('div');
            wrapper.innerHTML =
                '<div class="modal fade erp-modal" id="' + modalId + '" tabindex="-1" aria-hidden="true">' +
                    '<div class="modal-dialog modal-dialog-centered modal-sm" style="max-width:420px;">' +
                        '<div class="modal-content">' +
                            '<div class="modal-header">' +
                                '<h6 class="modal-title"><i class="' + iconClass + '"></i><span>' + escapeHtml(title) + '</span></h6>' +
                                '<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="' + escapeHtml(cancelText) + '"></button>' +
                            '</div>' +
                            '<div class="modal-body">' +
                                '<p class="mb-0" style="font-size:13px;color:var(--erp-text-primary);">' + escapeHtml(message) + '</p>' +
                            '</div>' +
                            '<div class="modal-footer">' +
                                '<button type="button" class="btn btn-erp-outline" data-erp-confirm-cancel>' + escapeHtml(cancelText) + '</button>' +
                                '<button type="button" class="btn ' + btnClass + '" data-erp-confirm-ok>' + escapeHtml(confirmText) + '</button>' +
                            '</div>' +
                        '</div>' +
                    '</div>' +
                '</div>';

            var modalEl = wrapper.firstChild;
            document.body.appendChild(modalEl);

            var settled = false;
            var bsModal = new window.bootstrap.Modal(modalEl, { backdrop: 'static', keyboard: true });

            modalEl.querySelector('[data-erp-confirm-ok]').addEventListener('click', function () {
                if (settled) return;
                settled = true;
                bsModal.hide();
                resolve(true);
            });

            modalEl.querySelector('[data-erp-confirm-cancel]').addEventListener('click', function () {
                if (settled) return;
                settled = true;
                bsModal.hide();
                resolve(false);
            });

            modalEl.addEventListener('hidden.bs.modal', function () {
                if (!settled) {
                    settled = true;
                    resolve(false);
                }
                modalEl.remove();
            });

            bsModal.show();
        });
    }

    // =========================================================================
    // 3. ERP Keyboard Shortcuts Registry & Cheatsheet Modal
    // =========================================================================
    var registeredShortcuts = [
        { keys: 'Ctrl + K', descriptionAr: 'البحث السريع في القوائم الجانبية', descriptionEn: 'Focus Sidebar Menu Search', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Ctrl + B', descriptionAr: 'إظهار / إخفاء القائمة الجانبية', descriptionEn: 'Toggle Sidebar Navigation', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Alt + H', descriptionAr: 'الذهاب السريع للوحة التحكم', descriptionEn: 'Go to Dashboard', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Alt + D', descriptionAr: 'فتح سجل المستندات والحركات', descriptionEn: 'Open Documents List', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Alt + W', descriptionAr: 'إغلاق التبويب النشط في شريط الشاشات', descriptionEn: 'Close Active Working Tab', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Alt + [ / ]', descriptionAr: 'التنقل بين التبويبات المفتوحة (السابق / التالي)', descriptionEn: 'Switch Previous / Next Open Tab', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Alt + L', descriptionAr: 'تبديل لغة الواجهة (عربي / إنجليزي)', descriptionEn: 'Switch UI Language (AR / EN)', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Esc', descriptionAr: 'إغلاق أي نافذة منبثقة أو قائمة مفتوحة', descriptionEn: 'Close Open Modal or Dropdown', scopeAr: 'عام', scopeEn: 'Global', group: 'global' },
        { keys: 'Shift + ?', descriptionAr: 'عرض دليل اختصارات لوحة المفاتيح', descriptionEn: 'Open Keyboard Shortcuts Guide', scopeAr: 'عام', scopeEn: 'Global', group: 'global' }
    ];

    function registerShortcut(def) {
        if (!def || !def.keys) return;
        registeredShortcuts = registeredShortcuts.filter(function (s) { return s.keys !== def.keys; });
        registeredShortcuts.push({
            keys: def.keys,
            descriptionAr: def.descriptionAr || def.description || '',
            descriptionEn: def.descriptionEn || def.description || '',
            scopeAr: def.scopeAr || def.scope || 'الشاشة الحالية',
            scopeEn: def.scopeEn || def.scope || 'Current Screen',
            group: def.group || 'screen',
            handler: def.handler
        });
    }

    function openShortcutsModal() {
        var modalId = 'erpShortcutsModal';
        var existing = document.getElementById(modalId);
        if (existing) existing.remove();

        // Order: Current Screen -> Document Navigation -> Global
        var groupOrder = { screen: 0, nav: 1, global: 2 };
        var sorted = registeredShortcuts.slice().sort(function (a, b) {
            var ga = groupOrder[a.group] !== undefined ? groupOrder[a.group] : 1;
            var gb = groupOrder[b.group] !== undefined ? groupOrder[b.group] : 1;
            return ga - gb;
        });

        var rows = '';
        var lastGroup = null;
        sorted.forEach(function (s) {
            var grp = s.group || 'screen';
            if (grp !== lastGroup) {
                lastGroup = grp;
                var grpTitle = grp === 'screen'
                    ? T('اختصارات الشاشة الحالية', 'Current Screen Shortcuts')
                    : (grp === 'nav'
                        ? T('التنقل بين المستندات', 'Document Navigation')
                        : T('الاختصارات العامة وشريط التبويبات', 'Global & Tabs Shortcuts'));
                rows += '<tr class="table-light"><td colspan="3" class="fw-bold small text-primary py-1 px-3">' + escapeHtml(grpTitle) + '</td></tr>';
            }
            var desc = isRtl() ? s.descriptionAr : s.descriptionEn;
            var scope = isRtl() ? (s.scopeAr || 'الشاشة الحالية') : (s.scopeEn || 'Current Screen');
            rows += '<tr>' +
                '<td class="text-nowrap"><kbd class="erp-kbd" dir="ltr">' + escapeHtml(s.keys) + '</kbd></td>' +
                '<td>' + escapeHtml(desc) + '</td>' +
                '<td class="text-muted small text-nowrap">' + escapeHtml(scope) + '</td>' +
            '</tr>';
        });

        var wrapper = document.createElement('div');
        wrapper.innerHTML =
            '<div class="modal fade erp-modal" id="' + modalId + '" tabindex="-1" aria-hidden="true">' +
                '<div class="modal-dialog modal-dialog-centered modal-dialog-scrollable" style="max-width:580px;">' +
                    '<div class="modal-content">' +
                        '<div class="modal-header">' +
                            '<h6 class="modal-title"><i class="fa-regular fa-keyboard text-primary"></i> ' + T('اختصارات لوحة المفاتيح', 'Keyboard Shortcuts') + '</h6>' +
                            '<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button>' +
                        '</div>' +
                        '<div class="modal-body p-0">' +
                            '<table class="table table-sm erp-grid mb-0">' +
                                '<thead><tr>' +
                                    '<th style="width:145px;">' + T('الاختصار', 'Shortcut') + '</th>' +
                                    '<th>' + T('الوظيفة', 'Action') + '</th>' +
                                    '<th style="width:115px;">' + T('النطاق', 'Scope') + '</th>' +
                                '</tr></thead>' +
                                '<tbody>' + rows + '</tbody>' +
                            '</table>' +
                        '</div>' +
                        '<div class="modal-footer py-1 px-3 justify-content-between small text-muted">' +
                            '<span><i class="fa-solid fa-circle-info me-1 text-primary"></i>' + T('تعمل جميع الاختصارات بلوحة المفاتيح العربية أو الإنجليزية', 'All shortcuts work on both Arabic and English keyboard layouts') + '</span>' +
                            '<button type="button" class="btn btn-erp-outline btn-sm py-0 px-2" data-bs-dismiss="modal">' + T('إغلاق', 'Close') + '</button>' +
                        '</div>' +
                    '</div>' +
                '</div>' +
            '</div>';

        var modalEl = wrapper.firstChild;
        document.body.appendChild(modalEl);
        var bsModal = new window.bootstrap.Modal(modalEl);
        modalEl.addEventListener('hidden.bs.modal', function () { modalEl.remove(); });
        bsModal.show();
    }

    // =========================================================================
    // 4. Unified Sidebar Controller (Collapse, Active Route, Search, Ctrl+B)
    // =========================================================================
    function toggleSidebar() {
        var sidebar = document.getElementById('erpSidebar');
        var overlay = document.getElementById('sidebarOverlay');
        if (!sidebar) return;

        if (window.innerWidth < 992) {
            sidebar.classList.toggle('mobile-open');
            if (overlay) overlay.classList.toggle('active');
        } else {
            sidebar.classList.toggle('collapsed');
            try {
                localStorage.setItem('erp_sidebar_collapsed', sidebar.classList.contains('collapsed') ? 'true' : 'false');
            } catch (e) { }
        }
    }

    function initSidebar() {
        var sidebar = document.getElementById('erpSidebar');
        if (!sidebar) return;

        // Restore persisted desktop collapsed state
        try {
            if (window.innerWidth >= 992 && localStorage.getItem('erp_sidebar_collapsed') === 'true') {
                sidebar.classList.add('collapsed');
            }
        } catch (e) { }

        // Remove pre-render transition lock
        requestAnimationFrame(function () {
            document.documentElement.classList.remove('no-sidebar-transition');
        });

        var toggleBtn = document.getElementById('sidebarToggleBtn');
        var innerBtn = document.getElementById('sidebarInnerToggleBtn');
        var overlay = document.getElementById('sidebarOverlay');

        if (toggleBtn) toggleBtn.addEventListener('click', toggleSidebar);
        if (innerBtn) innerBtn.addEventListener('click', toggleSidebar);
        if (overlay) {
            overlay.addEventListener('click', function () {
                sidebar.classList.remove('mobile-open');
                overlay.classList.remove('active');
            });
        }

        // Highlight active route & auto-expand parent submenu
        highlightActiveSidebarLink(sidebar);

        // Live Sidebar Menu Search
        initSidebarSearch(sidebar);
    }

    function highlightActiveSidebarLink(sidebar) {
        var currentPath = (window.location.pathname || '/').toLowerCase().replace(/\/+$/, '') || '/';
        var currentParams = new URLSearchParams(window.location.search);
        var links = sidebar.querySelectorAll('a.erp-nav-link[href]');
        var bestMatch = null;
        var bestScore = -1;

        links.forEach(function (link) {
            link.classList.remove('active');
            var href = link.getAttribute('href');
            if (!href || href.startsWith('#')) return;

            try {
                var url = new URL(href, window.location.origin);
                var linkPath = url.pathname.toLowerCase().replace(/\/+$/, '') || '/';
                var score = -1;

                if (linkPath === currentPath) {
                    score = 100;
                    // Bonus if query params (module / type) match
                    var matchParams = true;
                    var paramCount = 0;
                    url.searchParams.forEach(function (val, key) {
                        paramCount++;
                        if ((currentParams.get(key) || '').toLowerCase() !== val.toLowerCase()) {
                            matchParams = false;
                        }
                    });
                    if (paramCount > 0) {
                        score = matchParams ? 150 + paramCount : 40;
                    }
                } else if (linkPath !== '/' && currentPath.startsWith(linkPath + '/')) {
                    score = 50 + linkPath.length;
                }

                if (score > bestScore) {
                    bestScore = score;
                    bestMatch = link;
                }
            } catch (e) { }
        });

        if (bestMatch) {
            bestMatch.classList.add('active');
            var parentSubmenu = bestMatch.closest('ul.erp-submenu');
            if (parentSubmenu) {
                parentSubmenu.classList.add('show');
                var trigger = sidebar.querySelector('a[href="#' + parentSubmenu.id + '"]');
                if (trigger) {
                    trigger.setAttribute('aria-expanded', 'true');
                }
            }
            // Scroll active link into view gently inside sidebar
            try {
                bestMatch.scrollIntoView({ block: 'nearest' });
            } catch (e) { }
        }
    }

    function initSidebarSearch(sidebar) {
        var input = document.getElementById('erpSidebarSearchInput');
        var clearBtn = document.getElementById('erpSidebarSearchClear');
        var emptyEl = document.getElementById('erpSidebarSearchEmpty');
        if (!input) return;

        var filterMenu = function () {
            var q = (input.value || '').trim().toLowerCase();
            if (clearBtn) clearBtn.classList.toggle('visible', q.length > 0);

            var topItems = sidebar.querySelectorAll('.erp-sidebar-nav > li.erp-nav-item');
            var visibleCount = 0;

            topItems.forEach(function (li) {
                var submenu = li.querySelector('ul.erp-submenu');
                var parentTrigger = li.querySelector(':scope > a.erp-nav-link');

                if (!q) {
                    li.style.display = '';
                    if (submenu) {
                        submenu.querySelectorAll('li').forEach(function (subLi) { subLi.style.display = ''; });
                        var hasActive = submenu.querySelector('a.active');
                        if (!hasActive) {
                            submenu.classList.remove('show');
                            if (parentTrigger) parentTrigger.setAttribute('aria-expanded', 'false');
                        }
                    }
                    visibleCount++;
                    return;
                }

                var parentText = (parentTrigger ? parentTrigger.textContent : '').toLowerCase();
                var parentMatches = parentText.indexOf(q) !== -1;

                if (!submenu) {
                    li.style.display = parentMatches ? '' : 'none';
                    if (parentMatches) visibleCount++;
                } else {
                    var anyChildMatches = false;
                    submenu.querySelectorAll('li').forEach(function (subLi) {
                        var txt = (subLi.textContent || '').toLowerCase();
                        var match = parentMatches || txt.indexOf(q) !== -1;
                        subLi.style.display = match ? '' : 'none';
                        if (match) anyChildMatches = true;
                    });

                    li.style.display = anyChildMatches ? '' : 'none';
                    if (anyChildMatches) {
                        submenu.classList.add('show');
                        if (parentTrigger) parentTrigger.setAttribute('aria-expanded', 'true');
                        visibleCount++;
                    }
                }
            });

            if (emptyEl) {
                emptyEl.style.display = (q.length > 0 && visibleCount === 0) ? 'block' : 'none';
            }
        };

        input.addEventListener('input', filterMenu);
        if (clearBtn) {
            clearBtn.addEventListener('click', function () {
                input.value = '';
                filterMenu();
                input.focus();
            });
        }
    }

    // =========================================================================
    // 5. Working Screens Tab Bar (sessionStorage, preserves MVC routing/RBAC)
    // =========================================================================
    var TABS_STORAGE_PREFIX = 'erp_working_tabs_v1_';
    var MAX_TABS = 8;
    var activeTabsContext = null;

    function initWorkingTabs() {
        var bar = document.getElementById('erpTabsBar');
        var list = document.getElementById('erpTabsList');
        if (!bar || !list) return;

        var userScope = bar.getAttribute('data-user-scope') || 'anon';
        var TABS_STORAGE_KEY = TABS_STORAGE_PREFIX + userScope;

        var currentUrl = window.location.pathname + window.location.search;
        var currentTitle = (bar.getAttribute('data-current-title') || document.title || '').trim();
        var homeUrl = bar.getAttribute('data-home-url') || '/';
        var homeTitle = bar.getAttribute('data-home-title') || T('لوحة التحكم', 'Dashboard');

        activeTabsContext = {
            storageKey: TABS_STORAGE_KEY,
            currentUrl: currentUrl,
            homeUrl: homeUrl
        };

        var tabs = [];
        try {
            tabs = JSON.parse(sessionStorage.getItem(TABS_STORAGE_KEY) || '[]');
            if (!Array.isArray(tabs)) tabs = [];
        } catch (e) { tabs = []; }

        // Ensure Dashboard tab exists
        if (!tabs.some(function (t) { return t.url === homeUrl; })) {
            tabs.unshift({ url: homeUrl, title: homeTitle, pinned: true });
        }

        // Add or update current page tab
        var existing = tabs.find(function (t) { return t.url === currentUrl; });
        if (existing) {
            if (currentTitle) existing.title = currentTitle;
        } else if (currentUrl && currentUrl !== '/Account/Login') {
            tabs.push({ url: currentUrl, title: currentTitle || currentUrl, pinned: currentUrl === homeUrl });
            while (tabs.length > MAX_TABS) {
                var idx = tabs.findIndex(function (t) { return !t.pinned && t.url !== currentUrl; });
                if (idx >= 0) tabs.splice(idx, 1); else break;
            }
        }

        try {
            sessionStorage.setItem(TABS_STORAGE_KEY, JSON.stringify(tabs));
        } catch (e) { }

        renderTabs(list, tabs, currentUrl, homeUrl, TABS_STORAGE_KEY);

        var closeOthersBtn = document.getElementById('erpTabsCloseOthers');
        if (closeOthersBtn) {
            closeOthersBtn.addEventListener('click', function () {
                var kept = tabs.filter(function (t) { return t.pinned || t.url === currentUrl; });
                try { sessionStorage.setItem(TABS_STORAGE_KEY, JSON.stringify(kept)); } catch (e) { }
                renderTabs(list, kept, currentUrl, homeUrl, TABS_STORAGE_KEY);
            });
        }
    }

    function renderTabs(list, tabs, currentUrl, homeUrl, storageKey) {
        list.innerHTML = '';
        tabs.forEach(function (tab) {
            var isActive = tab.url === currentUrl;
            var item = document.createElement('a');
            item.href = tab.url;
            item.className = 'erp-tab-item' + (isActive ? ' active' : '');
            item.title = tab.title;

            var titleSpan = document.createElement('span');
            titleSpan.className = 'erp-tab-title';
            titleSpan.textContent = tab.title;
            item.appendChild(titleSpan);

            if (!tab.pinned) {
                var closeBtn = document.createElement('button');
                closeBtn.type = 'button';
                closeBtn.className = 'erp-tab-close';
                closeBtn.setAttribute('aria-label', T('إغلاق التبويب', 'Close tab'));
                closeBtn.innerHTML = '<i class="fa-solid fa-xmark"></i>';
                closeBtn.addEventListener('click', function (e) {
                    e.preventDefault();
                    e.stopPropagation();
                    var nextTabs = tabs.filter(function (t) { return t.url !== tab.url; });
                    try { sessionStorage.setItem(storageKey, JSON.stringify(nextTabs)); } catch (err) { }
                    if (isActive) {
                        var fallback = nextTabs.length ? nextTabs[nextTabs.length - 1].url : homeUrl;
                        window.location.href = fallback;
                    } else {
                        renderTabs(list, nextTabs, currentUrl, homeUrl, storageKey);
                    }
                });
                item.appendChild(closeBtn);
            }

            list.appendChild(item);
        });
    }

    // =========================================================================
    // 6. Data Grid Column Visibility Helper
    // =========================================================================
    function initColumnToggles() {
        document.querySelectorAll('[data-erp-col-toggle]').forEach(function (btn) {
            var targetTableId = btn.getAttribute('data-erp-col-toggle');
            var table = document.getElementById(targetTableId);
            if (!table) return;
            var menu = btn.parentElement.querySelector('.dropdown-menu');
            if (!menu) return;

            menu.innerHTML = '';
            var headers = table.querySelectorAll('thead th');
            headers.forEach(function (th, idx) {
                var label = (th.textContent || '').trim();
                if (!label) return;
                var li = document.createElement('li');
                li.className = 'px-2 py-1';
                var chkId = targetTableId + '_col_' + idx;
                li.innerHTML =
                    '<label class="form-check-label d-flex align-items-center gap-2 small" style="cursor:pointer;">' +
                        '<input type="checkbox" class="form-check-input m-0" id="' + chkId + '" checked data-keep-open="true" />' +
                        '<span>' + escapeHtml(label) + '</span>' +
                    '</label>';
                li.querySelector('input').addEventListener('change', function () {
                    var display = this.checked ? '' : 'none';
                    th.style.display = display;
                    table.querySelectorAll('tbody tr').forEach(function (tr) {
                        if (tr.children[idx]) tr.children[idx].style.display = display;
                    });
                });
                menu.appendChild(li);
            });
        });
    }

    function closeActiveTab() {
        if (!activeTabsContext) return;
        var tabs = [];
        try { tabs = JSON.parse(sessionStorage.getItem(activeTabsContext.storageKey) || '[]'); } catch (e) { tabs = []; }
        if (!Array.isArray(tabs) || !tabs.length) return;

        var activeTab = tabs.find(function (t) { return t.url === activeTabsContext.currentUrl; });
        if (!activeTab || activeTab.pinned) {
            toast('info', T('التبويب مثبّت', 'Pinned Tab'), T('لا يمكن إغلاق تبويب لوحة التحكم.', 'Dashboard tab cannot be closed.'), 2200);
            return;
        }
        var nextTabs = tabs.filter(function (t) { return t.url !== activeTab.url; });
        try { sessionStorage.setItem(activeTabsContext.storageKey, JSON.stringify(nextTabs)); } catch (e) { }
        var fallback = nextTabs.length ? nextTabs[nextTabs.length - 1].url : activeTabsContext.homeUrl;
        window.location.href = fallback;
    }

    function switchTab(delta) {
        if (!activeTabsContext) return;
        var tabs = [];
        try { tabs = JSON.parse(sessionStorage.getItem(activeTabsContext.storageKey) || '[]'); } catch (e) { tabs = []; }
        if (!Array.isArray(tabs) || tabs.length < 2) return;

        var idx = tabs.findIndex(function (t) { return t.url === activeTabsContext.currentUrl; });
        if (idx < 0) idx = 0;
        var nextIdx = (idx + delta + tabs.length) % tabs.length;
        if (tabs[nextIdx] && tabs[nextIdx].url && tabs[nextIdx].url !== activeTabsContext.currentUrl) {
            window.location.href = tabs[nextIdx].url;
        }
    }

    function switchLanguage() {
        var targetCulture = isRtl() ? 'en-US' : 'ar-EG';
        var btn = document.querySelector('form[action*="SetLanguage"] button[name="culture"][value="' + targetCulture + '"]');
        if (btn) {
            btn.click();
        }
    }

    function handleEscapeKey() {
        // Close open Bootstrap dropdowns
        document.querySelectorAll('.dropdown-menu.show').forEach(function (menu) {
            menu.classList.remove('show');
            var parent = menu.parentElement;
            var toggle = parent ? parent.querySelector('[data-bs-toggle="dropdown"]') : null;
            if (toggle) {
                toggle.classList.remove('show');
                toggle.setAttribute('aria-expanded', 'false');
            }
        });

        // Close mobile sidebar if open
        var sidebar = document.getElementById('erpSidebar');
        var overlay = document.getElementById('sidebarOverlay');
        if (sidebar && sidebar.classList.contains('mobile-open')) {
            sidebar.classList.remove('mobile-open');
            if (overlay) overlay.classList.remove('active');
        }

        // Clear or blur sidebar search if focused
        var sidebarSearch = document.getElementById('erpSidebarSearchInput');
        if (sidebarSearch && document.activeElement === sidebarSearch) {
            if (sidebarSearch.value) {
                sidebarSearch.value = '';
                sidebarSearch.dispatchEvent(new Event('input', { bubbles: true }));
            } else {
                sidebarSearch.blur();
            }
        }
    }

    // =========================================================================
    // 7. Global Keyboard Handler & Boot
    // =========================================================================
    function initGlobalKeyboard() {
        document.addEventListener('keydown', function (e) {
            var tag = (e.target && e.target.tagName) ? e.target.tagName.toLowerCase() : '';
            var inInput = tag === 'input' || tag === 'textarea' || tag === 'select' || (e.target && e.target.isContentEditable);
            var code = e.code || '';

            // Esc -> Close dropdowns / mobile sidebar / sidebar search (Bootstrap handles open modals)
            if (e.key === 'Escape') {
                handleEscapeKey();
                return;
            }

            // Ctrl + B -> Toggle Sidebar
            if ((e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey && (code === 'KeyB' || e.key.toLowerCase() === 'b')) {
                e.preventDefault();
                toggleSidebar();
                return;
            }

            // Ctrl + K -> Focus Sidebar Search
            if ((e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey && (code === 'KeyK' || e.key.toLowerCase() === 'k')) {
                var searchInput = document.getElementById('erpSidebarSearchInput');
                if (searchInput) {
                    e.preventDefault();
                    var sidebar = document.getElementById('erpSidebar');
                    if (sidebar && sidebar.classList.contains('collapsed')) {
                        sidebar.classList.remove('collapsed');
                    }
                    searchInput.focus();
                    searchInput.select();
                }
                return;
            }

            // Alt-based Global Shell Shortcuts (work on Arabic & English keyboard layouts via e.code)
            if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey) {
                if (code === 'KeyH') {
                    if (activeTabsContext) {
                        e.preventDefault();
                        window.location.href = activeTabsContext.homeUrl || '/';
                    }
                    return;
                }
                if (code === 'KeyD') {
                    if (activeTabsContext) {
                        e.preventDefault();
                        window.location.href = '/Documents';
                    }
                    return;
                }
                if (code === 'KeyW') {
                    if (activeTabsContext) {
                        e.preventDefault();
                        closeActiveTab();
                    }
                    return;
                }
                if (code === 'BracketLeft') {
                    if (activeTabsContext) {
                        e.preventDefault();
                        switchTab(-1);
                    }
                    return;
                }
                if (code === 'BracketRight') {
                    if (activeTabsContext) {
                        e.preventDefault();
                        switchTab(1);
                    }
                    return;
                }
                if (code === 'KeyL') {
                    e.preventDefault();
                    switchLanguage();
                    return;
                }
            }

            // Shift + ? -> Shortcuts Guide (when not typing in input)
            if (!inInput && (e.key === '?' || (e.shiftKey && code === 'Slash'))) {
                e.preventDefault();
                openShortcutsModal();
            }
        });

        var shortcutsBtn = document.getElementById('erpShortcutsOpenBtn');
        if (shortcutsBtn) {
            shortcutsBtn.addEventListener('click', openShortcutsModal);
        }
    }

    document.addEventListener('DOMContentLoaded', function () {
        initSidebar();
        initWorkingTabs();
        initGlobalKeyboard();
        initColumnToggles();
    });

    // Expose public ErpUI API
    window.ErpUI = {
        toast: toast,
        confirm: confirmDialog,
        registerShortcut: registerShortcut,
        openShortcutsModal: openShortcutsModal,
        toggleSidebar: toggleSidebar,
        initColumnToggles: initColumnToggles
    };
})(window, document, window.jQuery);
