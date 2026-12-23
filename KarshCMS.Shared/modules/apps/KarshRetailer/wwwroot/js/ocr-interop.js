// OCR & PDF Interop for KarshRetailer using Tesseract.js & PDF.js

window.ocrInterop = {
    recognizeText: async function (fileDataUri) {
        if (!fileDataUri) return '';

        try {
            const isPdf = fileDataUri.startsWith('data:application/pdf') || fileDataUri.includes('pdf');
            if (isPdf) {
                return await this.parsePdfText(fileDataUri);
            } else {
                return await this.parseImageOcr(fileDataUri);
            }
        } catch (err) {
            console.error('ocrInterop recognizeText error:', err);
            return '';
        }
    },

    parseImageOcr: async function (imageBase64) {
        if (typeof Tesseract === 'undefined') {
            await this._loadScript('https://cdn.jsdelivr.net/npm/tesseract.js@5/dist/tesseract.min.js', 'Tesseract');
        }

        try {
            // Direct Tesseract recognize API
            const result = await Tesseract.recognize(imageBase64, 'eng');
            return (result && result.data && result.data.text) ? result.data.text : '';
        } catch (error) {
            console.error('Tesseract OCR error:', error);
            return '';
        }
    },

    parsePdfText: async function (pdfDataUri) {
        if (typeof pdfjsLib === 'undefined') {
            await this._loadScript('https://cdnjs.cloudflare.com/ajax/libs/pdf.js/3.11.174/pdf.min.js', 'pdfjsLib');
            if (window.pdfjsLib) {
                window.pdfjsLib.GlobalWorkerOptions.workerSrc = 'https://cdnjs.cloudflare.com/ajax/libs/pdf.js/3.11.174/pdf.worker.min.js';
            }
        }

        try {
            const base64Data = pdfDataUri.split(',')[1] || pdfDataUri;
            const binaryString = atob(base64Data);
            const bytes = new Uint8Array(binaryString.length);
            for (let i = 0; i < binaryString.length; i++) {
                bytes[i] = binaryString.charCodeAt(i);
            }

            const loadingTask = pdfjsLib.getDocument({ data: bytes });
            const pdf = await loadingTask.promise;
            let fullText = '';

            for (let pageNum = 1; pageNum <= pdf.numPages; pageNum++) {
                const page = await pdf.getPage(pageNum);
                const textContent = await page.getTextContent();

                // Preserve line breaks based on item Y coordinates or transform
                let lastY = null;
                let pageText = '';

                for (const item of textContent.items) {
                    if (!item.str) continue;
                    const currentY = item.transform ? item.transform[5] : null;
                    if (lastY !== null && currentY !== null && Math.abs(currentY - lastY) > 5) {
                        pageText += '\n';
                    } else if (pageText.length > 0 && !pageText.endsWith('\n') && !pageText.endsWith(' ')) {
                        pageText += ' ';
                    }
                    pageText += item.str;
                    lastY = currentY;
                }

                if (pageText.trim().length > 15) {
                    fullText += `\n--- Page ${pageNum} ---\n` + pageText;
                } else {
                    const canvasText = await this._ocrPdfPageCanvas(page);
                    fullText += `\n--- Page ${pageNum} (OCR) ---\n` + canvasText;
                }
            }

            return fullText || '';
        } catch (error) {
            console.error('PDF Parsing error:', error);
            return '';
        }
    },

    _ocrPdfPageCanvas: async function (page) {
        try {
            const viewport = page.getViewport({ scale: 2.0 });
            const canvas = document.createElement('canvas');
            const context = canvas.getContext('2d');
            canvas.height = viewport.height;
            canvas.width = viewport.width;

            await page.render({ canvasContext: context, viewport: viewport }).promise;
            const canvasImageBase64 = canvas.toDataURL('image/png');
            return await this.parseImageOcr(canvasImageBase64);
        } catch (e) {
            return '';
        }
    },

    _loadScript: function (src, globalName) {
        return new Promise((resolve, reject) => {
            if (window[globalName]) { resolve(); return; }
            const script = document.createElement('script');
            script.src = src;
            script.onload = () => resolve();
            script.onerror = () => reject(new Error(`Failed to load script ${src}`));
            document.head.appendChild(script);
        });
    }
};
