/**
 * ERP 2026 Unified Flexible Print Engine
 * - Direct 1-click printing using the saved Default Template (replaces raw browser print)
 * - RBAC-aware split button: Quick Customize (column chips / paper) & Visual Designer
 * - Auto-discovers report columns and passes them to the Designer automatically
 */
(function (window, document) {
    'use strict';

    const PAPER_DIMS_MM = {
        A4: { w: 210, h: 297, css: 'A4' },
        A5: { w: 148, h: 210, css: 'A5' },
        Letter: { w: 216, h: 279, css: 'letter' },
        Thermal80: { w: 80, h: 297, css: '80mm auto' }
    };

    function getPerms() {
        return window.__erpPrintPermissions || { canView: false, canQuickCustomize: false, canDesign: false };
    }

    const ALLOWED_FONTS = new Set(['Cairo', 'Tajawal', 'Segoe UI', 'Arial', 'Tahoma', 'Times New Roman', 'Almarai']);
    const HEX_COLOR_RE = /^#[0-9a-fA-F]{6}$/;

    function escapeHtml(s) {
        return String(s ?? '').replace(/[&<>"']/g, m => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
        }[m]));
    }

    function sanitizeColor(val, fallback) {
        const s = String(val ?? '').trim();
        return HEX_COLOR_RE.test(s) ? s : fallback;
    }

    function sanitizeFont(val) {
        const s = String(val ?? '').trim();
        for (const f of ALLOWED_FONTS) {
            if (f.toLowerCase() === s.toLowerCase()) return f;
        }
        return 'Cairo';
    }

    function sanitizeLogoUrl(val) {
        const s = String(val ?? '').trim();
        if (!s || s.length > 300) return '';
        if (s.includes('..') || s.includes('\\') || s.includes(':') || s.includes('?') || s.includes('#') || /\s/.test(s)) return '';
        const lower = s.toLowerCase();
        if (!lower.startsWith('/uploads/print-logos/') && !lower.startsWith('/images/')) return '';
        if (!(/\.(png|jpg|jpeg|webp)$/.test(lower))) return '';
        return s;
    }

    function sanitizeHtmlFragment(html) {
        if (!html) return '';
        const tpl = document.createElement('template');
        tpl.innerHTML = String(html);
        const blockedTags = new Set(['SCRIPT', 'IFRAME', 'OBJECT', 'EMBED', 'SVG', 'MATH', 'STYLE', 'LINK', 'META', 'FORM', 'INPUT', 'BUTTON', 'TEXTAREA', 'SELECT']);
        const walk = (node) => {
            const children = Array.from(node.childNodes);
            for (const child of children) {
                if (child.nodeType === Node.ELEMENT_NODE) {
                    if (blockedTags.has(child.tagName.toUpperCase())) {
                        child.remove();
                        continue;
                    }
                    for (const attr of Array.from(child.attributes)) {
                        const name = attr.name.toLowerCase();
                        const val = String(attr.value ?? '').trim().toLowerCase();
                        const isSafePngDataUri = name === 'src'
                            && child.tagName.toUpperCase() === 'IMG'
                            && val.startsWith('data:image/png;base64,')
                            && !val.includes('<');
                        if (name.startsWith('on') || name === 'srcdoc') {
                            child.removeAttribute(attr.name);
                        } else if ((name === 'href' || name === 'src' || name === 'action')
                            && !isSafePngDataUri
                            && (val.startsWith('javascript:') || val.startsWith('vbscript:') || val.startsWith('data:'))) {
                            child.removeAttribute(attr.name);
                        }
                    }
                    walk(child);
                }
            }
        };
        walk(tpl.content);
        return tpl.innerHTML;
    }

    function detectDocumentContext() {
        const docEl = document.querySelector('[data-print-document-id]');
        const ttEl = document.querySelector('[data-print-transaction-type-id]');
        const dtEl = document.querySelector('[data-print-document-type]');
        const stEl = document.querySelector('[data-print-doc-subtype]');
        const rtEl = document.querySelector('[data-print-report-type]');
        const documentId = docEl ? parseInt(docEl.dataset.printDocumentId || '0', 10) : 0;
        const transactionTypeId = ttEl ? parseInt(ttEl.dataset.printTransactionTypeId || '0', 10) : 0;
        return {
            documentId: documentId > 0 ? documentId : null,
            transactionTypeId: transactionTypeId > 0 ? transactionTypeId : null,
            documentType: dtEl ? (dtEl.dataset.printDocumentType || '').trim() || null : null,
            documentSubType: stEl ? (stEl.dataset.printDocSubtype || '').trim() || null : null,
            reportType: rtEl ? (rtEl.dataset.printReportType || '').trim() || null : null
        };
    }

    function buildResolveUrl(rk, extra) {
        const docCtx = detectDocumentContext();
        const params = new URLSearchParams();
        params.set('reportKey', rk);
        if (extra?.templateId) params.set('templateId', String(extra.templateId));
        if (extra?.printProfileId) params.set('printProfileId', String(extra.printProfileId));
        if (docCtx.documentId) params.set('documentId', String(docCtx.documentId));
        if (docCtx.transactionTypeId) params.set('transactionTypeId', String(docCtx.transactionTypeId));
        if (docCtx.documentType) params.set('documentType', docCtx.documentType);
        if (docCtx.documentSubType) params.set('documentSubType', docCtx.documentSubType);
        if (docCtx.reportType) params.set('reportType', docCtx.reportType);
        return `/PrintTemplates/Resolve?${params.toString()}`;
    }

    function logPrintAudit(rk, templateId, isReprint) {
        try {
            const docCtx = detectDocumentContext();
            const params = new URLSearchParams();
            params.set('reportKey', rk);
            if (templateId) params.set('templateId', String(templateId));
            if (docCtx.documentId) params.set('documentId', String(docCtx.documentId));
            if (isReprint) params.set('isReprint', 'true');
            const tokenEl = document.querySelector('input[name="__RequestVerificationToken"]');
            const headers = tokenEl ? { 'RequestVerificationToken': tokenEl.value } : {};
            fetch(`/PrintTemplates/LogPrint?${params.toString()}`, { method: 'POST', headers }).catch(() => {});
        } catch (e) { /* audit must not block print */ }
    }

    function detectReportKey() {
        const explicit = document.body?.dataset?.printReportKey
            || document.querySelector('[data-print-report-key]')?.dataset?.printReportKey;
        if (explicit) return explicit;

        const parts = window.location.pathname.split('/').filter(Boolean);
        if (parts.length >= 2) {
            return `${parts[0]}.${parts[1]}`;
        }
        return 'GLOBAL_DEFAULT';
    }

    function getPaperSizeMm(cfg) {
        const base = PAPER_DIMS_MM[cfg.paperSize] || PAPER_DIMS_MM.A4;
        if (cfg.paperSize === 'Thermal80') return { w: 80, h: 220, css: '80mm auto' };
        if (cfg.orientation === 'landscape') {
            return { w: base.h, h: base.w, css: `${base.css} landscape` };
        }
        return { w: base.w, h: base.h, css: `${base.css} portrait` };
    }

    function buildDocumentHtml(cfg, ctx, data, isPreview) {
        cfg = cfg || {};
        ctx = ctx || {};
        data = data || {};

        const paper = getPaperSizeMm(cfg);
        const padTop = (cfg.letterheadMode ? (cfg.letterheadTopMm ?? 35) : (cfg.marginTopMm ?? 12));
        const padBottom = (cfg.letterheadMode ? (cfg.letterheadBottomMm ?? 20) : (cfg.marginBottomMm ?? 12));
        const padRight = cfg.marginRightMm ?? 12;
        const padLeft = cfg.marginLeftMm ?? 12;

        const primary = sanitizeColor(cfg.primaryColor, '#0d6efd');
        const accent = sanitizeColor(cfg.accentColor, '#1e293b');
        const headerBg = sanitizeColor(cfg.headerBgColor, '#f1f5f9');
        const fontFamily = sanitizeFont(cfg.fontFamily);
        const fontSize = Math.min(18, Math.max(8, parseInt(cfg.fontSizePx, 10) || 12));

        const widthStyle = isPreview ? `width:${paper.w}mm;min-height:${paper.h}mm;` : 'width:100%;';
        const paddingStyle = isPreview
            ? `padding:${padTop}mm ${padRight}mm ${padBottom}mm ${padLeft}mm;`
            : `padding:0;`;

        const watermarkHtml = (cfg.showWatermark && cfg.watermarkText)
            ? `<div class="erp-print-watermark">${escapeHtml(cfg.watermarkText)}</div>`
            : '';

        // Custom HTML / Liquid mode (server-rendered & sanitized)
        if (cfg.templateMode === 'custom_html' && data.customRenderedHtml !== undefined) {
            const safeCss = String(data.customScopedCss || '')
                .replace(/<\/\s*style/gi, '')
                .replace(/@import/gi, '')
                .replace(/expression\s*\(/gi, '')
                .replace(/javascript\s*:/gi, '');
            return `
            <div class="erp-print-paper erp-custom-print-root" style="${widthStyle}${paddingStyle}font-family:'${fontFamily}',Tahoma,Arial,sans-serif;font-size:${fontSize}px;color:${accent};">
                ${watermarkHtml}
                ${safeCss ? `<style>${safeCss}</style>` : ''}
                <div class="erp-print-content">${sanitizeHtmlFragment(data.customRenderedHtml)}</div>
            </div>`;
        }

        const rawOrder = (Array.isArray(cfg.sectionOrder) && cfg.sectionOrder.length > 0)
            ? [...cfg.sectionOrder]
            : ['header', 'party', 'meta', 'table', 'summary', 'notes', 'signatures', 'footer'];
        if (!rawOrder.includes('party')) {
            const hIdx = rawOrder.indexOf('header');
            rawOrder.splice(hIdx >= 0 ? hIdx + 1 : 0, 0, 'party');
        }
        const order = rawOrder;

        const companyName = cfg.customCompanyName || ctx.companyName || 'ERP 2026';
        const reportTitle = cfg.customReportTitle || data.title || document.title || 'تقرير';
        const nowStr = new Date().toLocaleString('ar-EG');

        let metaConsumedByPartyRow = false;
        let partyConsumedByCustomBoxes = false;

        function buildMetaBoxHtml() {
            if (cfg.showFiltersSummary === false) return '';
            const items = data.metaItems || [];
            if (!items.length) return '';
            return `
                <div class="erp-print-meta-bar" style="background:${headerBg};border-right:3px solid ${primary};">
                    ${items.map(m => `<div><strong>${escapeHtml(m.label)}:</strong> ${escapeHtml(m.value)}</div>`).join('')}
                </div>`;
        }

        function resolvePartyFieldsList(entityWord) {
            const defaults = [
                { key: 'name', label: `اسم ${entityWord}`, visible: cfg.showPartyName !== false, span: '2', row: null },
                { key: 'code', label: `كود ${entityWord}`, visible: cfg.showPartyCode !== false, span: '1', row: null },
                { key: 'phone', label: 'الهاتف', visible: cfg.showPartyPhone !== false, span: '1', row: null },
                { key: 'taxNumber', label: 'الرقم الضريبي', visible: cfg.showPartyTaxNumber !== false, span: '1', row: null },
                { key: 'commercialRegister', label: 'السجل التجاري', visible: !!cfg.showPartyCommercialRegister, span: '1', row: null },
                { key: 'email', label: 'البريد الإلكتروني', visible: !!cfg.showPartyEmail, span: '1', row: null },
                { key: 'salesman', label: 'المندوب', visible: !!cfg.showPartySalesman, span: '1', row: null },
                { key: 'category', label: 'التصنيف', visible: !!cfg.showPartyCategory, span: '1', row: null },
                { key: 'address', label: 'العنوان', visible: cfg.showPartyAddress !== false, span: 'full', row: null },
                { key: 'notes', label: 'ملاحظات', visible: !!cfg.showPartyNotes, span: 'full', row: null }
            ];
            if (Array.isArray(cfg.partyFields) && cfg.partyFields.length > 0) {
                const defMap = Object.fromEntries(defaults.map(d => [d.key, d]));
                return cfg.partyFields.map(f => {
                    const d = defMap[f.key] || { label: f.key, span: '1' };
                    const rowNum = parseInt(f.row, 10);
                    return {
                        key: f.key,
                        label: (f.label && f.label.trim()) ? f.label.trim() : d.label,
                        visible: f.visible !== false,
                        span: f.span || d.span || '1',
                        row: (!Number.isNaN(rowNum) && rowNum >= 1 && rowNum <= 12) ? rowNum : null
                    };
                });
            }
            return defaults;
        }

        function resolveHeaderDocFieldsList() {
            const defaults = [
                { key: 'docNumber', label: 'رقم المستند', visible: cfg.showHeaderDocumentNumber !== false, span: '1', align: 'auto', row: null },
                { key: 'docDate', label: 'التاريخ', visible: cfg.showHeaderDocumentDate !== false, span: '1', align: 'auto', row: null },
                { key: 'transactionType', label: 'نوع الحركة', visible: cfg.showHeaderTransactionType !== false, span: '1', align: 'auto', row: null },
                { key: 'paymentType', label: 'طريقة الدفع', visible: cfg.showHeaderPaymentType !== false, span: '1', align: 'auto', row: null },
                { key: 'currency', label: 'العملة', visible: cfg.showHeaderCurrency === true, span: '1', align: 'auto', row: null },
                { key: 'referenceNumber', label: 'المرجع', visible: cfg.showHeaderReferenceNumber === true, span: '1', align: 'auto', row: null },
                { key: 'salesman', label: 'المندوب', visible: cfg.showHeaderSalesman === true, span: '1', align: 'auto', row: null },
                { key: 'driverName', label: 'السائق', visible: cfg.showHeaderDriverName === true, span: '1', align: 'auto', row: null },
                { key: 'driverPhone', label: 'هاتف السائق', visible: cfg.showHeaderDriverPhone === true, span: '1', align: 'auto', row: null },
                { key: 'vehicleName', label: 'السيارة', visible: cfg.showHeaderVehicleName === true, span: '1', align: 'auto', row: null },
                { key: 'vehiclePlateNumber', label: 'رقم اللوحة', visible: cfg.showHeaderVehiclePlate === true, span: '1', align: 'auto', row: null },
                { key: 'accountantNotes', label: 'ملاحظات المحاسب', visible: cfg.showHeaderAccountantNotes === true, span: 'full', align: 'auto', row: null },
                { key: 'commissionAccount', label: 'حساب العمولة', visible: cfg.showHeaderCommissionAccount === true, span: '1', align: 'auto', row: null },
                { key: 'commissionAmount', label: 'قيمة العمولة', visible: cfg.showHeaderCommissionAmount === true, span: '1', align: 'auto', row: null }
            ];
            if (Array.isArray(cfg.headerDocFields) && cfg.headerDocFields.length > 0) {
                const defMap = Object.fromEntries(defaults.map(d => [d.key, d]));
                const result = cfg.headerDocFields
                    .filter(f => f && f.key && defMap[f.key])
                    .map(f => {
                        const d = defMap[f.key];
                        const span = ['1', '2', 'full'].includes(f.span) ? f.span : d.span;
                        const align = ['auto', 'right', 'center', 'left'].includes(f.align) ? f.align : 'auto';
                        const rowNum = parseInt(f.row, 10);
                        return {
                            key: f.key,
                            label: (f.label && f.label.trim()) ? f.label.trim() : d.label,
                            visible: f.visible !== false,
                            span,
                            align,
                            row: (!Number.isNaN(rowNum) && rowNum >= 1 && rowNum <= 12) ? rowNum : null
                        };
                    });
                const seen = new Set(result.map(r => r.key));
                defaults.forEach(d => {
                    if (!seen.has(d.key)) result.push(d);
                });
                return result;
            }
            return defaults;
        }

        function renderRowGroupedItems(items, itemRenderer) {
            if (!Array.isArray(items) || items.length === 0) return '';
            const groups = new Map();
            const ungrouped = [];
            items.forEach(item => {
                const r = parseInt(item.row, 10);
                if (!Number.isNaN(r) && r >= 1) {
                    if (!groups.has(r)) groups.set(r, []);
                    groups.get(r).push(item);
                } else {
                    ungrouped.push(item);
                }
            });
            const orderedKeys = Array.from(groups.keys()).sort((a, b) => a - b);
            const lines = orderedKeys.map(k => groups.get(k));
            if (ungrouped.length) lines.push(ungrouped);

            return `<div class="erp-field-rows">${lines.map(lineItems =>
                `<div class="erp-field-row-line">${lineItems.map(itemRenderer).join('')}</div>`
            ).join('')}</div>`;
        }

        const CUSTOM_BOX_FIELD_LABELS = {
            'doc.docNumber': 'رقم المستند',
            'doc.docDate': 'التاريخ',
            'doc.transactionType': 'نوع الحركة',
            'doc.paymentType': 'طريقة الدفع',
            'doc.currency': 'العملة',
            'doc.referenceNumber': 'المرجع',
            'doc.salesman': 'المندوب',
            'doc.driverName': 'السائق',
            'doc.driverPhone': 'هاتف السائق',
            'doc.vehicleName': 'السيارة',
            'doc.vehiclePlateNumber': 'رقم اللوحة',
            'doc.accountantNotes': 'ملاحظات المحاسب',
            'doc.commissionAccount': 'حساب العمولة',
            'doc.commissionAmount': 'قيمة العمولة',
            'doc.docNotes': 'ملاحظات المستند',
            'doc.createdBy': 'سجّله',
            'doc.createdAt': 'تاريخ التسجيل',
            'party.name': 'اسم الطرف',
            'party.code': 'كود الطرف',
            'party.phone': 'هاتف الطرف',
            'party.address': 'العنوان',
            'party.taxNumber': 'الرقم الضريبي',
            'party.commercialRegister': 'السجل التجاري',
            'party.email': 'البريد الإلكتروني',
            'party.salesmanName': 'مندوب الطرف',
            'party.categoryName': 'تصنيف الطرف',
            'party.notes': 'ملاحظات الطرف'
        };

        function resolveCustomBoxFieldValue(fieldKey, docInfo, party) {
            const key = String(fieldKey || '').trim();
            if (!key) return '';
            if (ctx && ctx.canViewPrice === false && (key === 'doc.commissionAccount' || key === 'doc.commissionAmount')) {
                return '';
            }
            const d = docInfo || {};
            const p = party || {};
            if (key.startsWith('doc.')) {
                const prop = key.slice(4);
                return d[prop] ? String(d[prop]) : '';
            }
            if (key.startsWith('party.')) {
                const prop = key.slice(6);
                return p[prop] ? String(p[prop]) : '';
            }
            return '';
        }

        function buildPartyCardHtml(extraCls) {
            if (cfg.showPartySection === false) return '';
            const p = data.party;
            if (!p) return '';
            const isVendor = (p.partyType || '').toLowerCase() === 'vendor';
            const entityWord = isVendor ? 'المورد' : 'العميل';
            const boxTitle = (cfg.partySectionTitle && cfg.partySectionTitle.trim())
                ? cfg.partySectionTitle.trim()
                : (p.sectionTitle || (isVendor ? 'بيانات المورد' : 'بيانات العميل'));

            const valueMap = {
                name: p.name,
                code: p.code,
                phone: p.phone,
                taxNumber: p.taxNumber,
                commercialRegister: p.commercialRegister,
                email: p.email,
                salesman: p.salesmanName,
                category: p.categoryName,
                address: p.address,
                notes: p.notes
            };

            const fields = resolvePartyFieldsList(entityWord)
                .filter(f => f.visible && valueMap[f.key])
                .map(f => ({
                    label: f.label,
                    value: valueMap[f.key],
                    span: f.span || '1',
                    row: f.row,
                    spanCls: f.span === 'full' ? 'span-full' : (f.span === '2' ? 'span-2' : 'span-1')
                }));

            if (!fields.length) return '';

            const colsMode = cfg.partyLayoutColumns || '3';
            const useExplicitPartyRows = colsMode === 'rows' || fields.some(f => f.row >= 1);
            const gridCls = colsMode === '1' ? 'cols-1'
                : (colsMode === '2' ? 'cols-2'
                    : (colsMode === 'inline' ? 'cols-inline' : 'cols-3'));

            const partyFieldsHtml = useExplicitPartyRows
                ? renderRowGroupedItems(fields, f =>
                    `<div class="erp-row-cell erp-print-party-item ${f.spanCls}"><span class="erp-print-party-label">${escapeHtml(f.label)}:</span> <span class="erp-print-party-val">${escapeHtml(f.value)}</span></div>`
                )
                : `<div class="erp-print-party-grid ${gridCls}">
                        ${fields.map(f => `<div class="erp-print-party-item ${f.spanCls}"><span class="erp-print-party-label">${escapeHtml(f.label)}:</span> <span class="erp-print-party-val">${escapeHtml(f.value)}</span></div>`).join('')}
                    </div>`;

            const cls = extraCls ? ` ${extraCls}` : '';
            return `
                <div class="erp-print-party-box${cls}" style="border-right:3px solid ${primary};">
                    <div class="erp-print-party-title" style="color:${primary};">${escapeHtml(boxTitle)}</div>
                    ${partyFieldsHtml}
                </div>`;
        }

        function buildCustomBoxesHtml(position) {
            const allBoxes = Array.isArray(cfg.customBoxes) ? cfg.customBoxes : [];
            if (!allBoxes.length) return '';

            const targetPos = String(position || 'below-header').trim().toLowerCase();
            const docInfo = data.docInfo || {};
            const party = data.party || {};

            const matching = allBoxes
                .filter(b => b && b.visible !== false && String(b.position || 'below-header').trim().toLowerCase() === targetPos)
                .map(b => {
                    const showWhenEmpty = b.showWhenEmpty !== false;
                    const fields = (Array.isArray(b.fields) ? b.fields : [])
                        .map(bf => {
                            if (ctx && ctx.canViewPrice === false && (bf.key === 'doc.commissionAccount' || bf.key === 'doc.commissionAmount')) {
                                return null;
                            }
                            const rawVal = resolveCustomBoxFieldValue(bf.key, docInfo, party);
                            if (!rawVal && !showWhenEmpty) return null;
                            const label = (bf.label && bf.label.trim()) ? bf.label.trim() : (CUSTOM_BOX_FIELD_LABELS[bf.key] || bf.key);
                            const span = ['1', '2', 'full'].includes(bf.span) ? bf.span : '1';
                            const align = ['auto', 'right', 'center', 'left'].includes(bf.align) ? bf.align : 'auto';
                            const rowNum = Math.min(12, Math.max(1, parseInt(bf.row, 10) || 1));
                            return { label, value: rawVal || '—', isEmpty: !rawVal, span, align, row: rowNum };
                        })
                        .filter(Boolean);
                    return {
                        title: (b.title && b.title.trim()) ? b.title.trim() : '',
                        width: ['full', 'half', 'third', 'two-thirds'].includes(b.width) ? b.width : 'half',
                        align: ['auto', 'right', 'center', 'left'].includes(b.align) ? b.align : 'right',
                        row: Math.min(10, Math.max(1, parseInt(b.row, 10) || 1)),
                        showBorder: b.showBorder !== false,
                        showBackground: b.showBackground !== false,
                        fields
                    };
                })
                .filter(b => b.fields.length > 0);

            if (!matching.length) return '';

            const rowGroups = new Map();
            matching.forEach(b => {
                if (!rowGroups.has(b.row)) rowGroups.set(b.row, []);
                rowGroups.get(b.row).push(b);
            });

            const orderedRows = Array.from(rowGroups.keys()).sort((a, b) => a - b);
            const shouldMergeParty = targetPos === 'below-header'
                && (cfg.partyBoxPlacement || 'full') === 'side-by-side-boxes'
                && orderedRows.length > 0;
            let mergedPartyCardHtml = '';
            if (shouldMergeParty) {
                const safePartyWidth = ['auto', 'half', 'third', 'two-thirds', 'full'].includes(cfg.partyBoxWidth)
                    ? cfg.partyBoxWidth
                    : 'auto';
                mergedPartyCardHtml = buildPartyCardHtml(`cbox-party-card cbox-w-${safePartyWidth}`);
                if (mergedPartyCardHtml) {
                    partyConsumedByCustomBoxes = true;
                }
            }
            const partySide = (cfg.partyBoxSide || 'right') === 'left' ? 'left' : 'right';

            const rowsHtml = orderedRows.map((rKey, rIdx) => {
                const rowBoxes = rowGroups.get(rKey);
                const mergeHere = rIdx === 0 && !!mergedPartyCardHtml;
                const firstAlign = rowBoxes[0].align;
                const rowAlignCls = (!mergeHere && rowBoxes.length === 1 && rowBoxes[0].width !== 'full' && firstAlign && firstAlign !== 'auto')
                    ? `cbox-row-align-${firstAlign}`
                    : '';

                const boxesHtml = rowBoxes.map(b => {
                    const clsParts = ['erp-custom-box', `cbox-w-${b.width}`];
                    if (b.showBorder) clsParts.push('cbox-bordered');
                    if (b.showBackground) clsParts.push('cbox-bg');

                    const styleParts = [];
                    if (b.showBorder) styleParts.push(`border:1px solid ${primary}44;border-right:3px solid ${primary};`);
                    if (b.showBackground) styleParts.push(`background:${headerBg};`);

                    const titleHtml = b.title
                        ? `<div class="erp-custom-box-title" style="color:${primary};">${escapeHtml(b.title)}</div>`
                        : '';

                    const fieldsHtml = renderRowGroupedItems(b.fields, f => {
                        const spanCls = f.span === 'full' ? 'span-full' : (f.span === '2' ? 'span-2' : 'span-1');
                        const alignCls = f.align && f.align !== 'auto' ? `item-align-${f.align}` : '';
                        return `<div class="erp-row-cell ${spanCls} ${alignCls}"><span class="erp-print-party-label">${escapeHtml(f.label)}:</span> <span class="erp-print-party-val${f.isEmpty ? ' text-muted' : ''}">${escapeHtml(f.value)}</span></div>`;
                    });

                    return `<div class="${clsParts.join(' ')}" style="${styleParts.join('')}">${titleHtml}${fieldsHtml}</div>`;
                }).join('');

                const mergedInner = mergeHere
                    ? (partySide === 'left' ? `${boxesHtml}${mergedPartyCardHtml}` : `${mergedPartyCardHtml}${boxesHtml}`)
                    : boxesHtml;

                return `<div class="erp-custom-boxes-row ${rowAlignCls}">${mergedInner}</div>`;
            }).join('');

            return `<div class="erp-custom-boxes-zone">${rowsHtml}</div>`;
        }

        const belowHeaderBoxesHtml = order.includes('header') ? buildCustomBoxesHtml('below-header') : '';

        const sections = {
            header: () => {
                const belowHeaderBoxes = belowHeaderBoxesHtml;
                if (cfg.showHeader === false || cfg.letterheadMode) return belowHeaderBoxes;
                const safeLogo = sanitizeLogoUrl(cfg.logoUrl);
                const safeLogoHeight = Math.min(140, Math.max(24, parseInt(cfg.logoHeightPx, 10) || 56));
                const logoHtml = (cfg.showLogo !== false && safeLogo)
                    ? `<img src="${escapeHtml(safeLogo)}" alt="Logo" style="height:${safeLogoHeight}px;max-width:180px;object-fit:contain;" />`
                    : '';

                const details = [];
                if (cfg.showBranchName !== false && ctx.branchName) details.push(escapeHtml(ctx.branchName));
                if (cfg.showCompanyAddress !== false && ctx.companyAddress) details.push(escapeHtml(ctx.companyAddress));
                if (cfg.showPhone !== false && ctx.companyPhone) details.push('هاتف: ' + escapeHtml(ctx.companyPhone));
                if (cfg.showTaxNumber !== false && ctx.companyTaxNumber) details.push('ر.ض: ' + escapeHtml(ctx.companyTaxNumber));

                const docInfo = data.docInfo || {};
                const hdiPlacementRaw = String(cfg.headerDocInfoPlacement || 'header-side').trim().toLowerCase();
                const hdiPlacement = ['header-side', 'below-full', 'below-right', 'below-center', 'below-left'].includes(hdiPlacementRaw)
                    ? hdiPlacementRaw : 'header-side';
                const hdiLayoutRaw = String(cfg.headerDocInfoLayout || 'inline').trim().toLowerCase();
                const hdiLayout = ['inline', '1', '2', '3', '4', 'rows'].includes(hdiLayoutRaw) ? hdiLayoutRaw : 'inline';
                const hdiAlignRaw = String(cfg.headerDocInfoAlign || 'auto').trim().toLowerCase();
                const hdiAlign = ['auto', 'right', 'center', 'left'].includes(hdiAlignRaw) ? hdiAlignRaw : 'auto';
                const hdiBordered = !!cfg.headerDocInfoShowBorder;

                const visibleHeaderFields = resolveHeaderDocFieldsList()
                    .filter(f => f.visible && docInfo[f.key]);
                const useExplicitHeaderRows = hdiLayout === 'rows' || visibleHeaderFields.some(f => f.row >= 1);

                const docHeaderInnerHtml = useExplicitHeaderRows
                    ? renderRowGroupedItems(visibleHeaderFields, f => {
                        const spanCls = f.span === 'full' ? 'span-full' : (f.span === '2' ? 'span-2' : 'span-1');
                        const alignCls = f.align && f.align !== 'auto' ? `item-align-${f.align}` : '';
                        return `<div class="erp-row-cell erp-hdi-item ${spanCls} ${alignCls}"><strong>${escapeHtml(f.label)}:</strong> <span>${escapeHtml(docInfo[f.key])}</span></div>`;
                    })
                    : visibleHeaderFields.map(f => {
                        const spanCls = f.span === 'full' ? 'span-full' : (f.span === '2' ? 'span-2' : 'span-1');
                        const alignCls = f.align && f.align !== 'auto' ? `item-align-${f.align}` : '';
                        return `<div class="erp-hdi-item ${spanCls} ${alignCls}"><strong>${escapeHtml(f.label)}:</strong> <span>${escapeHtml(docInfo[f.key])}</span></div>`;
                    }).join('');

                const layoutCls = useExplicitHeaderRows ? 'layout-rows' : `layout-${hdiLayout}`;
                const borderCls = hdiBordered ? 'hdi-bordered' : '';
                const borderStyle = hdiBordered ? `background:${headerBg};border:1px solid ${primary}33;border-right:3px solid ${primary};` : '';
                const sideDocInfoHtml = (hdiPlacement === 'header-side' && visibleHeaderFields.length)
                    ? `<div class="erp-print-header-docinfo ${layoutCls} hdi-align-${hdiAlign} ${borderCls}" style="${borderStyle}">${docHeaderInnerHtml}</div>`
                    : '';
                const belowDocInfoHtml = (hdiPlacement !== 'header-side' && visibleHeaderFields.length)
                    ? `<div class="erp-print-header-docinfo erp-print-header-docinfo-below hdi-place-${hdiPlacement} ${layoutCls} hdi-align-${hdiAlign} ${borderCls}" style="${borderStyle || `background:${headerBg};border-right:3px solid ${primary};`}">${docHeaderInnerHtml}</div>`
                    : '';

                const posClass = cfg.logoPosition === 'center' ? 'logo-center' : (cfg.logoPosition === 'left' ? 'logo-left' : '');
                const qrSize = Math.min(180, Math.max(48, parseInt(cfg.qrCodeSizePx, 10) || 84));
                const headerQrHtml = (cfg.showQrCode && cfg.qrCodePosition !== 'summary' && cfg.qrCodePosition !== 'footer' && data.qrCodeDataUri)
                    ? `<div class="erp-qr-box"><img class="erp-qr-img" src="${escapeHtml(data.qrCodeDataUri)}" alt="QR" style="width:${qrSize}px;height:${qrSize}px;" /></div>`
                    : '';

                return `
                    <div class="erp-print-header ${posClass}" style="border-bottom:2px solid ${primary};${(belowDocInfoHtml || belowHeaderBoxes) ? 'margin-bottom:8px;' : ''}">
                        <div style="display:flex;align-items:center;gap:12px;">
                            ${logoHtml}
                            <div>
                                ${cfg.showCompanyName !== false ? `<div style="font-size:1.35em;font-weight:800;color:${primary};">${escapeHtml(companyName)}</div>` : ''}
                                ${cfg.customHeaderSubtitle ? `<div style="font-size:0.95em;font-weight:600;color:${accent};">${escapeHtml(cfg.customHeaderSubtitle)}</div>` : ''}
                                ${details.length ? `<div style="font-size:0.82em;color:#64748b;">${details.join(' | ')}</div>` : ''}
                            </div>
                        </div>
                        <div style="display:flex;align-items:center;gap:10px;">
                            <div style="text-align:${cfg.logoPosition === 'center' ? 'center' : 'left'};">
                                <div style="font-size:1.25em;font-weight:800;color:${accent};">${escapeHtml(reportTitle)}</div>
                                ${sideDocInfoHtml}
                                ${(!visibleHeaderFields.length && cfg.showPrintDate !== false) ? `<div style="font-size:0.8em;color:#64748b;">${escapeHtml(nowStr)}</div>` : ''}
                            </div>
                            ${headerQrHtml}
                        </div>
                    </div>${belowDocInfoHtml}${belowHeaderBoxes}`;
            },

            party: () => {
                if (partyConsumedByCustomBoxes) return '';
                const placement = cfg.partyBoxPlacement || 'full';
                const alignCls = placement === 'right' ? 'align-right' : (placement === 'left' ? 'align-left' : '');
                const partyCardHtml = buildPartyCardHtml(alignCls);
                if (!partyCardHtml) return '';

                if (placement === 'side-by-side-meta') {
                    const metaHtml = buildMetaBoxHtml();
                    if (metaHtml) {
                        metaConsumedByPartyRow = true;
                        return `<div class="erp-print-party-meta-row">${partyCardHtml}${metaHtml}</div>`;
                    }
                }
                return partyCardHtml;
            },

            meta: () => {
                if (metaConsumedByPartyRow) return '';
                return buildMetaBoxHtml();
            },

            table: () => {
                const aboveTableBoxes = buildCustomBoxesHtml('above-table');
                const belowTableBoxes = buildCustomBoxesHtml('below-table');
                if (data.customBodyHtml) {
                    return `${aboveTableBoxes}<div class="erp-print-custom-body">${sanitizeHtmlFragment(data.customBodyHtml)}</div>${belowTableBoxes}`;
                }
                const headers = data.headers || [];
                const rows = data.rows || [];
                if (!headers.length && !rows.length) return `${aboveTableBoxes}${belowTableBoxes}`;

                const borderCls = cfg.tableBorderStyle === 'none' ? '' : (cfg.tableBorderStyle === 'horizontal' ? 'border-horizontal' : 'border-full');
                const stripedCls = cfg.stripedRows !== false ? 'striped' : '';
                const theadStyle = cfg.repeatTableHeader !== false ? 'display:table-header-group;' : '';

                const thHtml = headers.map(h =>
                    `<th style="background:${headerBg};color:${accent};font-weight:700;text-align:right;">${escapeHtml(h)}</th>`
                ).join('');

                const trHtml = rows.map(r =>
                    `<tr style="page-break-inside:avoid;">${r.map(cell => `<td>${sanitizeHtmlFragment(cell)}</td>`).join('')}</tr>`
                ).join('');

                const showTfoot = cfg.showTableFooterTotals !== false;
                const evalFooter = (showTfoot && Array.isArray(data.evaluatedFooterCells) && data.evaluatedFooterCells.length > 0)
                    ? `<tfoot><tr class="erp-print-tfoot-agg">${data.evaluatedFooterCells.map(fc => `<td>${escapeHtml(fc)}</td>`).join('')}</tr></tfoot>`
                    : '';
                const tfootHtml = showTfoot
                    ? (evalFooter || (data.tfootHtml ? `<tfoot>${sanitizeHtmlFragment(data.tfootHtml)}</tfoot>` : ''))
                    : '';

                return `
                    ${aboveTableBoxes}
                    <table class="erp-print-table ${borderCls} ${stripedCls}">
                        <thead style="${theadStyle}"><tr>${thHtml}</tr></thead>
                        <tbody>${trHtml}</tbody>
                        ${tfootHtml}
                    </table>
                    ${belowTableBoxes}`;
            },

            summary: () => {
                const rawSummary = (cfg.showSummary !== false && data.summaryHtml) ? data.summaryHtml : '';
                const summaryInner = rawSummary ? filterSummaryHtml(rawSummary, cfg) : '';
                const tafqeetInner = (cfg.showTafqeet && data.tafqeetText)
                    ? `<div class="erp-tafqeet-bar"><strong>التفقيط:</strong> ${escapeHtml(data.tafqeetText)}</div>`
                    : '';
                const qrSize = Math.min(180, Math.max(48, parseInt(cfg.qrCodeSizePx, 10) || 84));
                const summaryQr = (cfg.showQrCode && cfg.qrCodePosition === 'summary' && data.qrCodeDataUri)
                    ? `<div class="erp-qr-box"><img class="erp-qr-img" src="${escapeHtml(data.qrCodeDataUri)}" alt="QR" style="width:${qrSize}px;height:${qrSize}px;" /></div>`
                    : '';

                if (!summaryInner && !tafqeetInner && !summaryQr) return '';
                const placementRaw = String(cfg.summaryPlacement || 'left').trim().toLowerCase();
                const placement = ['left', 'right', 'center', 'full'].includes(placementRaw) ? placementRaw : 'left';
                const layoutRaw = String(cfg.summaryLayout || 'box').trim().toLowerCase();
                const layout = ['box', 'inline', 'compact'].includes(layoutRaw) ? layoutRaw : 'box';
                const widthPct = Math.min(100, Math.max(25, parseInt(cfg.summaryWidthPercent, 10) || 45));
                const widthCss = placement === 'full' ? 'width:100%;max-width:100%;' : `width:${widthPct}%;max-width:100%;`;
                const summaryBox = summaryInner
                    ? `<div class="erp-print-summary summary-align-${placement} summary-layout-${layout}" style="background:${headerBg};border:1px solid ${primary}33;${widthCss}">${summaryInner}</div>`
                    : '';
                if (summaryQr) {
                    return `<div style="display:flex;justify-content:space-between;align-items:flex-start;gap:12px;margin-bottom:8px;">${summaryQr}<div style="flex:1;">${summaryBox}${tafqeetInner}</div></div>`;
                }
                return `${summaryBox}${tafqeetInner}`;
            },

            notes: () => {
                if (cfg.showNotes === false) return '';
                const docInfo = data.docInfo || {};
                const parts = [];
                if (cfg.showDocumentNotes !== false && docInfo.docNotes) {
                    parts.push(escapeHtml(docInfo.docNotes));
                }
                if (cfg.notesText && cfg.notesText.trim()) {
                    parts.push(escapeHtml(cfg.notesText.trim()));
                }
                if (!parts.length && !cfg.showEmptyNotesBox) return '';
                const content = parts.length
                    ? parts.join('<br/>')
                    : '<div style="min-height:28px;"></div>';
                return `<div class="erp-print-notes"><strong>ملاحظات:</strong><br/>${content}</div>`;
            },

            signatures: () => {
                if (cfg.showSignatures === false) return '';
                const sigs = cfg.signatures || [];
                if (!sigs.length) return '';
                return `
                    <div class="erp-print-signatures" style="page-break-inside:avoid;">
                        ${sigs.map(s => `
                            <div class="erp-print-sig-box">
                                <div style="font-weight:700;color:${accent};">${escapeHtml(s.title)}</div>
                                <div style="font-size:0.8em;color:#64748b;border-top:1px dotted #94a3b8;padding-top:4px;">${escapeHtml(s.subtitle || '')}</div>
                            </div>`).join('')}
                    </div>`;
            },

            footer: () => {
                if (cfg.showFooter === false) return '';
                const docInfo = data.docInfo || {};
                const auditParts = [];
                if (cfg.showCreatedBy !== false && docInfo.createdBy) auditParts.push(`سجّله: ${escapeHtml(docInfo.createdBy)}`);
                if (cfg.showCreatedAt !== false && docInfo.createdAt) auditParts.push(`تاريخ التسجيل: ${escapeHtml(docInfo.createdAt)}`);
                if (cfg.showPrintedBy !== false && ctx.printedBy) auditParts.push(`طُبع بواسطة: ${escapeHtml(ctx.printedBy)}`);
                if (cfg.showPrintDate !== false) auditParts.push(`تاريخ الطباعة: ${escapeHtml(nowStr)}`);
                const qrSize = Math.min(180, Math.max(48, parseInt(cfg.qrCodeSizePx, 10) || 84));
                const footerQr = (cfg.showQrCode && cfg.qrCodePosition === 'footer' && data.qrCodeDataUri)
                    ? `<div class="erp-qr-box"><img class="erp-qr-img" src="${escapeHtml(data.qrCodeDataUri)}" alt="QR" style="width:${qrSize}px;height:${qrSize}px;" /></div>`
                    : '';
                return `
                    <div class="erp-print-footer">
                        <div>
                            <div>${escapeHtml(cfg.footerText || '')}</div>
                            <div class="erp-print-footer-audit">${auditParts.join(' | ')}</div>
                        </div>
                        ${footerQr}
                    </div>`;
            }
        };

        const bodyHtml = order.map(k => (sections[k] ? sections[k]() : '')).join('');

        return `
            <div class="erp-print-paper" style="${widthStyle}${paddingStyle}font-family:'${fontFamily}',Tahoma,Arial,sans-serif;font-size:${fontSize}px;color:${accent};">
                ${watermarkHtml}
                <div class="erp-print-content">${bodyHtml}</div>
            </div>`;
    }

    const AGENT_STORAGE_KEY = 'erp2026_printer_routing_v1';
    let cachedPrintCssText = null;
    let cachedPrintCssUrl = null;

    function getEngineCssUrl() {
        const link = document.querySelector('link[href*="erp-print-engine.css"]');
        return (link && link.getAttribute('href')) || '/css/erp-print-engine.css';
    }

    function getWorkstationConfig() {
        const def = {
            agentUrl: 'http://127.0.0.1:9199',
            apiKey: '',
            enableSilentAgent: true,
            roles: { A4: '', A5: '', Thermal80: '', Barcode: '' }
        };
        try {
            const raw = localStorage.getItem(AGENT_STORAGE_KEY);
            if (!raw) return def;
            const parsed = JSON.parse(raw);
            return Object.assign({}, def, parsed, {
                roles: Object.assign({}, def.roles, parsed?.roles || {})
            });
        } catch (e) {
            return def;
        }
    }

    function saveWorkstationConfig(cfg) {
        const merged = Object.assign({}, getWorkstationConfig(), cfg || {}, {
            roles: Object.assign({}, getWorkstationConfig().roles, cfg?.roles || {})
        });
        localStorage.setItem(AGENT_STORAGE_KEY, JSON.stringify(merged));
        return merged;
    }

    function resolveTargetPrinter(cfg, overridePrinter) {
        if (overridePrinter && String(overridePrinter).trim()) return String(overridePrinter).trim();
        if (cfg?.preferredPrinterName && String(cfg.preferredPrinterName).trim()) return String(cfg.preferredPrinterName).trim();

        const ws = getWorkstationConfig();
        let role = (cfg?.printerRole || 'auto').trim();
        if (!role || role.toLowerCase() === 'auto') {
            if (cfg?.paperSize === 'Thermal80') role = 'Thermal80';
            else if (cfg?.paperSize === 'A5') role = 'A5';
            else role = 'A4';
        }
        return ws.roles?.[role] || '';
    }

    async function agentFetch(path, options) {
        const ws = getWorkstationConfig();
        const baseUrl = String(ws.agentUrl || 'http://127.0.0.1:9199').replace(/\/+$/, '');
        const ctrl = new AbortController();
        const timer = setTimeout(() => ctrl.abort(), (options && options.timeoutMs) || 4500);
        try {
            const headers = Object.assign({}, (options && options.headers) || {});
            if (ws.apiKey) headers['X-ERP-Print-Key'] = ws.apiKey;
            const res = await fetch(`${baseUrl}${path}`, {
                method: (options && options.method) || 'GET',
                mode: 'cors',
                cache: 'no-store',
                headers,
                body: options && options.body ? options.body : undefined,
                signal: ctrl.signal
            });
            return await res.json();
        } finally {
            clearTimeout(timer);
        }
    }

    async function loadEngineCssText() {
        const cssUrl = getEngineCssUrl();
        if (cachedPrintCssText !== null && cachedPrintCssUrl === cssUrl) return cachedPrintCssText;
        try {
            const res = await fetch(cssUrl, { cache: 'no-cache' });
            if (res.ok) {
                cachedPrintCssText = await res.text();
                cachedPrintCssUrl = cssUrl;
                return cachedPrintCssText;
            }
        } catch (e) { }
        return '';
    }

    async function buildSelfContainedPrintHtml(cfg, ctx, data) {
        const paper = getPaperSizeMm(cfg);
        const mTop = cfg.letterheadMode ? (cfg.letterheadTopMm ?? 35) : (cfg.marginTopMm ?? 12);
        const mBottom = cfg.letterheadMode ? (cfg.letterheadBottomMm ?? 20) : (cfg.marginBottomMm ?? 12);
        const mRight = cfg.marginRightMm ?? 12;
        const mLeft = cfg.marginLeftMm ?? 12;

        const engineCss = await loadEngineCssText();
        const origin = window.location.origin;
        const docHtml = buildDocumentHtml(cfg, ctx, data, false)
            .replace(/src="(\/(?:uploads|images)\/[^"]+)"/gi, (_, p) => `src="${origin}${p}"`);

        return `<!DOCTYPE html>
<html lang="ar" dir="rtl">
<head>
    <meta charset="utf-8" />
    <title>${escapeHtml(cfg.customReportTitle || data.title || 'طباعة')}</title>
    <style>${engineCss}</style>
    <style>
        @page { size: ${paper.css}; margin: ${mTop}mm ${mRight}mm ${mBottom}mm ${mLeft}mm; }
        body { margin: 0; padding: 0; background: #fff; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        .erp-print-paper { box-shadow: none !important; width: 100% !important; min-height: auto !important; }
    </style>
</head>
<body>${docHtml}</body>
</html>`;
    }

    function showPrintToast(msg, isError) {
        let el = document.getElementById('erpPrintAgentToast');
        if (!el) {
            el = document.createElement('div');
            el.id = 'erpPrintAgentToast';
            el.style.cssText = 'position:fixed;bottom:18px;left:18px;z-index:99999;padding:10px 16px;border-radius:8px;font-size:0.88rem;font-weight:700;box-shadow:0 6px 20px rgba(0,0,0,0.2);transition:opacity 0.25s;';
            document.body.appendChild(el);
        }
        el.style.background = isError ? '#b91c1c' : '#15803d';
        el.style.color = '#fff';
        el.style.opacity = '1';
        el.textContent = msg;
        clearTimeout(el._hideTimer);
        el._hideTimer = setTimeout(() => { el.style.opacity = '0'; }, 3200);
    }

    async function trySilentAgentPrint(cfg, ctx, data, overridePrinter) {
        const ws = getWorkstationConfig();
        if (!ws.enableSilentAgent) return false;
        const printerName = resolveTargetPrinter(cfg, overridePrinter);
        const fullHtml = await buildSelfContainedPrintHtml(cfg, ctx, data);
        try {
            const resp = await agentFetch('/print', {
                method: 'POST',
                timeoutMs: 8000,
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    html: fullHtml,
                    printerName,
                    paperSize: cfg.paperSize || 'A4',
                    orientation: cfg.orientation || 'portrait',
                    copies: cfg.defaultCopies || 1,
                    marginTopMm: cfg.letterheadMode ? (cfg.letterheadTopMm ?? 35) : (cfg.marginTopMm ?? 12),
                    marginRightMm: cfg.marginRightMm ?? 12,
                    marginBottomMm: cfg.letterheadMode ? (cfg.letterheadBottomMm ?? 20) : (cfg.marginBottomMm ?? 12),
                    marginLeftMm: cfg.marginLeftMm ?? 12,
                    openCashDrawer: !!cfg.openCashDrawer,
                    jobTitle: cfg.customReportTitle || data.title || 'ERP 2026 Print'
                })
            });
            if (resp && resp.ok) {
                showPrintToast(`✓ تمت الطباعة مباشرة على: ${resp.printerUsed || printerName || 'الطابعة الافتراضية'}`, false);
                return true;
            }
            if (resp && resp.message) {
                showPrintToast(resp.message, true);
            }
            return false;
        } catch (e) {
            // Agent not installed or offline -> silently fall back to normal browser print
            return false;
        }
    }

    async function printWithConfig(cfg, ctx, data, opts) {
        cfg = cfg || {};
        const ws = getWorkstationConfig();
        if (ws.enableSilentAgent && (cfg.directSilentPrint || opts?.forceSilent || opts?.overridePrinter)) {
            const sentSilently = await trySilentAgentPrint(cfg, ctx, data, opts?.overridePrinter || '');
            if (sentSilently) return;
        }

        const paper = getPaperSizeMm(cfg);
        const mTop = cfg.letterheadMode ? (cfg.letterheadTopMm ?? 35) : (cfg.marginTopMm ?? 12);
        const mBottom = cfg.letterheadMode ? (cfg.letterheadBottomMm ?? 20) : (cfg.marginBottomMm ?? 12);
        const mRight = cfg.marginRightMm ?? 12;
        const mLeft = cfg.marginLeftMm ?? 12;

        const docHtml = buildDocumentHtml(cfg, ctx, data, false);

        const cssUrl = getEngineCssUrl();
        const engineCss = await loadEngineCssText();
        const cssTag = engineCss
            ? `<style>${engineCss}</style>`
            : `<link href="${escapeHtml(cssUrl)}" rel="stylesheet" />`;
        const iframe = document.createElement('iframe');
        iframe.style.position = 'fixed';
        iframe.style.right = '0';
        iframe.style.bottom = '0';
        iframe.style.width = '0';
        iframe.style.height = '0';
        iframe.style.border = '0';
        document.body.appendChild(iframe);

        let printed = false;
        let cleanupTimer = null;
        const scheduleCleanup = (delayMs) => {
            clearTimeout(cleanupTimer);
            cleanupTimer = setTimeout(() => {
                try { iframe.remove(); } catch (e) { }
            }, delayMs);
        };
        const triggerPrint = () => {
            if (printed) return;
            printed = true;
            setTimeout(() => {
                try {
                    const win = iframe.contentWindow;
                    if (!win) {
                        scheduleCleanup(100);
                        return;
                    }
                    win.addEventListener('afterprint', () => scheduleCleanup(300), { once: true });
                    win.focus();
                    win.print();
                } catch (e) {
                    console.warn('Print iframe error:', e);
                }
                scheduleCleanup(4000);
            }, 80);
        };

        iframe.onload = triggerPrint;

        const idoc = iframe.contentWindow.document;
        idoc.open();
        idoc.write(`<!DOCTYPE html>
<html lang="ar" dir="rtl">
<head>
    <meta charset="utf-8" />
    <title>${escapeHtml(cfg.customReportTitle || data.title || 'طباعة')}</title>
    ${cssTag}
    <style>
        @page {
            size: ${paper.css};
            margin: ${mTop}mm ${mRight}mm ${mBottom}mm ${mLeft}mm;
        }
        body { margin: 0; padding: 0; background: #fff; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        .erp-print-paper { box-shadow: none !important; width: 100% !important; min-height: auto !important; }
    </style>
</head>
<body>${docHtml}</body>
</html>`);
        idoc.close();

        // Safety fallback in case load fired synchronously or was missed on cached stylesheet
        setTimeout(triggerPrint, 600);
    }

    function extractPageReportData(tableSelector) {
        const titleEl = document.querySelector('[data-print-title]') || document.querySelector('h4, h3');
        const title = titleEl ? titleEl.textContent.trim() : document.title;

        const metaItems = [];
        // 1. Explicit document metadata container (e.g., Invoices / Vouchers / Documents)
        const metaContainer = document.querySelector('[data-print-meta-container]');
        if (metaContainer) {
            metaContainer.querySelectorAll('[data-print-meta-label]').forEach(el => {
                const label = (el.dataset.printMetaLabel || '').trim();
                const value = (el.dataset.printMetaValue || '').trim();
                if (label && value && value !== '—') metaItems.push({ label, value });
            });
            metaContainer.querySelectorAll(':scope > div').forEach(col => {
                const lblEl = col.querySelector('.text-muted');
                const valEl = col.querySelector('.fw-bold');
                if (!lblEl || !valEl) return;
                const label = lblEl.textContent.replace(':', '').trim();
                const value = valEl.textContent.replace(/\s+/g, ' ').trim();
                if (label && value && value !== '—') {
                    metaItems.push({ label, value });
                }
            });
        }

        // 2. Filter form metadata (Reports)
        const filterForm = document.getElementById('filterForm');
        if (filterForm) {
            filterForm.querySelectorAll('select, input[type="date"], input[type="text"]').forEach(el => {
                if (el.offsetParent === null) return;
                const labelEl = el.closest('.col-md-2, .col-md-3, .col-md-4, .col-auto, div')?.querySelector('label');
                const label = labelEl ? labelEl.textContent.replace('*', '').trim() : '';
                let val = '';
                if (el.tagName === 'SELECT') {
                    val = el.selectedOptions[0]?.text?.trim() || '';
                    if (val.startsWith('--')) val = '';
                } else {
                    val = el.value?.trim() || '';
                }
                if (label && val) metaItems.push({ label, value: val });
            });
        }

        const table = tableSelector
            ? document.querySelector(tableSelector)
            : (document.querySelector('table[data-print-table]')
                || document.querySelector('.table-responsive table')
                || document.querySelector('table.table'));

        const allHeaders = [];
        const allRows = [];
        let tfootHtml = '';

        if (table) {
            const headerRow = table.querySelector('thead tr:last-child') || table.querySelector('tr');
            if (headerRow) {
                headerRow.querySelectorAll('th, td').forEach(th => {
                    if (!th.classList.contains('d-print-none') && !th.classList.contains('no-print')) {
                        allHeaders.push(th.textContent.trim());
                    }
                });
            }

            table.querySelectorAll('tbody tr').forEach(tr => {
                if (tr.classList.contains('d-print-none') || tr.classList.contains('no-print')) return;
                const cells = [];
                tr.querySelectorAll('td, th').forEach(td => {
                    if (!td.classList.contains('d-print-none') && !td.classList.contains('no-print')) {
                        cells.push(td.innerHTML);
                    }
                });
                if (cells.length) allRows.push(cells);
            });

            const tfoot = table.querySelector('tfoot');
            if (tfoot) tfootHtml = tfoot.innerHTML;
        }

        const summaryEl = document.querySelector('[data-print-summary]');
        const summaryHtml = summaryEl ? summaryEl.innerHTML : '';

        let party = null;
        const partyEl = document.querySelector('[data-print-party]');
        if (partyEl) {
            party = {
                partyType: (partyEl.dataset.partyType || '').trim(),
                sectionTitle: (partyEl.dataset.partyTitle || '').trim(),
                code: (partyEl.dataset.partyCode || '').trim(),
                name: (partyEl.dataset.partyName || '').trim(),
                phone: (partyEl.dataset.partyPhone || '').trim(),
                address: (partyEl.dataset.partyAddress || '').trim(),
                taxNumber: (partyEl.dataset.partyTax || '').trim(),
                commercialRegister: (partyEl.dataset.partyCr || '').trim(),
                email: (partyEl.dataset.partyEmail || '').trim(),
                salesmanName: (partyEl.dataset.partySalesman || '').trim(),
                categoryName: (partyEl.dataset.partyCategory || '').trim(),
                notes: (partyEl.dataset.partyNotes || '').trim()
            };
        }

        let docInfo = null;
        if (metaContainer) {
            docInfo = {
                docNumber: (metaContainer.dataset.printDocNumber || '').trim(),
                docDate: (metaContainer.dataset.printDocDate || '').trim(),
                transactionType: (metaContainer.dataset.printTxType || '').trim(),
                paymentType: (metaContainer.dataset.printPaymentType || '').trim(),
                currency: (metaContainer.dataset.printCurrency || '').trim(),
                referenceNumber: (metaContainer.dataset.printRefNumber || '').trim(),
                createdBy: (metaContainer.dataset.printCreatedBy || '').trim(),
                createdAt: (metaContainer.dataset.printCreatedAt || '').trim(),
                docNotes: (metaContainer.dataset.printDocNotes || '').trim(),
                salesman: (metaContainer.dataset.printSalesman || '').trim(),
                driverName: (metaContainer.dataset.printDriverName || '').trim(),
                driverPhone: (metaContainer.dataset.printDriverPhone || '').trim(),
                vehicleName: (metaContainer.dataset.printVehicleName || '').trim(),
                vehiclePlateNumber: (metaContainer.dataset.printVehiclePlate || '').trim(),
                accountantNotes: (metaContainer.dataset.printAccountantNotes || '').trim(),
                commissionAccount: (metaContainer.dataset.printCommissionAccount || '').trim(),
                commissionAmount: (metaContainer.dataset.printCommissionAmount || '').trim()
            };
        }

        return { title, party, docInfo, metaItems, allHeaders, allRows, tfootHtml, summaryHtml };
    }

    function normHeader(s) {
        return String(s ?? '').replace(/\s+/g, ' ').trim();
    }

    const COLUMN_ALIAS_GROUPS = [
        ['سعر الوحدة', 'تكلفة الوحدة', 'السعر', 'سعر البيع', 'سعر الشراء', 'متوسط التكلفة', 'unitPrice', 'unitCost', 'price', 'cost'],
        ['الإجمالي الصافي', 'إجمالي القيمة', 'الإجمالي', 'الصافي', 'صافي الإجمالي', 'القيمة', 'netTotal', 'totalValue', 'total'],
        ['قيمة الضريبة', 'الضريبة', 'ضريبة القيمة المضافة', 'vatAmount', 'taxAmount', 'tax'],
        ['ض.ق.م (%)', 'نسبة الضريبة', 'ض.ق.م', 'vatRate', 'taxRate'],
        ['الخصم', 'قيمة الخصم', 'إجمالي الخصم', 'discount', 'discountAmount'],
        ['المستودع', 'المخزن', 'warehouse'],
        ['التتبع', 'التتبع / السيريال', 'السيريال', 'tracking']
    ];

    function findAliasGroup(key, label) {
        const nk = normHeader(key).toLowerCase();
        const nl = normHeader(label).toLowerCase();
        for (const grp of COLUMN_ALIAS_GROUPS) {
            if (grp.some(a => {
                const al = a.toLowerCase();
                return al === nk || al === nl;
            })) {
                return grp;
            }
        }
        return null;
    }

    function matchSavedColumnsToHeaders(headers, savedCols) {
        const normHeaders = headers.map(normHeader);
        const matchedIndexByPos = new Array(savedCols.length).fill(-1);
        const usedIndices = new Set();

        // Pass 1: Exact match claims indices first
        savedCols.forEach((sc, pos) => {
            if (sc.isCalculated) return;
            const sk = normHeader(sc.key).toLowerCase();
            const sl = normHeader(sc.label).toLowerCase();
            const idx = normHeaders.findIndex(h => {
                const hl = h.toLowerCase();
                return hl === sk || hl === sl;
            });
            if (idx >= 0 && !usedIndices.has(idx)) {
                usedIndices.add(idx);
                matchedIndexByPos[pos] = idx;
            }
        });

        // Pass 2: Semantic alias fallback for unclaimed indices
        savedCols.forEach((sc, pos) => {
            if (sc.isCalculated || matchedIndexByPos[pos] >= 0) return;
            const grp = findAliasGroup(sc.key, sc.label);
            if (!grp) return;
            const idx = normHeaders.findIndex((h, hi) => {
                if (usedIndices.has(hi)) return false;
                const hl = h.toLowerCase();
                return grp.some(a => a.toLowerCase() === hl);
            });
            if (idx >= 0 && !usedIndices.has(idx)) {
                usedIndices.add(idx);
                matchedIndexByPos[pos] = idx;
            }
        });

        return { matchedIndexByPos, usedIndices };
    }

    function classifySummaryText(text) {
        const t = String(text ?? '').toLowerCase();
        if (!t) return null;
        if (t.includes('قبل الخصم') || t.includes('قبل الضريبة') || t.includes('الإجمالي الفرعي') || t.includes('subtotal')) return 'subtotal';
        if (t.includes('الخصم') || t.includes('الخصومات') || t.includes('discount')) return 'discount';
        if (t.includes('المصاريف') || t.includes('الإضافات') || t.includes('additions')) return 'additions';
        if (t.includes('ضريبة') || t.includes('ض.ق.م') || t.includes('vat') || t.includes('tax')) return 'tax';
        if (t.includes('الصافي') || t.includes('النهائي') || t.includes('المطلوب') || t.includes('net total') || t.includes('grand total')) return 'net';
        return null;
    }

    function filterSummaryHtml(rawHtml, cfg) {
        const safe = sanitizeHtmlFragment(rawHtml);
        if (!safe) return '';
        const tpl = document.createElement('template');
        tpl.innerHTML = safe;

        const hideMap = {
            subtotal: cfg.showSummarySubtotal === false,
            discount: cfg.showSummaryDiscount === false,
            additions: cfg.showSummaryAdditions === false,
            tax: cfg.showSummaryTax === false,
            net: cfg.showSummaryNetTotal === false
        };

        tpl.content.querySelectorAll('[data-summary-item]').forEach(el => {
            const k = (el.dataset.summaryItem || '').trim().toLowerCase();
            if (hideMap[k]) el.remove();
        });

        const container = (tpl.content.children.length === 1 && !tpl.content.children[0].dataset?.summaryItem && !classifySummaryText(tpl.content.children[0].textContent))
            ? tpl.content.children[0]
            : tpl.content;

        Array.from(container.children).forEach(el => {
            if (el.tagName === 'HR' || el.dataset?.summaryDivider) return;
            if (el.dataset?.summaryItem) return;
            const k = classifySummaryText(el.textContent);
            if (k && hideMap[k]) el.remove();
        });

        if (cfg.showSummaryCurrency === false) {
            tpl.content.querySelectorAll('[data-summary-currency]').forEach(el => el.remove());
        }

        // Clean up orphan <hr> / dividers if no content remains above or below them
        const children = Array.from(container.children);
        children.forEach((el, idx) => {
            if (el.tagName === 'HR' || el.dataset?.summaryDivider) {
                const hasBefore = children.slice(0, idx).some(x => x.isConnected && x.tagName !== 'HR' && !x.dataset?.summaryDivider);
                const hasAfter = children.slice(idx + 1).some(x => x.isConnected && x.tagName !== 'HR' && !x.dataset?.summaryDivider);
                if (!hasBefore || !hasAfter) el.remove();
            }
        });

        if (!(tpl.content.textContent || '').trim()) return '';
        return tpl.innerHTML;
    }

    function applySavedColumnsToExtracted(extracted, cfg) {
        const savedCols = (cfg && Array.isArray(cfg.columns)) ? cfg.columns : [];
        if (!extracted.allHeaders.length || !savedCols.length) {
            return {
                title: extracted.title,
                party: extracted.party,
                docInfo: extracted.docInfo,
                metaItems: extracted.metaItems,
                headers: extracted.allHeaders,
                rows: extracted.allRows,
                tfootHtml: extracted.tfootHtml,
                summaryHtml: extracted.summaryHtml
            };
        }

        const { matchedIndexByPos } = matchSavedColumnsToHeaders(extracted.allHeaders, savedCols);
        const orderedEntries = [];

        savedCols.forEach((sc, pos) => {
            const idx = matchedIndexByPos[pos];
            if (idx >= 0 && sc.visible !== false) {
                orderedEntries.push({ idx, label: sc.label || extracted.allHeaders[idx] });
            }
        });

        // Fall back to all headers ONLY if nothing matched or hiding left 0 columns.
        // Never blindly append unlisted DOM columns when the template schema matched!
        const active = orderedEntries.length > 0
            ? orderedEntries
            : extracted.allHeaders.map((h, idx) => ({ idx, label: h }));

        const isExactOriginalOrder = active.length === extracted.allHeaders.length
            && active.every((e, pos) => e.idx === pos);

        return {
            title: extracted.title,
            party: extracted.party,
            docInfo: extracted.docInfo,
            metaItems: extracted.metaItems,
            headers: active.map(e => e.label),
            rows: extracted.allRows.map(r => active.map(e => r[e.idx] ?? '')),
            tfootHtml: isExactOriginalOrder ? extracted.tfootHtml : '',
            summaryHtml: extracted.summaryHtml
        };
    }

    function stashDiscoveredColumnsForDesigner(reportKey, headers) {
        try {
            if (headers && headers.length) {
                sessionStorage.setItem(`erp_print_cols_${reportKey}`, JSON.stringify(headers));
            }
        } catch (e) { /* ignore storage quota */ }
    }

    /**
     * Direct 1-click printing using the saved default template (no Designer or Modal needed).
     */
    function filterExtractedByRestrictedColumns(extracted, restrictedKeys) {
        if (!Array.isArray(restrictedKeys) || restrictedKeys.length === 0) return extracted;
        const restrictedSet = new Set(restrictedKeys.map(k => normHeader(k).toLowerCase()));
        const allowedIndices = [];
        extracted.allHeaders.forEach((h, idx) => {
            if (!restrictedSet.has(normHeader(h).toLowerCase())) {
                allowedIndices.push(idx);
            }
        });
        if (allowedIndices.length === extracted.allHeaders.length) return extracted;
        return {
            title: extracted.title,
            party: extracted.party,
            docInfo: extracted.docInfo,
            metaItems: extracted.metaItems,
            allHeaders: allowedIndices.map(i => extracted.allHeaders[i]),
            allRows: extracted.allRows.map(r => allowedIndices.map(i => r[i] ?? '')),
            tfootHtml: '',
            summaryHtml: extracted.summaryHtml
        };
    }

    function needsServerRender(cfg) {
        if (!cfg) return false;
        if (cfg.templateMode === 'custom_html') return true;
        if (cfg.showQrCode === true || cfg.showTafqeet === true) return true;
        if (cfg.decimalPlaces !== null && cfg.decimalPlaces !== undefined && cfg.decimalPlaces !== '') return true;
        if (Array.isArray(cfg.columns) && cfg.columns.some(c =>
            c.isCalculated
            || (c.aggregate && c.aggregate !== 'none')
            || (c.format && c.format !== 'text')
            || (c.decimalPlaces !== null && c.decimalPlaces !== undefined && c.decimalPlaces !== ''))) {
            return true;
        }
        return false;
    }

    function isNonMonetaryHeaderClient(header) {
        const h = normHeader(header).toLowerCase();
        if (!h || h === '#' || h === 'م') return true;
        return ['كود', 'رقم', 'هاتف', 'ضريبي', 'سجل', 'تاريخ', 'تتبع', 'code', 'date', 'phone', 'serial', 'id']
            .some(t => h.includes(t));
    }

    function formatPureNumericCellClient(cellHtml, decimals) {
        const dec = Math.min(6, Math.max(0, parseInt(decimals, 10)));
        if (Number.isNaN(dec)) return cellHtml;
        const tmp = document.createElement('div');
        tmp.innerHTML = String(cellHtml ?? '');
        const clean = (tmp.textContent || '').trim();
        const m = clean.match(/^\s*(-?[\d\u0660-\u0669\u06F0-\u06F9]+(?:,[\d\u0660-\u0669\u06F0-\u06F9]{3})*(?:[.\u066B][\d\u0660-\u0669\u06F0-\u06F9]+)?)\s*(%|EGP|USD|EUR|SAR|AED|KWD|GBP|ج\.م|ر\.س)?\s*$/i);
        if (!m) return cellHtml;
        const normalized = m[1]
            .replace(/[\u0660-\u0669]/g, ch => String(ch.charCodeAt(0) - 0x0660))
            .replace(/[\u06F0-\u06F9]/g, ch => String(ch.charCodeAt(0) - 0x06F0))
            .replace(/,/g, '')
            .replace(/\u066B/g, '.');
        const num = Number(normalized);
        if (!Number.isFinite(num)) return cellHtml;
        const formatted = num.toLocaleString('en-US', { minimumFractionDigits: dec, maximumFractionDigits: dec });
        const suffix = m[2] || '';
        return suffix ? (suffix === '%' ? `${formatted}%` : `${formatted} ${suffix}`) : formatted;
    }

    async function renderDocumentHtmlAsync(cfg, ctx, runtimeOrExtracted, isPreview, opts) {
        cfg = cfg || {};
        ctx = ctx || {};
        opts = opts || {};

        const isExtracted = Array.isArray(runtimeOrExtracted?.allHeaders);
        const baseData = isExtracted
            ? applySavedColumnsToExtracted(runtimeOrExtracted, cfg)
            : (runtimeOrExtracted || {});

        if (!needsServerRender(cfg)) {
            return {
                html: buildDocumentHtml(cfg, ctx, baseData, isPreview),
                evaluatedData: baseData,
                warnings: []
            };
        }

        const docCtx = detectDocumentContext();
        const rawHeaders = isExtracted ? runtimeOrExtracted.allHeaders : (runtimeOrExtracted.headers || []);
        const rawRows = isExtracted ? runtimeOrExtracted.allRows : (runtimeOrExtracted.rows || []);

        const payload = {
            templateId: opts.templateId || ctx.activeTemplateId || null,
            reportKey: opts.reportKey || ctx.reportKey || detectReportKey(),
            documentId: opts.documentId || docCtx.documentId || null,
            transactionTypeId: opts.transactionTypeId || docCtx.transactionTypeId || ctx.transactionTypeId || null,
            documentType: opts.documentType || docCtx.documentType || ctx.documentType || null,
            documentSubType: opts.documentSubType || docCtx.documentSubType || ctx.documentSubType || null,
            reportType: opts.reportType || docCtx.reportType || ctx.reportType || null,
            printProfileId: opts.printProfileId || ctx.activeProfileId || null,
            isPreview: !!isPreview,
            draftConfig: opts.draftConfig || null,
            data: {
                title: runtimeOrExtracted.title || '',
                docInfo: runtimeOrExtracted.docInfo || null,
                party: runtimeOrExtracted.party || null,
                metaItems: runtimeOrExtracted.metaItems || [],
                headers: rawHeaders,
                rows: rawRows,
                tfootHtml: runtimeOrExtracted.tfootHtml || '',
                summaryHtml: runtimeOrExtracted.summaryHtml || ''
            }
        };

        try {
            const tokenEl = document.querySelector('input[name="__RequestVerificationToken"]');
            const headers = { 'Content-Type': 'application/json' };
            if (tokenEl) headers['RequestVerificationToken'] = tokenEl.value;

            const res = await fetch('/PrintTemplates/RenderCustom', {
                method: 'POST',
                headers,
                body: JSON.stringify(payload)
            });
            const json = await res.json();
            if (res.ok && json.success && json.data) {
                const srv = json.data;
                const evaluatedData = Object.assign({}, baseData, {
                    headers: srv.evaluatedHeaders || baseData.headers,
                    rows: srv.evaluatedRows || baseData.rows,
                    evaluatedFooterCells: srv.evaluatedFooterCells || [],
                    tafqeetText: srv.tafqeetText || '',
                    qrCodeDataUri: srv.qrCodeDataUri || '',
                    customRenderedHtml: srv.templateMode === 'custom_html' ? (srv.renderedHtml ?? '') : undefined,
                    customScopedCss: srv.templateMode === 'custom_html' ? (srv.scopedCss ?? '') : ''
                });
                return {
                    html: buildDocumentHtml(cfg, ctx, evaluatedData, isPreview),
                    evaluatedData,
                    warnings: srv.warnings || []
                };
            }
        } catch (e) {
            console.warn('RenderCustom fallback:', e);
        }

        return {
            html: buildDocumentHtml(cfg, ctx, baseData, isPreview),
            evaluatedData: baseData,
            warnings: []
        };
    }

    async function printDirect(reportKey, options) {
        const rk = reportKey || detectReportKey();
        let extracted = extractPageReportData(options?.tableSelector);

        // If page has no extractable table (e.g., standalone custom voucher print), fallback cleanly
        if (!extracted.allHeaders.length && !extracted.allRows.length && !options?.forceEngine) {
            window.print();
            return;
        }

        let resolved = null;
        try {
            const res = await fetch(buildResolveUrl(rk), { cache: 'no-store' });
            const json = await res.json();
            if (res.status === 403 || res.status === 404 || json.success === false) {
                alert(json.message || 'غير مصرح بطباعة هذا المستند.');
                return;
            }
            if (json.success) resolved = json.data;
        } catch (e) {
            console.warn('Direct print resolve fallback:', e);
        }

        if (resolved?.restrictedColumnKeys?.length) {
            extracted = filterExtractedByRestrictedColumns(extracted, resolved.restrictedColumnKeys);
        }
        if (resolved && resolved.canViewPrice === false) {
            extracted.summaryHtml = '';
            if (extracted.docInfo) {
                extracted.docInfo.commissionAccount = '';
                extracted.docInfo.commissionAmount = '';
            }
        }
        const cfg = resolved?.effectiveConfig || {};
        const rendered = await renderDocumentHtmlAsync(cfg, resolved || {}, extracted, false, {
            reportKey: rk,
            templateId: resolved?.activeTemplateId || null
        });
        logPrintAudit(rk, resolved?.activeTemplateId || null, false);
        printWithConfig(cfg, resolved || {}, rendered.evaluatedData);
    }

    // ═══════════ SMART PRINT PREVIEW MODAL ═══════════
    let modalState = null;

    function ensureModalDom() {
        if (document.getElementById('erpSmartPrintModal')) return;
        const html = `
<div class="modal fade" id="erpSmartPrintModal" tabindex="-1" aria-hidden="true">
    <div class="modal-dialog modal-xl modal-dialog-centered">
        <div class="modal-content">
            <div class="modal-header py-2 bg-dark text-white">
                <h6 class="modal-title fw-bold mb-0">
                    <i class="fa-solid fa-print me-2"></i>معاينة وتخصيص الطباعة السريع
                </h6>
                <button type="button" class="btn-close btn-close-white" data-bs-dismiss="modal"></button>
            </div>
            <div class="modal-body p-3">
                <div class="smart-print-grid">
                    <div class="border rounded p-3 bg-light overflow-auto" style="max-height:74vh;">
                        <div class="mb-2">
                            <label class="form-label small fw-bold mb-1">قالب الطباعة المحفوظ</label>
                            <div class="input-group input-group-sm">
                                <select id="spTemplateSelect" class="form-select form-select-sm"></select>
                                <button type="button" id="spBtnSetDefault" class="btn btn-outline-success d-none" title="تعيين هذا القالب كافتراضي لزر الطباعة المباشرة">
                                    <i class="fa-solid fa-star"></i> افتراضي
                                </button>
                            </div>
                            <div id="spDefaultFeedback" class="small text-success fw-bold mt-1 d-none"></div>
                        </div>
                        <div class="row g-2 mb-2">
                            <div class="col-6">
                                <label class="form-label small fw-bold mb-1">مقاس الورق</label>
                                <select id="spPaperSize" class="form-select form-select-sm">
                                    <option value="A4">A4</option>
                                    <option value="A5">A5</option>
                                    <option value="Letter">Letter</option>
                                    <option value="Thermal80">حراري 80mm</option>
                                </select>
                            </div>
                            <div class="col-6">
                                <label class="form-label small fw-bold mb-1">الاتجاه</label>
                                <select id="spOrientation" class="form-select form-select-sm">
                                    <option value="portrait">طولي</option>
                                    <option value="landscape">عرضي</option>
                                </select>
                            </div>
                        </div>
                        <div class="row g-2 mb-2">
                            <div class="col-6">
                                <label class="form-label small fw-bold mb-0">حجم الخط (<span id="spFontVal">12</span>px)</label>
                                <input type="range" id="spFontSize" class="form-range" min="9" max="16" />
                            </div>
                            <div class="col-6">
                                <label class="form-label small fw-bold mb-1">العلامات العشرية</label>
                                <select id="spDecimalPlaces" class="form-select form-select-sm">
                                    <option value="">افتراضي القالب</option>
                                    <option value="0">0 (بدون كسور)</option>
                                    <option value="1">1 (0.0)</option>
                                    <option value="2">2 (0.00)</option>
                                    <option value="3">3 (0.000)</option>
                                    <option value="4">4 (0.0000)</option>
                                </select>
                            </div>
                        </div>
                        <div class="form-check form-switch mb-1">
                            <input class="form-check-input" type="checkbox" id="spLetterhead" />
                            <label class="form-check-label small" for="spLetterhead">ورق مطبوع مسبقاً (Letterhead)</label>
                        </div>
                        <div class="form-check form-switch mb-1">
                            <input class="form-check-input" type="checkbox" id="spShowSummary" />
                            <label class="form-check-label small" for="spShowSummary">إظهار ملخص الإجماليات والضريبة</label>
                        </div>
                        <div class="form-check form-switch mb-2">
                            <input class="form-check-input" type="checkbox" id="spSignatures" />
                            <label class="form-check-label small" for="spSignatures">إظهار خانات التوقيعات</label>
                        </div>

                        <hr class="my-2" />
                        <div class="d-flex justify-content-between align-items-center mb-2">
                            <span class="small fw-bold"><i class="fa-solid fa-table-columns me-1"></i>الأعمدة (اضغط للتشغيل/الإخفاء)</span>
                            <div class="btn-group btn-group-sm">
                                <button type="button" class="btn btn-outline-primary py-0 px-2" id="spColsAll">الكل</button>
                                <button type="button" class="btn btn-outline-secondary py-0 px-2" id="spColsNone">إلغاء</button>
                            </div>
                        </div>
                        <div id="spColumnChips" class="sp-col-chips mb-3"></div>

                        <div class="mb-2 d-none" id="spPrinterOverrideBox">
                            <label class="form-label small fw-bold mb-1"><i class="fa-solid fa-bolt text-warning me-1"></i>طباعة مباشرة إلى طابعة محددة</label>
                            <select id="spPrinterOverride" class="form-select form-select-sm">
                                <option value="">تلقائي (حسب القالب / الدور)</option>
                            </select>
                        </div>

                        <div id="spDesignerSection" class="d-none border-top pt-2 mt-2">
                            <a id="spDesignerLink" href="/PrintTemplates/Designer" target="_blank" class="btn btn-outline-primary btn-sm w-100 fw-bold">
                                <i class="fa-solid fa-pen-ruler me-1"></i> فتح في المصمّم المرئي وحفظ القالب
                            </a>
                        </div>
                    </div>
                    <div class="smart-print-preview-stage">
                        <div id="spPreviewHost" style="transform:scale(0.8);transform-origin:top center;"></div>
                    </div>
                </div>
            </div>
            <div class="modal-footer py-2">
                <button type="button" class="btn btn-secondary btn-sm" data-bs-dismiss="modal">إغلاق</button>
                <button type="button" class="btn btn-primary btn-sm fw-bold px-4" id="spBtnPrintNow">
                    <i class="fa-solid fa-print me-1"></i> طباعة الآن / حفظ PDF
                </button>
            </div>
        </div>
    </div>
</div>`;
        document.body.insertAdjacentHTML('beforeend', html);

        document.getElementById('spTemplateSelect').addEventListener('change', onModalTemplateChange);
        document.getElementById('spBtnSetDefault').addEventListener('click', setModalTemplateAsDefault);
        ['spPaperSize', 'spOrientation', 'spFontSize', 'spDecimalPlaces', 'spLetterhead', 'spShowSummary', 'spSignatures'].forEach(id => {
            document.getElementById(id).addEventListener('input', renderModalPreview);
            document.getElementById(id).addEventListener('change', renderModalPreview);
        });
        document.getElementById('spColsAll').addEventListener('click', () => setAllColumnChips(true));
        document.getElementById('spColsNone').addEventListener('click', () => setAllColumnChips(false));
        document.getElementById('spBtnPrintNow').addEventListener('click', async () => {
            if (!modalState) return;
            const selId = parseInt(document.getElementById('spTemplateSelect').value || '0', 10) || null;
            const overridePrinter = document.getElementById('spPrinterOverride')?.value || '';
            const printOpts = overridePrinter ? { overridePrinter, forceSilent: true } : undefined;
            const { cfg, ctx, filteredData } = buildModalRuntimeData();
            const canEditDraft = !!(modalState.ctx && modalState.ctx.canDesign);
            const serverNeeded = needsServerRender(modalState.config) || (canEditDraft && needsServerRender(cfg));
            if (!serverNeeded) {
                logPrintAudit(modalState.reportKey, selId, false);
                printWithConfig(cfg, ctx, filteredData, printOpts);
                return;
            }
            const rendered = await renderDocumentHtmlAsync(cfg, ctx, modalState.extracted, false, {
                reportKey: modalState.reportKey,
                templateId: selId,
                draftConfig: canEditDraft ? cfg : null
            });
            logPrintAudit(modalState.reportKey, selId, false);
            printWithConfig(cfg, ctx, rendered.evaluatedData, printOpts);
        });
    }

    function setAllColumnChips(active) {
        if (!modalState) return;
        modalState.selectedColIndices = active
            ? modalState.extracted.allHeaders.map((_, i) => i)
            : [];
        renderColumnChips();
        renderModalPreview();
    }

    function renderColumnChips() {
        const box = document.getElementById('spColumnChips');
        box.innerHTML = '';
        const headers = modalState.extracted.allHeaders;
        if (!headers.length) {
            box.innerHTML = '<span class="text-muted small">لا يوجد جدول بيانات قابل للتخصيص في هذه الصفحة.</span>';
            return;
        }
        const selectedSet = new Set(modalState.selectedColIndices);
        headers.forEach((h, idx) => {
            const isActive = selectedSet.has(idx);
            const chip = document.createElement('button');
            chip.type = 'button';
            chip.className = `sp-col-chip ${isActive ? 'active' : ''}`;
            chip.innerHTML = `<i class="fa-solid ${isActive ? 'fa-check' : 'fa-plus'}"></i><span>${escapeHtml(h)}</span>`;
            chip.addEventListener('click', () => {
                if (selectedSet.has(idx)) {
                    modalState.selectedColIndices = modalState.selectedColIndices.filter(i => i !== idx);
                } else {
                    modalState.selectedColIndices.push(idx);
                    modalState.selectedColIndices.sort((a, b) => a - b);
                }
                renderColumnChips();
                renderModalPreview();
            });
            box.appendChild(chip);
        });
    }

    function computeSelectedIndicesFromConfig(headers, cfg) {
        const savedCols = (cfg && Array.isArray(cfg.columns)) ? cfg.columns : [];
        if (!savedCols.length) return headers.map((_, i) => i);

        const { matchedIndexByPos, usedIndices } = matchSavedColumnsToHeaders(headers, savedCols);
        const indices = [];

        savedCols.forEach((sc, pos) => {
            const idx = matchedIndexByPos[pos];
            if (idx >= 0 && sc.visible !== false) {
                indices.push(idx);
            }
        });

        if (indices.length === 0 && (usedIndices.size === 0 || !savedCols.some(c => c.visible !== false))) {
            return headers.map((_, i) => i);
        }
        return indices;
    }

    function onModalTemplateChange() {
        if (!modalState) return;
        const selId = parseInt(document.getElementById('spTemplateSelect').value || '0', 10);
        const found = modalState.availableTemplates.find(t => t.id === selId);
        modalState.config = found
            ? JSON.parse(JSON.stringify(found.config))
            : JSON.parse(JSON.stringify(modalState.defaultConfig));
        modalState.selectedColIndices = computeSelectedIndicesFromConfig(modalState.extracted.allHeaders, modalState.config);
        syncControlsFromConfig(modalState.config);
        renderColumnChips();
        renderModalPreview();
    }

    async function setModalTemplateAsDefault() {
        if (!modalState) return;
        const selId = parseInt(document.getElementById('spTemplateSelect').value || '0', 10);
        if (!selId) return;
        const tokenEl = document.querySelector('input[name="__RequestVerificationToken"]');
        const token = tokenEl ? tokenEl.value : '';
        try {
            const res = await fetch(`/PrintTemplates/SetDefault?id=${selId}`, {
                method: 'POST',
                headers: token ? { 'RequestVerificationToken': token } : {}
            });
            const data = await res.json();
            const fb = document.getElementById('spDefaultFeedback');
            fb.classList.remove('d-none', 'text-success', 'text-danger');
            if (data.success) {
                fb.classList.add('text-success');
                fb.textContent = '✓ تم تعيين القالب كافتراضي لزر الطباعة المباشرة';
                modalState.availableTemplates.forEach(t => t.isDefault = (t.id === selId));
                const sel = document.getElementById('spTemplateSelect');
                [...sel.options].forEach(opt => {
                    const tid = parseInt(opt.value, 10);
                    const t = modalState.availableTemplates.find(x => x.id === tid);
                    if (t) opt.text = `${t.nameAr}${t.isDefault ? ' (افتراضي)' : ''}`;
                });
            } else {
                fb.classList.add('text-danger');
                fb.textContent = data.message || 'تعذر التعيين كافتراضي.';
            }
            setTimeout(() => fb.classList.add('d-none'), 3500);
        } catch (e) {
            console.warn('SetDefault failed:', e);
        }
    }

    function syncControlsFromConfig(cfg) {
        document.getElementById('spPaperSize').value = cfg.paperSize || 'A4';
        document.getElementById('spOrientation').value = cfg.orientation || 'portrait';
        document.getElementById('spFontSize').value = cfg.fontSizePx || 12;
        document.getElementById('spFontVal').textContent = cfg.fontSizePx || 12;
        document.getElementById('spDecimalPlaces').value = (cfg.decimalPlaces === null || cfg.decimalPlaces === undefined) ? '' : String(cfg.decimalPlaces);
        document.getElementById('spLetterhead').checked = !!cfg.letterheadMode;
        document.getElementById('spShowSummary').checked = cfg.showSummary !== false;
        document.getElementById('spSignatures').checked = cfg.showSignatures !== false;
    }

    function buildModalRuntimeData() {
        const decRaw = document.getElementById('spDecimalPlaces').value;
        const decVal = decRaw === '' ? null : parseInt(decRaw, 10);
        const raw = modalState.extracted;
        const idxs = modalState.selectedColIndices;
        const selectedSet = new Set(idxs);

        const baseCfg = JSON.parse(JSON.stringify(modalState.config || {}));
        if (Array.isArray(baseCfg.columns) && baseCfg.columns.length > 0 && raw.allHeaders.length > 0) {
            const { matchedIndexByPos } = matchSavedColumnsToHeaders(raw.allHeaders, baseCfg.columns);
            baseCfg.columns.forEach((sc, pos) => {
                if (sc.isCalculated) return;
                const hIdx = matchedIndexByPos[pos];
                if (hIdx >= 0) sc.visible = selectedSet.has(hIdx);
            });
        }

        const cfg = Object.assign(baseCfg, {
            paperSize: document.getElementById('spPaperSize').value,
            orientation: document.getElementById('spOrientation').value,
            fontSizePx: parseInt(document.getElementById('spFontSize').value || '12', 10),
            decimalPlaces: decVal,
            letterheadMode: document.getElementById('spLetterhead').checked,
            showSummary: document.getElementById('spShowSummary').checked,
            showSignatures: document.getElementById('spSignatures').checked
        });
        document.getElementById('spFontVal').textContent = cfg.fontSizePx;

        const headers = idxs.map(i => raw.allHeaders[i]);
        let rows = raw.allRows.map(r => idxs.map(i => r[i] ?? ''));
        if (decVal !== null && !Number.isNaN(decVal)) {
            rows = rows.map(r => r.map((cell, ci) =>
                isNonMonetaryHeaderClient(headers[ci]) ? cell : formatPureNumericCellClient(cell, decVal)));
        }

        const filteredData = {
            title: raw.title,
            party: raw.party,
            docInfo: raw.docInfo,
            metaItems: raw.metaItems,
            headers,
            rows,
            tfootHtml: idxs.length === raw.allHeaders.length ? raw.tfootHtml : '',
            summaryHtml: raw.summaryHtml
        };

        return { cfg, ctx: modalState.ctx, filteredData };
    }

    let modalRenderTimer = null;
    function renderModalPreview() {
        if (!modalState) return;
        const { cfg, ctx, filteredData } = buildModalRuntimeData();
        const host = document.getElementById('spPreviewHost');
        const canEditDraft = !!(modalState.ctx && modalState.ctx.canDesign);
        const serverNeeded = needsServerRender(modalState.config) || (canEditDraft && needsServerRender(cfg));
        if (!serverNeeded) {
            host.innerHTML = buildDocumentHtml(cfg, ctx, filteredData, true);
            return;
        }
        clearTimeout(modalRenderTimer);
        modalRenderTimer = setTimeout(async () => {
            const selId = parseInt(document.getElementById('spTemplateSelect').value || '0', 10) || null;
            const rendered = await renderDocumentHtmlAsync(cfg, ctx, modalState.extracted, true, {
                reportKey: modalState.reportKey,
                templateId: selId,
                draftConfig: canEditDraft ? cfg : null
            });
            host.innerHTML = rendered.html;
        }, 120);
    }

    async function openModal(reportKey, options) {
        ensureModalDom();
        const rk = reportKey || detectReportKey();
        let extracted = extractPageReportData(options?.tableSelector);

        let resolved = null;
        try {
            const res = await fetch(buildResolveUrl(rk), { cache: 'no-store' });
            const json = await res.json();
            if (res.status === 403 || res.status === 404 || json.success === false) {
                alert(json.message || 'غير مصرح بالوصول إلى هذا المستند.');
                return;
            }
            if (json.success) resolved = json.data;
        } catch (e) {
            console.warn('PrintTemplates resolve fallback:', e);
        }

        if (resolved?.restrictedColumnKeys?.length) {
            extracted = filterExtractedByRestrictedColumns(extracted, resolved.restrictedColumnKeys);
        }
        if (resolved && resolved.canViewPrice === false) {
            extracted.summaryHtml = '';
            if (extracted.docInfo) {
                extracted.docInfo.commissionAccount = '';
                extracted.docInfo.commissionAmount = '';
            }
        }
        stashDiscoveredColumnsForDesigner(rk, extracted.allHeaders);

        const canDesign = resolved ? !!resolved.canDesign : !!getPerms().canDesign;
        const defaultCfg = resolved?.effectiveConfig || {};

        const initialIndices = computeSelectedIndicesFromConfig(extracted.allHeaders, defaultCfg);

        modalState = {
            reportKey: rk,
            ctx: resolved || {},
            defaultConfig: JSON.parse(JSON.stringify(defaultCfg)),
            config: JSON.parse(JSON.stringify(defaultCfg)),
            availableTemplates: resolved?.availableTemplates || [],
            extracted,
            selectedColIndices: initialIndices
        };

        const sel = document.getElementById('spTemplateSelect');
        sel.innerHTML = '';
        if (modalState.availableTemplates.length === 0) {
            sel.add(new Option('القالب الافتراضي للنظام', '0', true, true));
        } else {
            modalState.availableTemplates.forEach(t => {
                const lbl = `${t.nameAr}${t.isDefault ? ' (افتراضي)' : ''}`;
                sel.add(new Option(lbl, String(t.id), t.id === resolved.activeTemplateId, t.id === resolved.activeTemplateId));
            });
        }

        // Strict RBAC: only show Designer & Set-Default buttons if user has SystemSettings.PrintTemplates.Edit
        const designerSection = document.getElementById('spDesignerSection');
        const setDefBtn = document.getElementById('spBtnSetDefault');
        if (canDesign) {
            designerSection.classList.remove('d-none');
            document.getElementById('spDesignerLink').href = `/PrintTemplates/Designer?reportKey=${encodeURIComponent(rk)}`;
            if (modalState.availableTemplates.length > 0) setDefBtn.classList.remove('d-none');
            else setDefBtn.classList.add('d-none');
        } else {
            designerSection.classList.add('d-none');
            setDefBtn.classList.add('d-none');
        }

        renderColumnChips();
        syncControlsFromConfig(modalState.config);
        renderModalPreview();

        // Discover local ERP.PrintAgent printers non-blockingly for on-the-fly printer override
        agentFetch('/printers', { timeoutMs: 2500 }).then(pData => {
            const box = document.getElementById('spPrinterOverrideBox');
            const pSel = document.getElementById('spPrinterOverride');
            if (pData && pData.ok && Array.isArray(pData.printers) && box && pSel) {
                pSel.innerHTML = '<option value="">تلقائي (حسب القالب / الدور)</option>';
                pData.printers.forEach(p => {
                    pSel.add(new Option(p.isDefault ? `${p.name} (الافتراضية)` : p.name, p.name));
                });
                box.classList.remove('d-none');
            }
        }).catch(() => {});

        const modalEl = document.getElementById('erpSmartPrintModal');
        bootstrap.Modal.getOrCreateInstance(modalEl).show();
    }

    /**
     * Upgrades existing window.print() buttons on ALL ERP report pages:
     * - Main button -> 1-click Direct Default Template Print (always useful & instant!)
     * - Split dropdown -> Quick Customize (if canQuickCustomize) & Designer (if canDesign)
     */
    function autoEnhancePrintButtons() {
        if (window.location.pathname.toLowerCase().includes('/printtemplates/')) return;
        const perms = getPerms();
        const rk = detectReportKey();
        const printBtns = document.querySelectorAll('button[onclick*="window.print"]');

        printBtns.forEach(btn => {
            if (btn.dataset.smartPrintEnhanced) return;
            btn.dataset.smartPrintEnhanced = 'true';

            // Replace raw window.print() with direct default-template printing
            btn.removeAttribute('onclick');
            btn.title = 'طباعة مباشرة بالقالب الافتراضي';
            btn.addEventListener('click', (e) => {
                e.preventDefault();
                printDirect(rk);
            });

            // Only show customization dropdown if user has QuickCustomize or Design permission
            if (!perms.canQuickCustomize && !perms.canDesign) return;

            const group = document.createElement('div');
            group.className = 'btn-group d-print-none';
            btn.parentNode.insertBefore(group, btn);
            group.appendChild(btn);

            const toggleBtn = document.createElement('button');
            toggleBtn.type = 'button';
            toggleBtn.className = btn.className + ' dropdown-toggle dropdown-toggle-split';
            toggleBtn.setAttribute('data-bs-toggle', 'dropdown');
            toggleBtn.setAttribute('aria-expanded', 'false');
            toggleBtn.title = 'خيارات وتخصيص الطباعة';
            toggleBtn.innerHTML = '<span class="visually-hidden">خيارات الطباعة</span>';

            const menu = document.createElement('ul');
            menu.className = 'dropdown-menu dropdown-menu-end shadow-sm small';

            let menuHtml = `
                <li>
                    <button type="button" class="dropdown-item" data-sp-action="direct">
                        <i class="fa-solid fa-print text-primary me-2"></i>طباعة مباشرة (القالب الافتراضي)
                    </button>
                </li>`;

            if (perms.canQuickCustomize) {
                menuHtml += `
                <li>
                    <button type="button" class="dropdown-item" data-sp-action="modal">
                        <i class="fa-solid fa-sliders text-info me-2"></i>معاينة واختيار الأعمدة والورق
                    </button>
                </li>`;
            }

            if (perms.canDesign) {
                menuHtml += `
                <li><hr class="dropdown-divider" /></li>
                <li>
                    <button type="button" class="dropdown-item fw-bold text-primary" data-sp-action="designer">
                        <i class="fa-solid fa-pen-ruler me-2"></i>تصميم وتعديل قالب هذا التقرير
                    </button>
                </li>`;
            }

            menuHtml += `
                <li><hr class="dropdown-divider" /></li>
                <li>
                    <button type="button" class="dropdown-item" data-sp-action="printers">
                        <i class="fa-solid fa-plug-circle-bolt text-success me-2"></i>إعدادات طابعات هذا الجهاز (طباعة مباشرة)
                    </button>
                </li>
                <li>
                    <button type="button" class="dropdown-item text-muted" data-sp-action="raw">
                        <i class="fa-solid fa-window-maximize me-2"></i>طباعة المتصفح العادية
                    </button>
                </li>`;

            menu.innerHTML = menuHtml;
            menu.addEventListener('click', (e) => {
                const actionBtn = e.target.closest('[data-sp-action]');
                if (!actionBtn) return;
                const act = actionBtn.dataset.spAction;
                if (act === 'direct') {
                    printDirect(rk);
                } else if (act === 'modal') {
                    openModal(rk);
                } else if (act === 'designer') {
                    const extracted = extractPageReportData();
                    stashDiscoveredColumnsForDesigner(rk, extracted.allHeaders);
                    const docCtx = detectDocumentContext();
                    const dp = new URLSearchParams({ reportKey: rk });
                    if (docCtx.transactionTypeId) dp.set('transactionTypeId', String(docCtx.transactionTypeId));
                    if (docCtx.documentSubType) dp.set('documentSubType', docCtx.documentSubType);
                    window.open(`/PrintTemplates/Designer?${dp.toString()}`, '_blank');
                } else if (act === 'printers') {
                    window.open('/PrintTemplates/WorkstationPrinters', '_blank');
                } else if (act === 'raw') {
                    window.print();
                }
            });

            group.appendChild(toggleBtn);
            group.appendChild(menu);
        });
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', autoEnhancePrintButtons);
    } else {
        autoEnhancePrintButtons();
    }

    window.ErpPrintEngine = {
        buildDocumentHtml,
        renderDocumentHtmlAsync,
        needsServerRender,
        printWithConfig,
        printDirect,
        openModal,
        detectReportKey,
        agent: {
            getWorkstationConfig,
            saveWorkstationConfig,
            resolveTargetPrinter,
            checkHealth: () => agentFetch('/health', { timeoutMs: 4000 }),
            listPrinters: (refresh) => agentFetch(refresh ? '/printers?refresh=1' : '/printers', { timeoutMs: 5000 }),
            testPrint: (printerName, paperSize) => agentFetch('/test-print', {
                method: 'POST',
                timeoutMs: 8000,
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ printerName: printerName || null, paperSize: paperSize || 'A4' })
            })
        }
    };
})(window, document);
