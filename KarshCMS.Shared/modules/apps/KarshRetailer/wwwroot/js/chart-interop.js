// Chart.js Interop for KarshRetailer
// Manages chart instances and provides create/update/destroy functions

const chartInstances = {};

window.chartInterop = {
    createLineChart: function (canvasId, labels, datasets, options = {}, retryCount = 0) {
        this.destroyChart(canvasId);
        const ctx = this._getCanvasOrRetry(canvasId, () => this.createLineChart(canvasId, labels, datasets, options, retryCount + 1), retryCount);
        if (!ctx) return;

        const defaultOptions = {
            responsive: true,
            maintainAspectRatio: false,
            interaction: { mode: 'index', intersect: false },
            plugins: {
                legend: {
                    labels: { color: '#94a3b8', font: { family: 'Inter', size: 12 } }
                },
                tooltip: {
                    backgroundColor: 'rgba(15, 23, 42, 0.95)',
                    titleColor: '#e2e8f0',
                    bodyColor: '#94a3b8',
                    borderColor: 'rgba(100, 116, 139, 0.3)',
                    borderWidth: 1,
                    padding: 12,
                    cornerRadius: 8,
                    titleFont: { family: 'Inter', weight: '600' },
                    bodyFont: { family: 'Inter' }
                }
            },
            scales: {
                x: {
                    grid: { color: 'rgba(51, 65, 85, 0.5)', drawBorder: false },
                    ticks: { color: '#64748b', font: { family: 'Inter', size: 11 } }
                },
                y: {
                    grid: { color: 'rgba(51, 65, 85, 0.5)', drawBorder: false },
                    ticks: { color: '#64748b', font: { family: 'Inter', size: 11 } },
                    beginAtZero: true
                }
            }
        };

        const mergedOptions = this._deepMerge(defaultOptions, options);

        const processedDatasets = datasets.map((ds, i) => ({
            ...ds,
            borderColor: ds.borderColor || this._getColor(i),
            backgroundColor: ds.backgroundColor || this._getColorAlpha(i, 0.1),
            borderWidth: ds.borderWidth || 2,
            fill: ds.fill !== undefined ? ds.fill : true,
            tension: ds.tension || 0.4,
            pointRadius: ds.pointRadius || 3,
            pointHoverRadius: ds.pointHoverRadius || 6,
            pointBackgroundColor: ds.pointBackgroundColor || ds.borderColor || this._getColor(i)
        }));

        chartInstances[canvasId] = new Chart(ctx.getContext('2d'), {
            type: 'line',
            data: { labels, datasets: processedDatasets },
            options: mergedOptions
        });
    },

    createBarChart: function (canvasId, labels, datasets, options = {}, retryCount = 0) {
        this.destroyChart(canvasId);
        const ctx = this._getCanvasOrRetry(canvasId, () => this.createBarChart(canvasId, labels, datasets, options, retryCount + 1), retryCount);
        if (!ctx) return;

        const defaultOptions = {
            responsive: true,
            maintainAspectRatio: false,
            plugins: {
                legend: {
                    labels: { color: '#94a3b8', font: { family: 'Inter', size: 12 } }
                },
                tooltip: {
                    backgroundColor: 'rgba(15, 23, 42, 0.95)',
                    titleColor: '#e2e8f0',
                    bodyColor: '#94a3b8',
                    borderColor: 'rgba(100, 116, 139, 0.3)',
                    borderWidth: 1,
                    padding: 12,
                    cornerRadius: 8
                }
            },
            scales: {
                x: {
                    grid: { color: 'rgba(51, 65, 85, 0.5)', drawBorder: false },
                    ticks: { color: '#64748b', font: { family: 'Inter', size: 11 } }
                },
                y: {
                    grid: { color: 'rgba(51, 65, 85, 0.5)', drawBorder: false },
                    ticks: { color: '#64748b', font: { family: 'Inter', size: 11 } },
                    beginAtZero: true
                }
            }
        };

        const mergedOptions = this._deepMerge(defaultOptions, options);

        const processedDatasets = datasets.map((ds, i) => ({
            ...ds,
            backgroundColor: ds.backgroundColor || this._getGradientColors(labels.length),
            borderColor: ds.borderColor || 'transparent',
            borderWidth: ds.borderWidth || 0,
            borderRadius: ds.borderRadius || 6,
            borderSkipped: false
        }));

        chartInstances[canvasId] = new Chart(ctx.getContext('2d'), {
            type: 'bar',
            data: { labels, datasets: processedDatasets },
            options: mergedOptions
        });
    },

    createHorizontalBarChart: function (canvasId, labels, datasets, options = {}) {
        const defaultOptions = {
            indexAxis: 'y',
            scales: {
                x: { beginAtZero: true },
                y: { grid: { display: false } }
            }
        };
        this.createBarChart(canvasId, labels, datasets, this._deepMerge(defaultOptions, options));
    },

    createDoughnutChart: function (canvasId, labels, data, options = {}, retryCount = 0) {
        this.destroyChart(canvasId);
        const ctx = this._getCanvasOrRetry(canvasId, () => this.createDoughnutChart(canvasId, labels, data, options, retryCount + 1), retryCount);
        if (!ctx) return;

        const defaultOptions = {
            responsive: true,
            maintainAspectRatio: false,
            cutout: '65%',
            plugins: {
                legend: {
                    position: 'right',
                    labels: {
                        color: '#94a3b8',
                        font: { family: 'Inter', size: 12 },
                        padding: 16,
                        usePointStyle: true,
                        pointStyleWidth: 10
                    }
                },
                tooltip: {
                    backgroundColor: 'rgba(15, 23, 42, 0.95)',
                    titleColor: '#e2e8f0',
                    bodyColor: '#94a3b8',
                    borderColor: 'rgba(100, 116, 139, 0.3)',
                    borderWidth: 1,
                    padding: 12,
                    cornerRadius: 8
                }
            }
        };

        const mergedOptions = this._deepMerge(defaultOptions, options);

        chartInstances[canvasId] = new Chart(ctx.getContext('2d'), {
            type: 'doughnut',
            data: {
                labels,
                datasets: [{
                    data,
                    backgroundColor: this._getGradientColors(labels.length),
                    borderColor: 'rgba(15, 23, 42, 0.8)',
                    borderWidth: 2,
                    hoverOffset: 8
                }]
            },
            options: mergedOptions
        });
    },

    updateChart: function (canvasId, labels, datasets) {
        const chart = chartInstances[canvasId];
        if (!chart) return;
        chart.data.labels = labels;
        if (datasets) chart.data.datasets = datasets;
        chart.update();
    },

    destroyChart: function (canvasId) {
        if (chartInstances[canvasId]) {
            chartInstances[canvasId].destroy();
            delete chartInstances[canvasId];
        }
    },

    _getCanvasOrRetry: function (canvasId, retryAction, retryCount = 0) {
        const canvas = document.getElementById(canvasId);
        if (!canvas) {
            return null;
        }

        const parent = canvas.parentElement;
        const hasSize = (canvas.clientWidth > 0 && canvas.clientHeight > 0)
            || (parent && parent.clientWidth > 0 && parent.clientHeight > 0);

        if (hasSize) {
            return canvas;
        }

        if (retryCount >= 5) {
            return null;
        }

        setTimeout(() => retryAction(retryCount + 1), 100);
        return null;
    },

    _getColor: function (index) {
        const colors = [
            '#06b6d4', '#8b5cf6', '#f59e0b', '#10b981', '#ef4444',
            '#3b82f6', '#ec4899', '#14b8a6', '#f97316', '#6366f1'
        ];
        return colors[index % colors.length];
    },

    _getColorAlpha: function (index, alpha) {
        const colors = [
            `rgba(6, 182, 212, ${alpha})`, `rgba(139, 92, 246, ${alpha})`,
            `rgba(245, 158, 11, ${alpha})`, `rgba(16, 185, 129, ${alpha})`,
            `rgba(239, 68, 68, ${alpha})`, `rgba(59, 130, 246, ${alpha})`,
            `rgba(236, 72, 153, ${alpha})`, `rgba(20, 184, 166, ${alpha})`,
            `rgba(249, 115, 22, ${alpha})`, `rgba(99, 102, 241, ${alpha})`
        ];
        return colors[index % colors.length];
    },

    _getGradientColors: function (count) {
        const colors = [
            '#06b6d4', '#8b5cf6', '#f59e0b', '#10b981', '#ef4444',
            '#3b82f6', '#ec4899', '#14b8a6', '#f97316', '#6366f1',
            '#84cc16', '#a855f7', '#22d3ee', '#fb923c', '#4ade80'
        ];
        return Array.from({ length: count }, (_, i) => colors[i % colors.length]);
    },

    _deepMerge: function (target, source) {
        const output = { ...target };
        for (const key of Object.keys(source)) {
            if (source[key] instanceof Object && key in target && target[key] instanceof Object) {
                output[key] = this._deepMerge(target[key], source[key]);
            } else {
                output[key] = source[key];
            }
        }
        return output;
    }
};
