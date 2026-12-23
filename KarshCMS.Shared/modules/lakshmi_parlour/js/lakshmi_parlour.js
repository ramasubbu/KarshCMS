// Lakshmi Beauty Parlour: scripts for the pages of this module only. `page` is the element in templates/{kind}.tpl.html.
(() => {
  const pages = {
    dashboard(page) { },
    list(page) {
      // The / key goes to the search box.
      const search = page.querySelector('input[type="search"]');
      if (search) document.addEventListener('keydown', e => {
        if (e.key === '/' && !e.target.closest('input, textarea, select, [contenteditable]')) { e.preventDefault(); search.focus(); }
      });
    },
    record(page) { },
    form(page) { },
    import(page) { },
    reports(page) { },
    report(page) { },
    screen(page) { },
    settings(page) { },
    setup(page) { },
    'public-list'(page) { },
    'public-record'(page) { }
  };
  document.querySelectorAll('.mod-lakshmi_parlour').forEach(page => pages[page.dataset.page]?.(page));
})();
