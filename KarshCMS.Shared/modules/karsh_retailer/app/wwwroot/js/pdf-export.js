// PDF Export Interop for KarshRetailer
// Uses jsPDF + html2canvas for client-side PDF generation

window.pdfExport = {
    exportElementToPdf: async function (elementId, filename) {
        const element = document.getElementById(elementId);
        if (!element) return;

        try {
            const canvas = await html2canvas(element, {
                scale: 2,
                backgroundColor: '#0f172a',
                useCORS: true,
                logging: false
            });

            const imgData = canvas.toDataURL('image/png');
            const pdf = new jspdf.jsPDF({
                orientation: canvas.width > canvas.height ? 'landscape' : 'portrait',
                unit: 'mm',
                format: 'a4'
            });

            const pageWidth = pdf.internal.pageSize.getWidth();
            const pageHeight = pdf.internal.pageSize.getHeight();
            const imgWidth = pageWidth - 20;
            const imgHeight = (canvas.height * imgWidth) / canvas.width;

            let heightLeft = imgHeight;
            let position = 10;

            pdf.addImage(imgData, 'PNG', 10, position, imgWidth, imgHeight);
            heightLeft -= (pageHeight - 20);

            while (heightLeft > 0) {
                position = heightLeft - imgHeight + 10;
                pdf.addPage();
                pdf.addImage(imgData, 'PNG', 10, position, imgWidth, imgHeight);
                heightLeft -= (pageHeight - 20);
            }

            pdf.save(filename || 'report.pdf');
        } catch (error) {
            console.error('PDF export error:', error);
        }
    },

    exportTableToPdf: function (title, headers, rows, filename) {
        try {
            const pdf = new jspdf.jsPDF({ orientation: 'landscape', unit: 'mm', format: 'a4' });
            const pageWidth = pdf.internal.pageSize.getWidth();

            // Title
            pdf.setFontSize(18);
            pdf.setTextColor(15, 23, 42);
            pdf.text(title, pageWidth / 2, 15, { align: 'center' });

            // Date
            pdf.setFontSize(10);
            pdf.setTextColor(100, 116, 139);
            pdf.text(`Generated on: ${new Date().toLocaleString()}`, pageWidth / 2, 22, { align: 'center' });

            // Table
            pdf.autoTable({
                head: [headers],
                body: rows,
                startY: 28,
                styles: {
                    fontSize: 9,
                    cellPadding: 4,
                    textColor: [30, 41, 59],
                    lineColor: [203, 213, 225],
                    lineWidth: 0.1
                },
                headStyles: {
                    fillColor: [15, 23, 42],
                    textColor: [226, 232, 240],
                    fontStyle: 'bold',
                    fontSize: 10
                },
                alternateRowStyles: {
                    fillColor: [241, 245, 249]
                },
                margin: { top: 28, left: 10, right: 10 }
            });

            pdf.save(filename || 'report.pdf');
        } catch (error) {
            console.error('PDF table export error:', error);
        }
    },

    exportBillToPdf: function (billHtml, filename) {
        try {
            const printWindow = document.createElement('iframe');
            printWindow.style.display = 'none';
            document.body.appendChild(printWindow);

            const doc = printWindow.contentDocument || printWindow.contentWindow.document;
            doc.write(`<!DOCTYPE html><html><head>
                <style>
                    body { font-family: 'Courier New', monospace; margin: 0; padding: 10px; background: white; color: black; }
                    .bill-container { max-width: 80mm; margin: 0 auto; }
                    table { width: 100%; border-collapse: collapse; }
                    td, th { padding: 2px 0; font-size: 12px; }
                    .text-center { text-align: center; }
                    .text-right { text-align: right; }
                    .border-top { border-top: 1px dashed #000; }
                    .border-bottom { border-bottom: 1px dashed #000; }
                    .bold { font-weight: bold; }
                    .separator { border-top: 1px dashed #000; margin: 4px 0; }
                    @media print { body { margin: 0; padding: 2mm; } }
                </style>
            </head><body>${billHtml}</body></html>`);
            doc.close();

            setTimeout(() => {
                printWindow.contentWindow.print();
                setTimeout(() => document.body.removeChild(printWindow), 1000);
            }, 500);
        } catch (error) {
            console.error('Bill print error:', error);
        }
    }
};
