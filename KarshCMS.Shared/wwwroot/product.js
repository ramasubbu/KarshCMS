// Gets an application ready in its own window of the phone and desktop app, and gives its pages what a browser has there:
// windows to print from everywhere, and on phones and Mac also downloads and printing.
window.kcProduct = {
  async open(styles, scripts, body, files, words, me) {
    window.kcSpeak = pick => me.invokeMethodAsync("Speak", pick);
    if (words) { const s = document.createElement("script"); s.textContent = words; document.body.append(s); }
    const wait = (el, put) => new Promise(done => { el.onload = el.onerror = done; put(el); setTimeout(done, 8000); });
    // As on the web: the application's own styles first, then the styles that belong to single components.
    const last = document.querySelector("link[data-last]");
    await Promise.all(styles.map(href => { const l = document.createElement("link"); l.rel = "stylesheet"; l.href = href; return wait(l, x => last ? last.before(x) : document.head.append(x)); }));
    this.browser(files);
    if (body) { const t = document.createElement("template"); t.innerHTML = body; for (const n of [...t.content.childNodes]) { if (n.nodeName === "SCRIPT") { const s = document.createElement("script"); s.textContent = n.textContent; document.body.append(s); } else document.body.append(n); } }
    for (const src of scripts) { const s = document.createElement("script"); s.src = src; await wait(s, x => document.body.append(x)); }
  },

  browser(files) {
    const keep = async (name, data) => files.invokeMethodAsync("Keep", name, new Uint8Array(await data.arrayBuffer()));

    // The page as one file that prints the same anywhere: with its styles inside and without its scripts.
    const print = w => {
      const d = w.document, copy = d.documentElement.cloneNode(true); let css = "";
      for (const s of d.styleSheets) try { css += (s.media.mediaText ? `@media ${s.media.mediaText}{` : "") + [...s.cssRules].map(r => r.cssText).join("\n") + (s.media.mediaText ? "}" : ""); } catch { /* from another site */ }
      copy.querySelectorAll("script,style,link[rel=stylesheet],#blazor-error-ui").forEach(x => x.remove());
      const st = d.createElement("style"); st.textContent = css; copy.querySelector("head").append(st);
      const title = (d.title || document.title || "Print").replace(/[^\p{L}\p{N} _-]/gu, " ").trim().slice(0, 60) || "Print";
      return keep(title + ".html", new Blob(["<!DOCTYPE html>" + copy.outerHTML], { type: "text/html" }));
    };

    // window.open("") gives a page to write a receipt in and print. The app opens no second window, so a hidden frame takes its place.
    const open = window.open.bind(window);
    window.open = (url, ...more) => {
      if (url && url !== "about:blank") return open(url, ...more);
      const f = document.createElement("iframe"); f.title = "Print"; f.style.cssText = "position:fixed;left:-10000px;top:0;width:960px;height:720px;border:0"; document.body.append(f);
      const w = f.contentWindow;
      w.close = () => setTimeout(() => f.remove(), 60000); return w;
    };
    if (!files) return; // Windows saves and prints by itself
    window.print = () => print(window);
    const inside = Object.getOwnPropertyDescriptor(HTMLIFrameElement.prototype, "contentWindow");
    Object.defineProperty(HTMLIFrameElement.prototype, "contentWindow", { ...inside, get() { const w = inside.get.call(this); if (w && !this.hasAttribute("src")) w.print = () => print(w); return w; } });

    const take = a => {
      if (!a.hasAttribute("download") || !a.href) return false; const u = new URL(a.href, document.baseURI);
      if (!["blob:", "data:"].includes(u.protocol) && u.origin !== location.origin) return false;
      const name = a.download || decodeURIComponent(u.pathname.split("/").pop()) || "download";
      fetch(a.href).then(r => { if (!r.ok) throw new Error(r.status); return keep(name, r); }).catch(e => console.error("The file couldn't be saved.", e)); return true;
    };
    // Exports click a link that is often not part of the page, so that click is caught at the link itself.
    const p = HTMLAnchorElement.prototype, click = p.click, send = p.dispatchEvent;
    p.click = function () { if (!take(this)) click.call(this); };
    p.dispatchEvent = function (e) { return e.type === "click" && !this.isConnected && take(this) ? true : send.call(this, e); };
    document.addEventListener("click", e => { const a = e.target.closest?.("a[download]"); if (a && take(a)) { e.preventDefault(); e.stopPropagation(); } }, true);
  }
};
