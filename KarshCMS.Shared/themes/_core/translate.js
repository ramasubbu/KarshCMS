// Translates text that the server didn't: messages made by scripts, and the pages of the complete applications.
// Runs on the web and in the phone and desktop app. Only whole texts that are known are changed, never what somebody types.
(() => {
  const k = window.kcWords; if (!k || window.kcTranslating) return; window.kcTranslating = true;
  const words = new Map(Object.entries(k.words)), names = ["placeholder", "title", "aria-label"], skip = "script,style,textarea,pre,code,svg,[translate=no],[contenteditable]";
  document.documentElement.lang = k.lang; if (k.rtl) document.documentElement.dir = "rtl";
  const word = s => { const t = s.trim(); if (t.length < 2) return; const key = t.replace(/\s+/g, " "); let r = words.get(key); if (r === undefined && key.endsWith(":") && (r = words.get(key.slice(0, -1)))) r += ":"; return r === undefined ? undefined : s.replace(t, () => r); };
  const text = n => {
    const p = n.parentElement; if (!p || p.closest(skip) || p.localName === "td" || p.localName === "article") return; const r = word(n.data); if (r === undefined || r === n.data) return;
    if (p.localName === "option" && !p.hasAttribute("value")) p.setAttribute("value", p.text); // what a form sends stays the same
    n.data = r;
  };
  const attrs = e => { for (const a of names) { const v = e.getAttribute?.(a); if (v && !e.closest("[translate=no]")) { const r = word(v); if (r !== undefined && r !== v) e.setAttribute(a, r); } } };
  const walk = root => {
    if (root.nodeType === 3) return text(root); if (root.nodeType !== 1 || root.closest(skip)) { if (root.localName === "textarea") attrs(root); return; } attrs(root);
    const w = document.createTreeWalker(root, 5); for (let n = w.nextNode(); n; n = w.nextNode()) n.nodeType === 3 ? text(n) : attrs(n);
  };
  const start = () => {
    walk(document.body);
    new MutationObserver(l => { for (const m of l) if (m.type === "childList") m.addedNodes.forEach(walk); else if (m.type === "characterData") text(m.target); else attrs(m.target); })
      .observe(document.body, { subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: names });
  };
  document.body ? start() : addEventListener("DOMContentLoaded", start);
})();
