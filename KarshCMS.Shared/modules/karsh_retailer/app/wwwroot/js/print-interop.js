// Thermal Printer Interop for KarshRetailer
// Generates formatted bill for thermal/POS printers (58mm/80mm)

window.printInterop = {
    printBill: function (billData, template) {
        const paperWidth = template.paperWidth || 80;
        const charWidth = paperWidth === 58 ? 32 : 42;
        const html = this._generateBillHtml(billData, template, charWidth, paperWidth);

        const printWindow = window.open('', '_blank', `width=${paperWidth * 3},height=600`);
        if (!printWindow) return;

        printWindow.document.write(html);
        printWindow.document.close();
        setTimeout(() => {
            printWindow.print();
            setTimeout(() => printWindow.close(), 2000);
        }, 300);
    },

    _generateBillHtml: function (bill, template, charWidth, paperWidth) {
        const line = '-'.repeat(charWidth);
        const dblLine = '='.repeat(charWidth);

        let content = `<!DOCTYPE html><html><head>
        <meta charset="utf-8">
        <style>
            * { margin: 0; padding: 0; box-sizing: border-box; }
            body {
                font-family: 'Courier New', 'Lucida Console', monospace;
                font-size: ${paperWidth === 58 ? '11px' : '12px'};
                width: ${paperWidth}mm;
                color: #000;
                background: #fff;
                padding: 2mm;
                line-height: 1.4;
            }
            .center { text-align: center; }
            .right { text-align: right; }
            .bold { font-weight: bold; }
            .line { border-top: 1px dashed #000; margin: 3px 0; }
            .dbl-line { border-top: 2px solid #000; margin: 3px 0; }
            .item-row { display: flex; justify-content: space-between; }
            .shop-name { font-size: ${paperWidth === 58 ? '14px' : '16px'}; font-weight: bold; }
            table { width: 100%; border-collapse: collapse; }
            th, td { padding: 1px 0; text-align: left; font-size: inherit; }
            th:last-child, td:last-child { text-align: right; }
            th:nth-child(2), td:nth-child(2) { text-align: center; }
            .total-section td { padding: 2px 0; }
            .grand-total { font-size: ${paperWidth === 58 ? '13px' : '14px'}; font-weight: bold; }
            @media print {
                body { width: ${paperWidth}mm; margin: 0; padding: 1mm; }
                @page { size: ${paperWidth}mm auto; margin: 0; }
            }
        </style></head><body>`;

        // Header
        content += `<div class="center shop-name">${template.headerText || 'KARSH RETAILER'}</div>`;
        if (template.subHeaderText) content += `<div class="center">${template.subHeaderText}</div>`;
        if (template.addressText) content += `<div class="center">${template.addressText}</div>`;
        if (template.phoneText) content += `<div class="center">Ph: ${template.phoneText}</div>`;
        if (template.gstNumber) content += `<div class="center">GST: ${template.gstNumber}</div>`;
        content += `<div class="dbl-line"></div>`;

        // Bill info
        content += `<div><strong>Bill No:</strong> ${bill.billNumber}</div>`;
        content += `<div><strong>Date:</strong> ${new Date(bill.billDate).toLocaleString()}</div>`;
        if (bill.customerName) content += `<div><strong>Customer:</strong> ${bill.customerName}</div>`;
        if (bill.customerPhone) content += `<div><strong>Phone:</strong> ${bill.customerPhone}</div>`;
        content += `<div class="line"></div>`;

        // Items table
        content += `<table><thead><tr><th>Item</th><th>Qty</th><th>Amt</th></tr></thead>`;
        content += `<tbody>`;
        if (bill.items && bill.items.length > 0) {
            for (const item of bill.items) {
                content += `<tr>
                    <td>${this._truncate(item.productName, charWidth - 14)}</td>
                    <td>${item.quantity}</td>
                    <td>₹${item.totalAmount.toFixed(2)}</td>
                </tr>`;
                if (item.unitPrice) {
                    content += `<tr><td colspan="3" style="font-size:10px;color:#555;">&nbsp;@ ₹${item.unitPrice.toFixed(2)} x ${item.quantity}</td></tr>`;
                }
            }
        }
        content += `</tbody></table>`;
        content += `<div class="line"></div>`;

        // Totals
        content += `<table class="total-section">`;
        content += `<tr><td>Sub Total</td><td class="right">₹${bill.subTotal.toFixed(2)}</td></tr>`;
        if (bill.taxAmount > 0) content += `<tr><td>Tax</td><td class="right">₹${bill.taxAmount.toFixed(2)}</td></tr>`;
        if (bill.discountAmount > 0) content += `<tr><td>Discount</td><td class="right">-₹${bill.discountAmount.toFixed(2)}</td></tr>`;
        content += `<tr class="grand-total"><td>TOTAL</td><td class="right">₹${bill.totalAmount.toFixed(2)}</td></tr>`;
        content += `</table>`;

        content += `<div class="dbl-line"></div>`;

        // Payment info
        content += `<div><strong>Payment:</strong> ${bill.paymentMethod}</div>`;
        content += `<div><strong>Paid:</strong> ₹${bill.paidAmount.toFixed(2)}</div>`;
        if (bill.totalAmount - bill.paidAmount > 0) {
            content += `<div class="bold"><strong>Balance:</strong> ₹${(bill.totalAmount - bill.paidAmount).toFixed(2)}</div>`;
        }

        content += `<div class="line"></div>`;

        // Footer
        if (template.footerText) content += `<div class="center">${template.footerText}</div>`;
        if (template.termsText) content += `<div class="center" style="font-size:10px;margin-top:4px;">${template.termsText}</div>`;
        content += `<div class="center" style="margin-top:6px;font-size:10px;">*** Thank You ***</div>`;

        content += `</body></html>`;
        return content;
    },

    _truncate: function (str, maxLen) {
        if (!str) return '';
        return str.length > maxLen ? str.substring(0, maxLen - 1) + '.' : str;
    }
};
