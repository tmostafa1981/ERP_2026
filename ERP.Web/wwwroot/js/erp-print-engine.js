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
                        if (name.startsWith('on') || name === 'srcdoc') {
                            child.removeAttribute(attr.name);
                        } else if ((name === 'href' || name === 'src' || name === 'action')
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
                { key: 'name', label: `اسم ${entityWord}`, visible: cfg.showPartyName !== false, span: '2' },
                { key: 'code', label: `كود ${entityWord}`, visible: cfg.showPartyCode !== false, span: '1' },
                { key: 'phone', label: 'الهاتف', visible: cfg.showPartyPhone !== false, span: '1' },
                { key: 'taxNumber', label: 'الرقم الضريبي', visible: cfg.showPartyTaxNumber !== false, span: '1' },
                { key: 'commercialRegister', label: 'السجل التجاري', visible: !!cfg.showPartyCommercialRegister, span: '1' },
                { key: 'email', label: 'البريد الإلكتروني', visible: !!cfg.showPartyEmail, span: '1' },
                { key: 'salesman', label: 'المندوب', visible: !!cfg.showPartySalesman, span: '1' },
                { key: 'category', label: 'التصنيف', visible: !!cfg.showPartyCategory, span: '1' },
                { key: 'address', label: 'العنوان', visible: cfg.showPartyAddress !== false, span: 'full' },
                { key: 'notes', label: 'ملاحظات', visible: !!cfg.showPartyNotes, span: 'full' }
            ];
            if (Array.isArray(cfg.partyFields) && cfg.partyFields.length > 0) {
                const defMap = Object.fromEntries(defaults.map(d => [d.key, d]));
                return cfg.partyFields.map(f => {
                    const d = defMap[f.key] || { label: f.key, span: '1' };
                    return {
                        key: f.key,
                        label: (f.label && f.label.trim()) ? f.label.trim() : d.label,
                        visible: f.visible !== false,
                        span: f.span || d.span || '1'
                    };
                });
            }
            return defaults;
        }

        const sections = {
            header: () => {
                if (cfg.showHeader === false || cfg.letterheadMode) return '';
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
                const docHeaderItems = [];
                if (cfg.showHeaderDocumentNumber !== false && docInfo.docNumber) docHeaderItems.push(`<span><strong>رقم المستند:</strong> ${escapeHtml(docInfo.docNumber)}</span>`);
                if (cfg.showHeaderDocumentDate !== false && docInfo.docDate) docHeaderItems.push(`<span><strong>التاريخ:</strong> ${escapeHtml(docInfo.docDate)}</span>`);
                if (cfg.showHeaderTransactionType !== false && docInfo.transactionType) docHeaderItems.push(`<span><strong>نوع الحركة:</strong> ${escapeHtml(docInfo.transactionType)}</span>`);
                if (cfg.showHeaderPaymentType !== false && docInfo.paymentType) docHeaderItems.push(`<span><strong>طريقة الدفع:</strong> ${escapeHtml(docInfo.paymentType)}</span>`);
                if (cfg.showHeaderCurrency === true && docInfo.currency) docHeaderItems.push(`<span><strong>العملة:</strong> ${escapeHtml(docInfo.currency)}</span>`);
                if (cfg.showHeaderReferenceNumber === true && docInfo.referenceNumber) docHeaderItems.push(`<span><strong>المرجع:</strong> ${escapeHtml(docInfo.referenceNumber)}</span>`);

                const posClass = cfg.logoPosition === 'center' ? 'logo-center' : (cfg.logoPosition === 'left' ? 'logo-left' : '');
                return `
                    <div class="erp-print-header ${posClass}" style="border-bottom:2px solid ${primary};">
                        <div style="display:flex;align-items:center;gap:12px;">
                            ${logoHtml}
                            <div>
                                ${cfg.showCompanyName !== false ? `<div style="font-size:1.35em;font-weight:800;color:${primary};">${escapeHtml(companyName)}</div>` : ''}
                                ${cfg.customHeaderSubtitle ? `<div style="font-size:0.95em;font-weight:600;color:${accent};">${escapeHtml(cfg.customHeaderSubtitle)}</div>` : ''}
                                ${details.length ? `<div style="font-size:0.82em;color:#64748b;">${details.join(' | ')}</div>` : ''}
                            </div>
                        </div>
                        <div style="text-align:${cfg.logoPosition === 'center' ? 'center' : 'left'};">
                            <div style="font-size:1.25em;font-weight:800;color:${accent};">${escapeHtml(reportTitle)}</div>
                            ${docHeaderItems.length ? `<div class="erp-print-header-docinfo">${docHeaderItems.join('')}</div>` : ''}
                            ${(!docHeaderItems.length && cfg.showPrintDate !== false) ? `<div style="font-size:0.8em;color:#64748b;">${escapeHtml(nowStr)}</div>` : ''}
                        </div>
                    </div>`;
            },

            party: () => {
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
                        spanCls: f.span === 'full' ? 'span-full' : (f.span === '2' ? 'span-2' : 'span-1')
                    }));

                if (!fields.length) return '';

                const colsMode = cfg.partyLayoutColumns || '3';
                const gridCls = colsMode === '1' ? 'cols-1'
                    : (colsMode === '2' ? 'cols-2'
                        : (colsMode === 'inline' ? 'cols-inline' : 'cols-3'));

                const placement = cfg.partyBoxPlacement || 'full';
                const alignCls = placement === 'right' ? 'align-right' : (placement === 'left' ? 'align-left' : '');

                const partyCardHtml = `
                    <div class="erp-print-party-box ${alignCls}" style="border-right:3px solid ${primary};">
                        <div class="erp-print-party-title" style="color:${primary};">${escapeHtml(boxTitle)}</div>
                        <div class="erp-print-party-grid ${gridCls}">
                            ${fields.map(f => `<div class="erp-print-party-item ${f.spanCls}"><span class="erp-print-party-label">${escapeHtml(f.label)}:</span> <span class="erp-print-party-val">${escapeHtml(f.value)}</span></div>`).join('')}
                        </div>
                    </div>`;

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
                if (data.customBodyHtml) {
                    return `<div class="erp-print-custom-body">${sanitizeHtmlFragment(data.customBodyHtml)}</div>`;
                }
                const headers = data.headers || [];
                const rows = data.rows || [];
                if (!headers.length && !rows.length) return '';

                const borderCls = cfg.tableBorderStyle === 'none' ? '' : (cfg.tableBorderStyle === 'horizontal' ? 'border-horizontal' : 'border-full');
                const stripedCls = cfg.stripedRows !== false ? 'striped' : '';
                const theadStyle = cfg.repeatTableHeader !== false ? 'display:table-header-group;' : '';

                const thHtml = headers.map(h =>
                    `<th style="background:${headerBg};color:${accent};font-weight:700;text-align:right;">${escapeHtml(h)}</th>`
                ).join('');

                const trHtml = rows.map(r =>
                    `<tr style="page-break-inside:avoid;">${r.map(cell => `<td>${sanitizeHtmlFragment(cell)}</td>`).join('')}</tr>`
                ).join('');

                const tfootHtml = data.tfootHtml ? `<tfoot>${sanitizeHtmlFragment(data.tfootHtml)}</tfoot>` : '';

                return `
                    <table class="erp-print-table ${borderCls} ${stripedCls}">
                        <thead style="${theadStyle}"><tr>${thHtml}</tr></thead>
                        <tbody>${trHtml}</tbody>
                        ${tfootHtml}
                    </table>`;
            },

            summary: () => {
                if (!data.summaryHtml) return '';
                return `<div class="erp-print-summary" style="background:${headerBg};border:1px solid ${primary}33;">${sanitizeHtmlFragment(data.summaryHtml)}</div>`;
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
                return `
                    <div class="erp-print-footer">
                        <div>${escapeHtml(cfg.footerText || '')}</div>
                        <div class="erp-print-footer-audit">${auditParts.join(' | ')}</div>
                    </div>`;
            }
        };

        const watermarkHtml = (cfg.showWatermark && cfg.watermarkText)
            ? `<div class="erp-print-watermark">${escapeHtml(cfg.watermarkText)}</div>`
            : '';

        const bodyHtml = order.map(k => (sections[k] ? sections[k]() : '')).join('');

        return `
            <div class="erp-print-paper" style="${widthStyle}${paddingStyle}font-family:'${fontFamily}',Tahoma,Arial,sans-serif;font-size:${fontSize}px;color:${accent};">
                ${watermarkHtml}
                <div class="erp-print-content">${bodyHtml}</div>
            </div>`;
    }

    function printWithConfig(cfg, ctx, data) {
        const paper = getPaperSizeMm(cfg);
        const mTop = cfg.letterheadMode ? (cfg.letterheadTopMm ?? 35) : (cfg.marginTopMm ?? 12);
        const mBottom = cfg.letterheadMode ? (cfg.letterheadBottomMm ?? 20) : (cfg.marginBottomMm ?? 12);
        const mRight = cfg.marginRightMm ?? 12;
        const mLeft = cfg.marginLeftMm ?? 12;

        const docHtml = buildDocumentHtml(cfg, ctx, data, false);

        const iframe = document.createElement('iframe');
        iframe.style.position = 'fixed';
        iframe.style.right = '0';
        iframe.style.bottom = '0';
        iframe.style.width = '0';
        iframe.style.height = '0';
        iframe.style.border = '0';
        document.body.appendChild(iframe);

        const idoc = iframe.contentWindow.document;
        idoc.open();
        idoc.write(`<!DOCTYPE html>
<html lang="ar" dir="rtl">
<head>
    <meta charset="utf-8" />
    <title>${escapeHtml(cfg.customReportTitle || data.title || 'طباعة')}</title>
    <link href="https://fonts.googleapis.com/css2?family=Cairo:wght@400;600;700;800&display=swap" rel="stylesheet" />
    <link href="/css/erp-print-engine.css" rel="stylesheet" />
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

        iframe.onload = function () {
            setTimeout(() => {
                iframe.contentWindow.focus();
                iframe.contentWindow.print();
                setTimeout(() => iframe.remove(), 1500);
            }, 300);
        };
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
                docNotes: (metaContainer.dataset.printDocNotes || '').trim()
            };
        }

        return { title, party, docInfo, metaItems, allHeaders, allRows, tfootHtml, summaryHtml };
    }

    function normHeader(s) {
        return String(s ?? '').replace(/\s+/g, ' ').trim();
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

        const normHeaders = extracted.allHeaders.map(normHeader);
        const orderedEntries = [];
        const usedIndices = new Set();

        savedCols.forEach(sc => {
            const sk = normHeader(sc.key);
            const sl = normHeader(sc.label);
            const idx = normHeaders.findIndex(h => h === sk || h === sl);
            if (idx >= 0 && !usedIndices.has(idx)) {
                usedIndices.add(idx);
                if (sc.visible !== false) {
                    orderedEntries.push({ idx, label: sc.label || extracted.allHeaders[idx] });
                }
            }
        });

        // Include any report columns not present in savedCols
        extracted.allHeaders.forEach((h, idx) => {
            if (!usedIndices.has(idx)) {
                orderedEntries.push({ idx, label: h });
            }
        });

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
            const res = await fetch(buildResolveUrl(rk));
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
        const cfg = resolved?.effectiveConfig || {};
        const data = applySavedColumnsToExtracted(extracted, cfg);
        logPrintAudit(rk, resolved?.activeTemplateId || null, false);
        printWithConfig(cfg, resolved || {}, data);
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
                        <div class="mb-2">
                            <label class="form-label small fw-bold mb-0">حجم الخط (<span id="spFontVal">12</span>px)</label>
                            <input type="range" id="spFontSize" class="form-range" min="9" max="16" />
                        </div>
                        <div class="form-check form-switch mb-1">
                            <input class="form-check-input" type="checkbox" id="spLetterhead" />
                            <label class="form-check-label small" for="spLetterhead">ورق مطبوع مسبقاً (Letterhead)</label>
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
        ['spPaperSize', 'spOrientation', 'spFontSize', 'spLetterhead', 'spSignatures'].forEach(id => {
            document.getElementById(id).addEventListener('input', renderModalPreview);
            document.getElementById(id).addEventListener('change', renderModalPreview);
        });
        document.getElementById('spColsAll').addEventListener('click', () => setAllColumnChips(true));
        document.getElementById('spColsNone').addEventListener('click', () => setAllColumnChips(false));
        document.getElementById('spBtnPrintNow').addEventListener('click', () => {
            if (!modalState) return;
            const selId = parseInt(document.getElementById('spTemplateSelect').value || '0', 10) || null;
            const { cfg, ctx, filteredData } = buildModalRuntimeData();
            logPrintAudit(modalState.reportKey, selId, false);
            printWithConfig(cfg, ctx, filteredData);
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

        const normHeaders = headers.map(normHeader);
        const indices = [];
        const used = new Set();

        savedCols.forEach(sc => {
            const sk = normHeader(sc.key);
            const sl = normHeader(sc.label);
            const idx = normHeaders.findIndex(h => h === sk || h === sl);
            if (idx >= 0 && !used.has(idx)) {
                used.add(idx);
                if (sc.visible !== false) indices.push(idx);
            }
        });

        headers.forEach((_, idx) => {
            if (!used.has(idx)) indices.push(idx);
        });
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
        document.getElementById('spLetterhead').checked = !!cfg.letterheadMode;
        document.getElementById('spSignatures').checked = cfg.showSignatures !== false;
    }

    function buildModalRuntimeData() {
        const cfg = Object.assign({}, modalState.config, {
            paperSize: document.getElementById('spPaperSize').value,
            orientation: document.getElementById('spOrientation').value,
            fontSizePx: parseInt(document.getElementById('spFontSize').value || '12', 10),
            letterheadMode: document.getElementById('spLetterhead').checked,
            showSignatures: document.getElementById('spSignatures').checked
        });
        document.getElementById('spFontVal').textContent = cfg.fontSizePx;

        const raw = modalState.extracted;
        const idxs = modalState.selectedColIndices;
        const headers = idxs.map(i => raw.allHeaders[i]);
        const rows = raw.allRows.map(r => idxs.map(i => r[i] ?? ''));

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

    function renderModalPreview() {
        if (!modalState) return;
        const { cfg, ctx, filteredData } = buildModalRuntimeData();
        document.getElementById('spPreviewHost').innerHTML = buildDocumentHtml(cfg, ctx, filteredData, true);
    }

    async function openModal(reportKey, options) {
        ensureModalDom();
        const rk = reportKey || detectReportKey();
        let extracted = extractPageReportData(options?.tableSelector);

        let resolved = null;
        try {
            const res = await fetch(buildResolveUrl(rk));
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
                } else if (act === 'raw') {
                    window.print();
                }
            });

            group.appendChild(toggleBtn);
            group.appendChild(menu);
        });
    }

    document.addEventListener('DOMContentLoaded', autoEnhancePrintButtons);

    window.ErpPrintEngine = {
        buildDocumentHtml,
        printWithConfig,
        printDirect,
        openModal,
        detectReportKey
    };
})(window, document);
