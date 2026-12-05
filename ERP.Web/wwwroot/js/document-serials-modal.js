(function () {
    'use strict';

    let currentSerialRows = [];
    let currentModalSubtitle = '';
    let showItemColInModal = false;
    let serialsModalInstance = null;

    function getFilteredRows() {
        const searchVal = (document.getElementById('serialsModalSearch')?.value || '').trim().toLowerCase();
        if (!searchVal) return currentSerialRows;
        return currentSerialRows.filter(r =>
            (r.serial && r.serial.toLowerCase().includes(searchVal)) ||
            (r.itemCode && r.itemCode.toLowerCase().includes(searchVal)) ||
            (r.itemName && r.itemName.toLowerCase().includes(searchVal))
        );
    }

    function showCopyFeedback() {
        const fb = document.getElementById('serialsCopyFeedback');
        if (!fb) return;
        fb.classList.remove('d-none');
        setTimeout(() => fb.classList.add('d-none'), 1800);
    }

    function renderSerialsTable() {
        const tbody = document.getElementById('serialsModalTableBody');
        const filterInfo = document.getElementById('serialsModalFilterInfo');
        const itemColTh = document.getElementById('serialsModalItemCol');
        const searchVal = (document.getElementById('serialsModalSearch')?.value || '').trim();
        if (!tbody) return;

        if (itemColTh) itemColTh.classList.toggle('d-none', !showItemColInModal);

        const filtered = getFilteredRows();

        if (filterInfo) {
            filterInfo.textContent = searchVal
                ? `عرض ${filtered.length} من أصل ${currentSerialRows.length} سيريال`
                : `إجمالي السيريالات: ${currentSerialRows.length}`;
        }

        if (filtered.length === 0) {
            tbody.innerHTML = `<tr><td colspan="${showItemColInModal ? 4 : 3}" class="text-center text-muted py-4">لا توجد سيريالات مطابقة للبحث</td></tr>`;
            return;
        }

        const escHtml = (s) => String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');
        const frag = document.createDocumentFragment();
        filtered.forEach((r, idx) => {
            const tr = document.createElement('tr');
            const itemCell = showItemColInModal
                ? `<td class="small"><span class="font-monospace text-primary fw-semibold">${escHtml(r.itemCode)}</span> - ${escHtml(r.itemName)}</td>`
                : '';
            const safeSerial = escHtml(r.serial);
            tr.innerHTML = `
                <td class="text-center text-muted small">${idx + 1}</td>
                ${itemCell}
                <td class="font-monospace fw-bold" dir="ltr">${safeSerial}</td>
                <td class="text-center">
                    <button type="button" class="btn btn-sm btn-link text-secondary p-0 btn-copy-one-serial" data-serial="${safeSerial}" title="نسخ السيريال">
                        <i class="fa-regular fa-copy"></i>
                    </button>
                </td>`;
            frag.appendChild(tr);
        });
        tbody.innerHTML = '';
        tbody.appendChild(frag);
    }

    function openModalWithRows(title, rows, showItemCol) {
        currentSerialRows = rows || [];
        currentModalSubtitle = title || 'السيريالات';
        showItemColInModal = !!showItemCol;

        const titleEl = document.getElementById('serialsModalTitle');
        const badgeEl = document.getElementById('serialsModalTotalBadge');
        const searchEl = document.getElementById('serialsModalSearch');
        const fbEl = document.getElementById('serialsCopyFeedback');

        if (titleEl) titleEl.textContent = currentModalSubtitle;
        if (badgeEl) badgeEl.textContent = currentSerialRows.length;
        if (searchEl) searchEl.value = '';
        if (fbEl) fbEl.classList.add('d-none');

        renderSerialsTable();

        const modalEl = document.getElementById('lineSerialsModal');
        if (!modalEl) return;

        if (window.bootstrap && window.bootstrap.Modal) {
            serialsModalInstance = window.bootstrap.Modal.getOrCreateInstance(modalEl);
            serialsModalInstance.show();
        } else if (window.$ && typeof window.$(modalEl).modal === 'function') {
            window.$(modalEl).modal('show');
        } else {
            modalEl.classList.add('show');
            modalEl.style.display = 'block';
            modalEl.removeAttribute('aria-hidden');
        }

        setTimeout(() => searchEl?.focus(), 250);
    }

    function openLine(lineNumber) {
        const list = window._docLinesSerialsData || [];
        const lineData = list.find(x => Number(x.lineNumber) === Number(lineNumber));
        if (!lineData) return;
        const rows = (lineData.serials || []).map(s => ({
            itemCode: lineData.itemCode,
            itemName: lineData.itemName,
            serial: s
        }));
        openModalWithRows(`${lineData.itemCode} - ${lineData.itemName}`, rows, false);
    }

    function openAll() {
        const list = window._docLinesSerialsData || [];
        const docNum = window._docNumberForSerials || '';
        const allRows = [];
        list.forEach(ld => {
            (ld.serials || []).forEach(s => {
                allRows.push({ itemCode: ld.itemCode, itemName: ld.itemName, serial: s });
            });
        });
        openModalWithRows(`جميع سيريالات المستند (${docNum})`, allRows, true);
    }

    function bindControls() {
        document.getElementById('serialsModalSearch')?.addEventListener('input', renderSerialsTable);

        document.getElementById('btnClearSerialSearch')?.addEventListener('click', () => {
            const s = document.getElementById('serialsModalSearch');
            if (s) { s.value = ''; s.focus(); }
            renderSerialsTable();
        });

        document.getElementById('serialsModalTableBody')?.addEventListener('click', (e) => {
            const btn = e.target.closest('.btn-copy-one-serial');
            if (!btn) return;
            const sn = btn.getAttribute('data-serial');
            if (sn && navigator.clipboard) {
                navigator.clipboard.writeText(sn);
                showCopyFeedback();
            }
        });

        document.getElementById('btnCopySerials')?.addEventListener('click', () => {
            const text = getFilteredRows().map(r => r.serial).join('\n');
            if (text && navigator.clipboard) {
                navigator.clipboard.writeText(text);
                showCopyFeedback();
            }
        });

        document.getElementById('btnExportSerialsCsv')?.addEventListener('click', () => {
            const filtered = getFilteredRows();
            const docNum = window._docNumberForSerials || 'Document';
            let csv = '\uFEFF#,كود الصنف,اسم الصنف,رقم السيريال\r\n';
            filtered.forEach((r, idx) => {
                const safeName = (r.itemName || '').replace(/"/g, '""');
                csv += `${idx + 1},"${r.itemCode || ''}","${safeName}","${r.serial}"\r\n`;
            });
            const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
            const url = URL.createObjectURL(blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = `Serials_${docNum}.csv`;
            a.click();
            URL.revokeObjectURL(url);
        });

        document.getElementById('btnPrintSerials')?.addEventListener('click', () => {
            const filtered = getFilteredRows();
            const docNum = window._docNumberForSerials || '';
            const w = window.open('', '_blank', 'width=850,height=700');
            if (!w) return;
            const rowsHtml = filtered.map((r, i) =>
                `<tr><td>${i + 1}</td><td>${r.itemCode || ''}</td><td>${r.itemName || ''}</td><td style="font-family:monospace;direction:ltr;">${r.serial}</td></tr>`
            ).join('');
            w.document.write(
                `<!DOCTYPE html><html dir="rtl" lang="ar"><head><meta charset="utf-8"><title>سيريالات ${docNum}</title>` +
                `<style>body{font-family:Tahoma,Arial,sans-serif;padding:20px;}table{width:100%;border-collapse:collapse;font-size:13px;}th,td{border:1px solid #ccc;padding:5px 8px;text-align:right;}th{background:#f2f2f2;}</style>` +
                `</head><body><h3>قائمة السيريالات - ${docNum}</h3><p>${currentModalSubtitle} (العدد: ${filtered.length})</p>` +
                `<table><thead><tr><th>#</th><th>كود الصنف</th><th>اسم الصنف</th><th>رقم السيريال</th></tr></thead><tbody>${rowsHtml}</tbody></table></body></html>`
            );
            w.document.close();
            w.focus();
            setTimeout(() => w.print(), 250);
        });
    }

    window.ErpSerialsModal = {
        openLine: openLine,
        openAll: openAll
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', bindControls);
    } else {
        bindControls();
    }
})();
