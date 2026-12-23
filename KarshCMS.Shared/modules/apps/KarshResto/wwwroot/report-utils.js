window.restoReports = window.restoReports || {
    printSection: function (sectionId, title) {
        const section = document.getElementById(sectionId);
        if (!section) {
            return;
        }

        const printableSection = section.cloneNode(true);
        const originalControls = section.querySelectorAll('input, select, textarea');
        const clonedControls = printableSection.querySelectorAll('input, select, textarea');

        for (let i = 0; i < clonedControls.length; i++) {
            const source = originalControls[i];
            const clone = clonedControls[i];
            if (!source || !clone) {
                continue;
            }

            if (clone.tagName === 'SELECT') {
                const sourceSelect = source;
                const cloneSelect = clone;
                cloneSelect.selectedIndex = sourceSelect.selectedIndex;
            } else if (clone.tagName === 'TEXTAREA') {
                clone.value = source.value;
            } else if (clone.tagName === 'INPUT') {
                clone.value = source.value;
                clone.checked = source.checked;
            }
        }

        printableSection.querySelectorAll('button').forEach(button => button.remove());

        printableSection.querySelectorAll('input, select, textarea').forEach(control => {
            let value = '';
            const tag = control.tagName.toLowerCase();

            if (tag === 'select') {
                const selectedOptions = Array.from(control.selectedOptions || [])
                    .map(option => option.textContent?.trim())
                    .filter(Boolean);
                value = selectedOptions.join(', ');
            } else if (tag === 'textarea') {
                value = (control.value || '').trim();
            } else {
                const inputType = (control.getAttribute('type') || 'text').toLowerCase();

                if (inputType === 'hidden') {
                    control.remove();
                    return;
                }

                if (inputType === 'checkbox') {
                    value = control.checked ? 'Yes' : 'No';
                } else if (inputType === 'radio') {
                    if (!control.checked) {
                        control.remove();
                        return;
                    }
                    value = (control.value || '').trim();
                } else {
                    value = (control.value || '').trim();
                }
            }

            const valueSpan = document.createElement('span');
            valueSpan.className = 'print-field-value';
            valueSpan.textContent = value || '-';
            control.replaceWith(valueSpan);
        });

        const printWindow = window.open('', '_blank', 'width=960,height=720');
        if (!printWindow) {
            return;
        }

        const docTitle = title || document.title || 'Report';
        const styles = Array.from(document.querySelectorAll('link[rel="stylesheet"], style'))
            .map(node => node.outerHTML)
            .join('\n');

        printWindow.document.open();
        printWindow.document.write(`<!DOCTYPE html>
<html>
<head>
<meta charset="utf-8" />
<title>${docTitle}</title>
${styles}
<style>
body { margin: 20px; background: #fff; }
.print-header { margin-bottom: 16px; }
.print-header h1 { margin: 0 0 6px; font-size: 22px; }
.print-header p { margin: 0; color: #475569; }
.print-field-value {
    display: inline-block;
    min-width: 60px;
    padding: 2px 0;
    color: #0f172a;
    font-weight: 600;
}
</style>
</head>
<body>
<div class="print-header">
<h4>${docTitle}</h4>
<p>Printed on ${new Date().toLocaleString()}</p>
</div>
${printableSection.outerHTML}
</body>
</html>`);
        printWindow.document.close();

        setTimeout(() => {
            printWindow.focus();
            printWindow.print();
            printWindow.close();
        }, 300);
    },

    printSectionResponsive: function (sectionId, title) {
        const section = document.getElementById(sectionId);
        if (!section) {
            return;
        }

        const isMobile = window.matchMedia && window.matchMedia('(max-width: 767px)').matches;
        if (isMobile) {
            const originalTitle = document.title;
            document.title = title || originalTitle;
            window.print();
            setTimeout(() => {
                document.title = originalTitle;
            }, 200);
            return;
        }

        window.restoReports.printSection(sectionId, title);
    },

    exportTableToExcel: function (tableId, fileName, sheetTitle) {
        const table = document.getElementById(tableId);
        if (!table) {
            return;
        }

        const safeTitle = sheetTitle || 'Report';
        const html = `<!DOCTYPE html>
<html xmlns:o="urn:schemas-microsoft-com:office:office"
      xmlns:x="urn:schemas-microsoft-com:office:excel"
      xmlns="http://www.w3.org/TR/REC-html40">
<head>
<meta charset="utf-8" />
<!--[if gte mso 9]><xml><x:ExcelWorkbook><x:ExcelWorksheets><x:ExcelWorksheet><x:Name>${safeTitle}</x:Name><x:WorksheetOptions><x:DisplayGridlines/></x:WorksheetOptions></x:ExcelWorksheet></x:ExcelWorksheets></x:ExcelWorkbook></xml><![endif]-->
</head>
<body>
<table border="1">${table.innerHTML}</table>
</body>
</html>`;

        const blob = new Blob([html], { type: 'application/vnd.ms-excel;charset=utf-8;' });
        const link = document.createElement('a');
        const name = (fileName || 'report') + '.xls';
        const url = URL.createObjectURL(blob);

        link.href = url;
        link.download = name;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);

        setTimeout(() => URL.revokeObjectURL(url), 0);
    },

    exportTableResponsive: function (tableId, fileName, sheetTitle) {
        const table = document.getElementById(tableId);
        if (!table) {
            return;
        }

        const isMobile = window.matchMedia && window.matchMedia('(max-width: 767px)').matches;
        if (!isMobile) {
            window.restoReports.exportTableToExcel(tableId, fileName, sheetTitle);
            return;
        }

        const rows = Array.from(table.querySelectorAll('tr'));
        const csv = rows
            .map(row => Array.from(row.querySelectorAll('th,td'))
                .map(cell => `"${(cell.textContent || '').replace(/"/g, '""').trim()}"`)
                .join(','))
            .join('\n');

        const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
        const link = document.createElement('a');
        const name = (fileName || 'report') + '.csv';
        const url = URL.createObjectURL(blob);

        link.href = url;
        link.download = name;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);

        setTimeout(() => URL.revokeObjectURL(url), 0);
    },

    printThermalReceipt: function (orderJson, templateJson) {
        const order = typeof orderJson === 'string' ? JSON.parse(orderJson) : orderJson;
        const tpl = typeof templateJson === 'string' ? JSON.parse(templateJson) : templateJson;

        const pw = (tpl.paperWidthMm || 80);
        const widthPx = pw <= 58 ? 220 : 302;
        const fs = (tpl.fontSizePx || 12);

        const esc = (s) => (s || '').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;');
        const money = (v) => '₹' + Number(v || 0).toFixed(2);
        const dashes = (n) => '─'.repeat(n);

        let logoHtml = '';
        if (tpl.showLogo && tpl.logoDataUrl) {
            logoHtml = `<div style="text-align:center;margin-bottom:6px;"><img src="${tpl.logoDataUrl}" style="max-width:${Math.floor(widthPx * 0.5)}px;max-height:60px;" /></div>`;
        }

        let headerHtml = '';
        if (tpl.headerText) {
            headerHtml = `<div style="text-align:center;font-weight:700;font-size:${fs + 4}px;margin-bottom:2px;">${esc(tpl.headerText)}</div>`;
        }
        if (tpl.addressText) {
            headerHtml += `<div style="text-align:center;font-size:${fs - 1}px;">${esc(tpl.addressText)}</div>`;
        }
        if (tpl.phoneText) {
            headerHtml += `<div style="text-align:center;font-size:${fs - 1}px;">Tel: ${esc(tpl.phoneText)}</div>`;
        }
        if (tpl.gstinNumber) {
            headerHtml += `<div style="text-align:center;font-size:${fs - 1}px;">GSTIN: ${esc(tpl.gstinNumber)}</div>`;
        }

        let itemsHtml = '';
        const items = order.items || [];
        for (const item of items) {
            const name = esc(item.productName || item.ProductName || '');
            const qty = item.quantity || item.Quantity || 0;
            const total = item.lineTotal || item.LineTotal || 0;
            itemsHtml += `<tr><td style="text-align:left;padding:1px 0;">${name}</td><td style="text-align:center;padding:1px 4px;">${qty}</td><td style="text-align:right;padding:1px 0;">${money(total)}</td></tr>`;
            if ((item.parcelQuantity || item.ParcelQuantity || 0) > 0) {
                const pName = item.parcelOptionName || item.ParcelOptionName || 'Parcel';
                const pQty = item.parcelQuantity || item.ParcelQuantity || 0;
                const pAmt = item.parcelUnitAmount || item.ParcelUnitAmount || 0;
                itemsHtml += `<tr><td colspan="3" style="text-align:left;padding:0 0 0 8px;font-size:${fs - 2}px;color:#666;">  + ${esc(pName)} x${pQty} @ ${money(pAmt)}</td></tr>`;
            }
        }

        const subTotal = order.subTotal ?? order.SubTotal ?? 0;
        const discountAmount = order.discountAmount ?? order.DiscountAmount ?? 0;
        const parcelAmount = order.parcelAmount ?? order.ParcelAmount ?? 0;
        const taxAmount = order.taxAmount ?? order.TaxAmount ?? 0;
        const serviceChargeAmount = order.serviceChargeAmount ?? order.ServiceChargeAmount ?? 0;
        const totalAmount = order.totalAmount ?? order.TotalAmount ?? 0;
        const orderNumber = order.orderNumber || order.OrderNumber || '';
        const tableName = order.tableName || order.TableName || '';
        const serverName = order.serverName || order.ServerName || '';
        const paymentMethod = order.paymentMethod || order.PaymentMethod || '';
        const createdAt = order.createdAt || order.CreatedAt || '';

        let orderType = 'Dine-in';
        if ((tableName || '').toLowerCase() === 'parcel counter') orderType = 'Parcel';
        else if ((tableName || '').toLowerCase() === 'online delivery') orderType = 'Online Delivery';

        let totalsHtml = `<tr><td style="text-align:left;">Subtotal</td><td></td><td style="text-align:right;">${money(subTotal)}</td></tr>`;
        if (discountAmount > 0) {
            totalsHtml += `<tr><td style="text-align:left;">Discount</td><td></td><td style="text-align:right;">-${money(discountAmount)}</td></tr>`;
        }
        if (parcelAmount > 0) {
            totalsHtml += `<tr><td style="text-align:left;">Parcel Fee</td><td></td><td style="text-align:right;">${money(parcelAmount)}</td></tr>`;
        }
        if (tpl.showTaxBreakup && taxAmount > 0) {
            totalsHtml += `<tr><td style="text-align:left;">Tax</td><td></td><td style="text-align:right;">${money(taxAmount)}</td></tr>`;
        }
        if (tpl.showServiceCharge && serviceChargeAmount > 0) {
            totalsHtml += `<tr><td style="text-align:left;">Service Charge</td><td></td><td style="text-align:right;">${money(serviceChargeAmount)}</td></tr>`;
        }

        const dateStr = createdAt ? new Date(createdAt).toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' }) : new Date().toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' });

        const receiptInnerHtml = `
<style id="thermal-print-styles">
  @media print {
    body > *:not(#thermal-print-container) {
      display: none !important;
    }
    #thermal-print-container {
      display: block !important;
      width: ${widthPx}px !important;
      max-width: ${widthPx}px !important;
      font-family: 'Courier New', Courier, monospace !important;
      font-size: ${fs}px !important;
      color: #000 !important;
      background: #fff !important;
      padding: 0 !important;
      margin: 0 !important;
      -webkit-print-color-adjust: exact;
      print-color-adjust: exact;
    }
    @page { size: ${pw}mm auto; margin: 2mm; }
  }
  @media screen {
    #thermal-print-container {
      display: none !important;
    }
  }
  .receipt-wrap {
    width: 100%;
    font-family: 'Courier New', Courier, monospace;
    font-size: ${fs}px;
    color: #000;
  }
  .receipt-wrap .divider { border-top: 1px dashed #000; margin: 5px 0; }
  .receipt-wrap .divider-double { border-top: 2px solid #000; margin: 5px 0; }
  .receipt-wrap table { width: 100%; border-collapse: collapse; }
  .receipt-wrap td { vertical-align: top; font-size: ${fs}px; }
  .receipt-wrap .grand-total td { font-weight: 700; font-size: ${fs + 2}px; padding-top: 4px; }
  .receipt-wrap .meta-row { display: flex; justify-content: space-between; font-size: ${fs - 1}px; padding: 1px 0; }
  .receipt-wrap .meta-row span:last-child { text-align: right; }
  .receipt-wrap .footer { text-align: center; font-size: ${fs - 1}px; margin-top: 6px; }
</style>
<div class="receipt-wrap">
${logoHtml}
${headerHtml}
<div class="divider-double"></div>
<div class="meta-row"><span>Bill No:</span><span><strong>${esc(orderNumber)}</strong></span></div>
<div class="meta-row"><span>Date:</span><span>${dateStr}</span></div>
<div class="meta-row"><span>Table:</span><span>${esc(tableName)}</span></div>
<div class="meta-row"><span>Type:</span><span>${esc(orderType)}</span></div>
${serverName ? `<div class="meta-row"><span>Server:</span><span>${esc(serverName)}</span></div>` : ''}
${paymentMethod ? `<div class="meta-row"><span>Payment:</span><span>${esc(paymentMethod)}</span></div>` : ''}
<div class="divider"></div>
<table>
<tr style="font-weight:700;border-bottom:1px solid #000;">
  <td style="text-align:left;">Item</td>
  <td style="text-align:center;">Qty</td>
  <td style="text-align:right;">Amt</td>
</tr>
${itemsHtml}
</table>
<div class="divider"></div>
<table>
${totalsHtml}
</table>
<div class="divider-double"></div>
<table>
<tr class="grand-total">
  <td style="text-align:left;">TOTAL</td>
  <td></td>
  <td style="text-align:right;">${money(totalAmount)}</td>
</tr>
</table>
<div class="divider-double"></div>
${tpl.footerText ? `<div class="footer">${esc(tpl.footerText)}</div>` : ''}
<div class="footer" style="margin-top:4px;font-size:${fs - 2}px;color:#888;">Printed: ${new Date().toLocaleString('en-IN', { dateStyle: 'medium', timeStyle: 'short' })}</div>
</div>`;

        let printDiv = document.getElementById('thermal-print-container');
        if (!printDiv) {
            printDiv = document.createElement('div');
            printDiv.id = 'thermal-print-container';
            document.body.appendChild(printDiv);
        }
        printDiv.innerHTML = receiptInnerHtml;

        if (typeof DotNet !== 'undefined' && DotNet.invokeMethodAsync) {
            DotNet.invokeMethodAsync('KarshResto.Shared', 'PrintNativeHtml', receiptInnerHtml, orderNumber)
                .then(() => {
                    // Handled by native
                })
                .catch(e => {
                    console.warn("DotNet native print call failed, falling back to browser print:", e);
                    setTimeout(() => {
                        window.print();
                    }, 150);
                });
            return;
        }

        setTimeout(() => {
            window.print();
        }, 150);
    }
};

const optionalScriptPromises = new Map();
const tesseractUrl = 'https://cdn.jsdelivr.net/npm/tesseract.js@5/dist/tesseract.min.js';
const sheetJsUrl = 'https://cdn.sheetjs.com/xlsx-0.20.3/package/dist/xlsx.full.min.js';
const pdfJsUrl = 'https://cdnjs.cloudflare.com/ajax/libs/pdf.js/4.8.69/pdf.min.mjs';
let pdfJsModulePromise;

function loadOptionalScript(url, isLoaded) {
    if (isLoaded()) {
        return Promise.resolve();
    }

    let loadPromise = optionalScriptPromises.get(url);
    if (!loadPromise) {
        loadPromise = new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = url;
            script.async = true;
            script.onload = () => isLoaded()
                ? resolve()
                : reject(new Error('The requested helper library did not initialize.'));
            script.onerror = () => reject(new Error('Could not load a helper library. Check your internet connection and try again.'));
            document.head.appendChild(script);
        }).catch(error => {
            optionalScriptPromises.delete(url);
            throw error;
        });
        optionalScriptPromises.set(url, loadPromise);
    }

    return loadPromise;
}

async function loadPdfJs() {
    if (window.pdfjsLib && window.pdfjsLib.getDocument) {
        return;
    }

    if (!pdfJsModulePromise) {
        pdfJsModulePromise = import(pdfJsUrl)
            .then(module => {
                window.pdfjsLib = module;
            })
            .catch(error => {
                pdfJsModulePromise = null;
                throw new Error(`Could not load the PDF parser: ${error.message}`);
            });
    }

    await pdfJsModulePromise;
}

window.restoApp = window.restoApp || {
    getSavedTheme: function () {
        try {
            const saved = localStorage.getItem('resto-theme');
            if (saved === 'light' || saved === 'dark') {
                return saved;
            }
        } catch {
        }

        const prefersDark = window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches;
        return prefersDark ? 'dark' : 'light';
    },

    setTheme: function (theme, persist) {
        const normalized = theme === 'dark' ? 'dark' : 'light';
        const root = document.documentElement;
        root.setAttribute('data-theme', normalized);
        root.style.colorScheme = normalized;

        if (persist) {
            try {
                localStorage.setItem('resto-theme', normalized);
            } catch {
            }
        }

        return normalized;
    },

    initializeTheme: function (useSavedTheme) {
        const theme = useSavedTheme ? window.restoApp.getSavedTheme() : 'light';
        const applied = window.restoApp.setTheme(theme, false);
        return applied === 'dark';
    },

    toggleTheme: function () {
        const current = document.documentElement.getAttribute('data-theme') || window.restoApp.getSavedTheme();
        const next = current === 'dark' ? 'light' : 'dark';
        const applied = window.restoApp.setTheme(next, true);
        return applied === 'dark';
    },

    isSmallScreen: function () {
        return window.matchMedia && window.matchMedia('(max-width: 980px)').matches;
    },


    playNotificationSound: function () {
        try {
            const AudioContext = window.AudioContext || window.webkitAudioContext;
            if (!AudioContext) return;
            const audioCtx = new AudioContext();
            
            const playTone = (freq, startTime, duration) => {
                const osc = audioCtx.createOscillator();
                const gain = audioCtx.createGain();
                
                osc.type = 'sine';
                osc.frequency.setValueAtTime(freq, startTime);
                
                gain.gain.setValueAtTime(0.15, startTime);
                gain.gain.exponentialRampToValueAtTime(0.001, startTime + duration);
                
                osc.connect(gain);
                gain.connect(audioCtx.destination);
                
                osc.start(startTime);
                osc.stop(startTime + duration);
            };
            
            // Nice C5-E5 double chime
            playTone(523.25, audioCtx.currentTime, 0.15);
            playTone(659.25, audioCtx.currentTime + 0.12, 0.25);
        } catch (e) {
            console.error("Chime play error:", e);
        }
    },

    openFilePickerById: function (elementId) {
        const input = document.getElementById(elementId);
        if (!input) {
            throw new Error('File picker element not found: ' + elementId);
        }

        const previousDisplay = input.style.display;
        const previousVisibility = input.style.visibility;
        const previousPosition = input.style.position;
        const previousPointerEvents = input.style.pointerEvents;

        input.style.display = 'block';
        input.style.visibility = 'hidden';
        input.style.position = 'fixed';
        input.style.pointerEvents = 'none';
        input.value = '';
        input.click();

        window.setTimeout(() => {
            input.style.display = previousDisplay;
            input.style.visibility = previousVisibility;
            input.style.position = previousPosition;
            input.style.pointerEvents = previousPointerEvents;
        }, 0);
    },

    scanProductsFromDocument: async function (dataUrl, contentType, fileName) {
        if (!dataUrl) {
            return { products: [], error: 'Empty file data.' };
        }

        const lowered = (contentType || '').toLowerCase();
        const isPdf = lowered.includes('pdf') || (fileName || '').toLowerCase().endsWith('.pdf');

        try {
            if (!isPdf) {
                const extractedText = await window.restoApp.__extractTextFromImageDataUrl(dataUrl);
                const products = window.restoApp.__parseScannedProductsWithAi(extractedText, dataUrl);
                return { products: products, error: '' };
            }

            const pages = await window.restoApp.__extractPagesFromPdfDataUrl(dataUrl);
            const parsed = [];
            for (const page of pages) {
                let pageText = page.text || '';
                if (pageText.trim().length < 20 && page.imageDataUrl) {
                    try {
                        pageText = await window.restoApp.__extractTextFromImageDataUrl(page.imageDataUrl);
                    } catch {
                    }
                }

                const pageProducts = window.restoApp.__parseScannedProductsWithAi(pageText, page.imageDataUrl || '');
                for (const item of pageProducts) {
                    parsed.push(item);
                }
            }

            return { products: window.restoApp.__mergeScannedProducts(parsed), error: '' };
        } catch (error) {
            return {
                products: [],
                error: (error && error.message) ? error.message : 'Unable to parse selected document.'
            };
        }
    },

    __extractTextFromImageDataUrl: async function (dataUrl) {
        await loadOptionalScript(tesseractUrl, () => window.Tesseract && window.Tesseract.recognize);
        if (!window.Tesseract || !window.Tesseract.recognize) {
            throw new Error('OCR library is not loaded.');
        }

        const result = await window.Tesseract.recognize(dataUrl, 'eng');
        return (result && result.data && result.data.text) ? result.data.text : '';
    },

    __extractPagesFromPdfDataUrl: async function (dataUrl) {
        await loadPdfJs();
        if (!window.pdfjsLib || !window.pdfjsLib.getDocument) {
            throw new Error('PDF parser library is not loaded.');
        }

        if (window.pdfjsLib.GlobalWorkerOptions) {
            window.pdfjsLib.GlobalWorkerOptions.workerSrc = 'https://cdnjs.cloudflare.com/ajax/libs/pdf.js/4.8.69/pdf.worker.min.mjs';
        }

        const base64 = dataUrl.split(',')[1] || '';
        const raw = atob(base64);
        const bytes = new Uint8Array(raw.length);
        for (let i = 0; i < raw.length; i++) {
            bytes[i] = raw.charCodeAt(i);
        }

        const loadingTask = window.pdfjsLib.getDocument({ data: bytes });
        const pdf = await loadingTask.promise;
        const pages = [];

        for (let pageNo = 1; pageNo <= pdf.numPages; pageNo++) {
            const page = await pdf.getPage(pageNo);
            const content = await page.getTextContent();
            const pageText = (content.items || []).map(i => i.str || '').join(' ');

            const viewport = page.getViewport({ scale: 1.4 });
            const canvas = document.createElement('canvas');
            const context = canvas.getContext('2d');
            canvas.width = Math.max(1, Math.floor(viewport.width));
            canvas.height = Math.max(1, Math.floor(viewport.height));

            if (context) {
                await page.render({ canvasContext: context, viewport: viewport }).promise;
            }

            pages.push({
                text: pageText,
                imageDataUrl: canvas.toDataURL('image/jpeg', 0.82)
            });
        }

        return pages;
    },

    __parseScannedProductsWithAi: function (text, imageDataUrl) {
        const normalizedText = window.restoApp.__normalizeScannedText(text || '');
        const lines = normalizedText
            .split(/\r?\n/)
            .map(l => l.replace(/\s+/g, ' ').trim())
            .filter(Boolean)
            .filter(line => line.length > 1);

        const products = [];
        let currentCategory = 'Scanned Menu';

        const categoryHeaderRegex = /^(category|section|menu|menu\s*category|group|type)\s*[:\-]\s*(.+)$/i;
        const priceOnlyRegex = /^(?:₹|rs\.?|inr)?\s*(\d{1,5}(?:\.\d{1,2})?)$/i;
        const priceRegexes = [
            /^(.+?)\s*[.·\-]{2,}\s*(?:₹|rs\.?|inr)?\s*(\d{1,5}(?:\.\d{1,2})?)$/i,
            /^(.+?)\s*[-–:]\s*(?:₹|rs\.?|inr)?\s*(\d{1,5}(?:\.\d{1,2})?)$/i,
            /^(.+?)\s+(?:₹|rs\.?|inr)\s*(\d{1,5}(?:\.\d{1,2})?)$/i,
            /^([a-z][a-z0-9 '&()/.+,\-]{1,90})\s+(\d{1,5}(?:\.\d{1,2})?)$/i,
            /^(.+?)\s+\(?\d{1,4}\s?(?:ml|gm|g|kg|pcs|pc|plate)?\)?\s+(?:₹|rs\.?|inr)?\s*(\d{1,5}(?:\.\d{1,2})?)$/i
        ];

        const categoryKeywordRegex = /\b(starters?|soups?|rice|biryani|curr(?:y|ies)|desserts?|beverages?|drinks?|combos?|snacks?|veg|non\s*veg|tandoori|gravy|fried\s*rice|noodles?|continental|chinese|south\s*indian|north\s*indian|juice|milkshakes?)\b/i;
        const nonCategoryNoiseRegex = /\b(total|grand total|subtotal|tax|gst|cgst|sgst|service charge|amount|bill|invoice|qty|quantity|rate|item|description)\b/i;

        const likelyCategory = (line) => {
            if (!line || priceOnlyRegex.test(line)) {
                return false;
            }

            if (nonCategoryNoiseRegex.test(line)) {
                return false;
            }

            if (categoryKeywordRegex.test(line)) {
                return true;
            }

            if (line.length > 48) {
                return false;
            }

            const alpha = line.replace(/[^a-z]/gi, '');
            if (!alpha) {
                return false;
            }

            const upperRatio = alpha.split('').filter(ch => ch === ch.toUpperCase()).length / alpha.length;
            return upperRatio > 0.74;
        };

        const parseItem = (line) => {
            if (nonCategoryNoiseRegex.test(line)) {
                return null;
            }

            for (const regex of priceRegexes) {
                const match = line.match(regex);
                if (!match) {
                    continue;
                }

                const name = (match[1] || '')
                    .replace(/^[-–:•.\s]+/, '')
                    .replace(/[\s._-]{2,}$/g, '')
                    .trim();
                const parsedPrice = Number.parseFloat(match[2]);
                if (!name || !Number.isFinite(parsedPrice) || parsedPrice <= 0) {
                    continue;
                }

                return {
                    name,
                    price: parsedPrice
                };
            }

            return null;
        };

        for (let i = 0; i < lines.length; i++) {
            const line = lines[i];
            const catMatch = line.match(categoryHeaderRegex);
            if (catMatch) {
                currentCategory = (catMatch[2] || 'Scanned Menu').replace(/[:\-\s]+$/, '').trim();
                continue;
            }

            if (likelyCategory(line)) {
                currentCategory = line.replace(/[:\-\s]+$/, '').trim();
                continue;
            }

            let parsed = parseItem(line);
            if (!parsed && i + 1 < lines.length) {
                const next = lines[i + 1];
                const nextPrice = next.match(priceOnlyRegex);
                if (nextPrice) {
                    const parsedPrice = Number.parseFloat(nextPrice[1]);
                    if (Number.isFinite(parsedPrice) && parsedPrice > 0 && line.length > 1) {
                        parsed = { name: line.trim(), price: parsedPrice };
                        i += 1;
                    }
                }
            }

            if (!parsed) {
                continue;
            }

            const probe = parsed.name.toLowerCase();
            const isVeg = /\bveg\b|paneer|mushroom|gobi|aloo|fresh lime|coffee|tea/.test(probe)
                && !/\bnon\s*veg\b|chicken|mutton|fish|prawn|egg/.test(probe);

            products.push({
                category: currentCategory,
                name: parsed.name,
                description: '',
                price: parsed.price,
                isVeg: isVeg,
                imageUrl: imageDataUrl || ''
            });
        }

        return window.restoApp.__mergeScannedProducts(products);
    },

    __normalizeScannedText: function (text) {
        if (!text) {
            return '';
        }

        return text
            .replace(/\u20B9/g, '₹')
            .replace(/[|]/g, 'I')
            .replace(/\bI\s*N\s*R\b/gi, 'INR')
            .replace(/\bR\s*S\b/gi, 'RS')
            .replace(/[•●]/g, '-')
            .replace(/[“”]/g, '"')
            .replace(/[‘’]/g, "'")
            .replace(/[\t\f\v]+/g, ' ')
            .replace(/\s*₹\s*/g, ' ₹')
            .replace(/\s{2,}/g, ' ')
            .replace(/\r\n?/g, '\n')
            .split('\n')
            .map(line => line.trim())
            .join('\n');
    },

    __mergeScannedProducts: function (products) {
        const unique = [];
        const seen = new Set();
        for (const raw of products || []) {
            const item = raw || {};
            const name = (item.name || '').trim();
            const category = (item.category || 'Scanned Menu').trim() || 'Scanned Menu';
            const price = Number.parseFloat(item.price);
            const key = `${category.toLowerCase()}|${name.toLowerCase()}`;

            if (!name || !Number.isFinite(price) || price <= 0) {
                continue;
            }

            if (!key || seen.has(key)) {
                continue;
            }

            seen.add(key);
            unique.push({
                category,
                name,
                description: (item.description || '').trim(),
                price,
                isVeg: item.isVeg !== false,
                imageUrl: item.imageUrl || ''
            });
        }

        return unique;
    },

    __parseScannedProducts: function (text, imageDataUrl) {
        return window.restoApp.__parseScannedProductsWithAi(text, imageDataUrl);
    },

    parseBulkUploadSpreadsheet: async function (dataUrl, contentType, fileName) {
        try {
            const lowName = (fileName || '').toLowerCase();
            const isCsv = lowName.endsWith('.csv') || (contentType || '').includes('csv');
            const isExcel = lowName.endsWith('.xls') || lowName.endsWith('.xlsx')
                || (contentType || '').includes('spreadsheet')
                || (contentType || '').includes('excel');

            if (!isCsv && !isExcel) {
                return { products: [], error: 'Unsupported file type. Please upload a .csv, .xls, or .xlsx file.' };
            }

            const base64 = dataUrl.split(',')[1] || '';
            let rows = [];

            if (isCsv) {
                const text = atob(base64);
                rows = window.restoApp.__parseCsvToRows(text);
            } else {
                await loadOptionalScript(sheetJsUrl, () => window.XLSX && window.XLSX.read);
                if (!window.XLSX || !window.XLSX.read) {
                    return { products: [], error: 'Excel parser library (SheetJS) is not loaded.' };
                }

                const workbook = window.XLSX.read(base64, { type: 'base64' });
                const firstSheet = workbook.Sheets[workbook.SheetNames[0]];
                rows = window.XLSX.utils.sheet_to_json(firstSheet, { defval: '' });
            }

            if (!rows || rows.length === 0) {
                return { products: [], error: 'The uploaded file contains no data rows.' };
            }

            const products = [];
            const headerMap = window.restoApp.__buildHeaderMap(rows[0]);

            for (let i = 0; i < rows.length; i++) {
                const row = rows[i];
                const name = window.restoApp.__getCellValue(row, headerMap, ['productname', 'product_name', 'product name', 'name', 'item', 'itemname', 'item_name', 'item name', 'menu item']);
                const price = parseFloat(window.restoApp.__getCellValue(row, headerMap, ['price', 'rate', 'amount', 'cost', 'mrp']));
                const category = window.restoApp.__getCellValue(row, headerMap, ['category', 'categoryname', 'category_name', 'category name', 'menu category', 'group', 'section']) || 'Imported Menu';
                const description = window.restoApp.__getCellValue(row, headerMap, ['description', 'desc', 'details', 'notes', 'remarks']) || '';
                const isVegRaw = window.restoApp.__getCellValue(row, headerMap, ['isveg', 'is_veg', 'is veg', 'veg', 'vegetarian', 'type']);
                const imageUrl = window.restoApp.__getCellValue(row, headerMap, ['imageurl', 'image_url', 'image url', 'image', 'photo', 'picture', 'img']) || '';

                if (!name || !name.trim()) {
                    continue;
                }

                if (!Number.isFinite(price) || price <= 0) {
                    continue;
                }

                const isVegLower = (isVegRaw || '').toString().toLowerCase().trim();
                const isVeg = isVegLower === '' || isVegLower === 'true' || isVegLower === 'yes' || isVegLower === '1' || isVegLower === 'veg' || isVegLower === 'vegetarian';

                products.push({
                    category: category.trim(),
                    name: name.trim(),
                    description: description.trim(),
                    price: price,
                    isVeg: isVeg,
                    imageUrl: imageUrl.trim()
                });
            }

            return { products: window.restoApp.__mergeScannedProducts(products), error: '' };
        } catch (error) {
            return {
                products: [],
                error: (error && error.message) ? error.message : 'Failed to parse the uploaded spreadsheet.'
            };
        }
    },

    __parseCsvToRows: function (text) {
        if (!text || !text.trim()) {
            return [];
        }

        const lines = text.replace(/\r\n?/g, '\n').split('\n').filter(l => l.trim());
        if (lines.length < 2) {
            return [];
        }

        const parseLine = (line) => {
            const result = [];
            let current = '';
            let inQuotes = false;

            for (let i = 0; i < line.length; i++) {
                const ch = line[i];
                if (inQuotes) {
                    if (ch === '"') {
                        if (i + 1 < line.length && line[i + 1] === '"') {
                            current += '"';
                            i++;
                        } else {
                            inQuotes = false;
                        }
                    } else {
                        current += ch;
                    }
                } else {
                    if (ch === '"') {
                        inQuotes = true;
                    } else if (ch === ',') {
                        result.push(current.trim());
                        current = '';
                    } else {
                        current += ch;
                    }
                }
            }

            result.push(current.trim());
            return result;
        };

        const headers = parseLine(lines[0]);
        const rows = [];

        for (let i = 1; i < lines.length; i++) {
            const values = parseLine(lines[i]);
            const row = {};

            for (let j = 0; j < headers.length; j++) {
                row[headers[j]] = (j < values.length) ? values[j] : '';
            }

            rows.push(row);
        }

        return rows;
    },

    __buildHeaderMap: function (firstRow) {
        const map = {};

        if (!firstRow) {
            return map;
        }

        const keys = Object.keys(firstRow);
        for (const key of keys) {
            const normalized = key.replace(/[^a-z0-9]/gi, '').toLowerCase();
            map[normalized] = key;
        }

        return map;
    },

    __getCellValue: function (row, headerMap, aliases) {
        for (const alias of aliases) {
            const normalized = alias.replace(/[^a-z0-9]/gi, '').toLowerCase();
            const key = headerMap[normalized];

            if (key !== undefined && row[key] !== undefined && row[key] !== null) {
                return row[key].toString();
            }
        }

        return '';
    },

    downloadBulkUploadTemplate: function () {
        const header = 'Category,ProductName,Description,Price,IsVeg,ImageUrl';
        const row1 = 'Starters,Paneer Tikka,Grilled cottage cheese with spices,180,true,';
        const row2 = 'Beverages,Masala Chai,Traditional spiced tea,40,true,';
        const row3 = 'Main Course,Chicken Biryani,Fragrant basmati rice with chicken,250,false,';
        const csv = [header, row1, row2, row3].join('\r\n');

        const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = 'menu_bulk_upload_template.csv';
        document.body.appendChild(anchor);
        anchor.click();
        document.body.removeChild(anchor);
        URL.revokeObjectURL(url);
    }
};
