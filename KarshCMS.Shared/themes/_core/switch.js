// The language switcher of the complete applications, on the web and in the phone and desktop app.
(() => {
  const k = window.kcLangs; if (!k || document.querySelector(".kc-lang")) return;
  const el = (tag, set = {}, ...kids) => { const e = Object.assign(document.createElement(tag), set); e.append(...kids); return e; };
  const go = async code => {
    const pick = code + "." + Math.floor(Date.now() / 1000);
    if (window.kcSpeak) await window.kcSpeak(pick); else document.cookie = `kc_lang=${pick};path=/;max-age=31536000;samesite=lax`;
    location.reload();
  };
  const box = el("details", { className: "kc-lang" }), top = el("summary", {}, (k.list.find(l => l.code === k.now) || { name: k.now }).name); top.setAttribute("aria-label", k.label); box.setAttribute("translate", "no");
  box.append(top, el("ul", {}, ...k.list.map(l => { const b = el("button", { type: "button", lang: l.code, textContent: l.name, onclick: () => l.code === k.now ? box.open = false : go(l.code) }); if (l.code === k.now) b.setAttribute("aria-current", "true"); return el("li", {}, b); })));
  document.addEventListener("click", e => { if (!box.contains(e.target)) box.open = false; });
  box.addEventListener("keydown", e => { if (e.key === "Escape") { box.open = false; top.focus(); } });
  const start = () => { const home = document.querySelector(".kc-home"); document.body.append(box); if (home) { home.setAttribute("href", k.home); box.style.right = home.offsetWidth + 20 + "px"; } };
  document.body ? start() : addEventListener("DOMContentLoaded", start);
})();
