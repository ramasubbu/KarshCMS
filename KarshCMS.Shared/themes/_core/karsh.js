(() => {
  "use strict";
  const $ = (s, r = document) => r.querySelector(s), $$ = (s, r = document) => [...r.querySelectorAll(s)];
  const esc = s => String(s ?? "").replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]));
  // The complete applications open in the language of the last page. An address without a language stands for no choice.
  if (!location.pathname.startsWith("/install")) { const l = document.documentElement.lang; document.cookie = `kc_lang=${location.pathname.split("/")[1] === l ? l : "-"}.${Math.floor(Date.now() / 1000)};path=/;max-age=31536000;samesite=lax`; }
  // On phones the menu in the header folds under one button, in every theme.
  window.karshNav = () => $$(".region-header nav.menu").forEach(n => { if (n.querySelector(":scope>.nav-open") || !n.querySelector(":scope>ul")) return; const b = document.createElement("button"); b.type = "button"; b.className = "nav-open"; b.textContent = "Menu"; b.setAttribute("aria-expanded", "false"); b.addEventListener("click", () => b.setAttribute("aria-expanded", n.classList.toggle("show"))); n.prepend(b); n.classList.add("nav-ready"); }); karshNav();
  // The administration menu stays on one line. Where a language or a narrow window makes it too long, it folds under one button.
  { const b = $(".kc-toolbar"), n = b && $(".tb-main nav", b); if (n) { const fit = () => { b.classList.remove("tb-fold"); if (innerWidth > 900 && n.children.length && n.lastElementChild.offsetTop > n.firstElementChild.offsetTop + 8) b.classList.add("tb-fold"); }; fit(); addEventListener("resize", fit); document.fonts?.ready.then(fit); } }
  const wait = (f, ms) => { let t; return (...a) => { clearTimeout(t); t = setTimeout(() => f(...a), ms); }; };
  const get = u => fetch(u, { headers: { Accept: "application/json" } }).then(r => r.ok ? r.json() : Promise.reject(r));
  async function send(url, token, body) {
    const r = await fetch(url, { method: "POST", headers: { "X-Token": token, ...(body instanceof FormData ? {} : { "Content-Type": "application/json" }) }, body: body instanceof FormData ? body : JSON.stringify(body) });
    const j = await r.json().catch(() => ({})); if (!r.ok) throw new Error(j.error || "That didn't work. Please try again."); return j;
  }
  function toast(text, bad) { const d = document.createElement("div"); d.className = "toast" + (bad ? " bad" : ""); d.setAttribute("role", "status"); d.textContent = text; document.body.append(d); setTimeout(() => d.remove(), 4500); }

  if ("serviceWorker" in navigator && (location.protocol === "https:" || location.hostname.endsWith("localhost"))) navigator.serviceWorker.register("/sw.js").catch(() => {});

  // ---- small behaviours
  document.addEventListener("submit", e => { const f = e.target; if (f.dataset.confirm && !confirm(f.dataset.confirm)) { e.preventDefault(); return; } if (f.method === "post" && !f.dataset.ai && !("download" in f.dataset) && !f.classList.contains("chat-send")) setTimeout(() => { if (!e.defaultPrevented) $$("button:not([type=button])", f).forEach(b => b.classList.add("busy")); }); });
  window.addEventListener("pageshow", () => $$(".busy").forEach(b => b.classList.remove("busy")));
  document.addEventListener("click", e => {
    const t = e.target.closest("[data-toggle]"); if (t) { document.body.classList.toggle("open-" + t.dataset.toggle); return; }
    if (document.body.classList.contains("open-side") && !e.target.closest(".side")) document.body.classList.remove("open-side");
    if (e.target.closest("[data-mode]")) { const r = document.documentElement, dark = r.dataset.mode ? r.dataset.mode === "dark" : matchMedia("(prefers-color-scheme: dark)").matches; r.dataset.mode = dark ? "light" : "dark"; try { localStorage.setItem("kc-mode", r.dataset.mode); } catch {} }
  });
  document.addEventListener("change", e => {
    const s = e.target; if (s.matches("select[data-go]")) location.href = s.value;
    if (s.matches("select[data-cookie]")) { document.cookie = `${s.dataset.cookie}=${encodeURIComponent(s.value)};path=/;max-age=31536000;samesite=lax`; location.reload(); }
  });
  $$("[data-filter]").forEach(i => i.addEventListener("input", () => { const q = i.value.toLowerCase(); $$(i.dataset.filter).forEach(c => c.hidden = !c.dataset.find.includes(q)); $$(".app-grid").forEach(g => { const h = g.previousElementSibling; if (h?.matches("h2")) h.hidden = !$$(i.dataset.filter, g).some(c => !c.hidden); }); }));
  const valueOf = n => { const l = [...document.getElementsByName(n)], r = l.filter(x => x.type === "radio" || x.type === "checkbox"); return r.length ? (r.find(x => x.checked)?.value ?? "") : l.at(-1)?.value ?? ""; };
  const watch = (sel, key, test) => $$(sel).forEach(b => { const [n, v = ""] = b.dataset[key].split("="), go = () => b.hidden = !test(valueOf(n), v); [...document.getElementsByName(n)].forEach(x => x.addEventListener("change", go)); go(); });
  watch("[data-hide-when]", "hideWhen", (a, v) => a !== v); watch("[data-show-value]", "showValue", (a, v) => a === v); watch("[data-show-when]", "showWhen", a => a === "1");
  { const k = $("select[name=kind]"), go = () => $$("[data-show-kind]").forEach(b => b.hidden = !b.dataset.showKind.split("|").includes(k.value)); if (k && $("[data-show-kind]")) { k.addEventListener("change", go); go(); } }

  // ---- administration helpers
  $$("[data-vtabs]").forEach(v => {
    const f = $$(":scope>fieldset", v); if (f.length < 2) return;
    const ul = document.createElement("ul"); ul.setAttribute("role", "tablist"); v.classList.add("on");
    const show = i => { f.forEach((x, n) => x.hidden = n !== i); $$("button", ul).forEach((b, n) => b.setAttribute("aria-selected", n === i)); };
    f.forEach((x, i) => { const b = document.createElement("button"); b.type = "button"; b.setAttribute("role", "tab"); b.innerHTML = `${esc($("legend", x).textContent)}<small>${esc(x.dataset.summary)}</small>`; b.addEventListener("click", () => show(i)); const li = document.createElement("li"); li.append(b); ul.append(li); x.addEventListener("invalid", () => show(i), true); });
    v.prepend(ul); show(0);
  });
  $$("[data-machine]").forEach(m => { const from = document.getElementsByName(m.dataset.machine)[0]; let own = m.value !== ""; m.addEventListener("input", () => own = m.value !== ""); from?.addEventListener("input", () => { if (!own) m.value = from.value.toLowerCase().normalize("NFD").replace(/[^a-z0-9]+/g, "_").replace(/^_+|_+$/g, "").slice(0, 32); }); });
  $$("[data-all]").forEach(a => a.addEventListener("change", () => $$(`input[name="${a.dataset.all}"]`, a.closest("form")).forEach(x => x.checked = a.checked)));
  $$("form[data-bulk]").forEach(f => f.addEventListener("submit", e => { if (/^(delete|cancel)/.test(f.elements.op.value) && !confirm("This can't be undone. Continue?")) { e.preventDefault(); e.stopPropagation(); } }, true));
  $$("[data-multi]").forEach(m => {
    const box = $(".multi-items", m), t = $("template", m), rows = m.dataset.multi === "vf"; let n = box.children.length + (rows ? 0 : 100);
    $("[data-another]", m)?.addEventListener("click", () => {
      if (rows && n > 11) return; const html = t.innerHTML.replaceAll("__k__", n++);
      box.insertAdjacentHTML("beforeend", rows || html.trimStart().startsWith('<div class="multi-item"') ? html : `<div class="multi-item"><span class="handle" aria-hidden="true">⠿</span><div>${html}</div></div>`);
      const last = box.lastElementChild; $$("textarea[data-rich]", last).forEach(x => rich(x)); $("input:not([type=hidden]),select,textarea", last)?.focus();
    });
  });
  document.addEventListener("input", wait(async e => {
    const i = e.target; if (!i.dataset?.autocomplete) return;
    const many = "multiple" in i.dataset, parts = i.value.split(","), q = (many ? parts.at(-1) : i.value).trim(); $(".suggest", i.parentElement)?.remove(); if (!q) return;
    let l; try { l = await get(`${i.dataset.autocomplete}?q=${encodeURIComponent(q)}`); } catch { return; } if (!l.length || document.activeElement !== i) return;
    const u = document.createElement("ul"); u.className = "suggest"; u.innerHTML = l.map(x => `<li>${esc(x)}</li>`).join(""); u.style.minWidth = i.offsetWidth + "px"; i.after(u); let at = -1;
    const pick = v => { i.value = many ? [...parts.slice(0, -1).map(x => x.trim()), v].join(", ") + ", " : v; u.remove(); i.focus(); };
    u.addEventListener("mousedown", ev => { ev.preventDefault(); if (ev.target.matches("li")) pick(ev.target.textContent); });
    i.onkeydown = ev => { if (!u.isConnected) return; if (ev.key === "ArrowDown" || ev.key === "ArrowUp") { ev.preventDefault(); at = (at + (ev.key === "ArrowDown" ? 1 : -1) + l.length) % l.length; $$("li", u).forEach((x, k) => x.setAttribute("aria-selected", k === at)); } else if (ev.key === "Enter" && at >= 0) { ev.preventDefault(); pick(l[at]); } else if (ev.key === "Escape") u.remove(); };
    i.onblur = () => u.remove();
  }, 180));

  // ---- lists that can be dragged into order, with levels when data-tree is set
  $$("ul[data-order],ul[data-tree]").forEach(u => {
    const tree = "tree" in u.dataset; let d, x0 = 0, start = 0;
    const items = () => $$(":scope>li[draggable]", u), depth = l => +l.dataset.depth || 0, set = (l, n) => { l.dataset.depth = n; l.style.setProperty("--depth", n); };
    const kids = l => { const o = []; for (let n = l.nextElementSibling; n && depth(n) > depth(l); n = n.nextElementSibling) o.push(n); return o; };
    const tidy = () => { let prev = null; items().forEach(l => { const max = prev ? depth(prev) + (prev.dataset.box === "0" ? 0 : 1) : 0; if (depth(l) > max) set(l, max); prev = l; }); };
    const parentOf = l => { for (let n = l.previousElementSibling; n; n = n.previousElementSibling) if (n.dataset.id && depth(n) < depth(l)) return n.dataset.id; return 0; };
    const write = save => {
      if (tree) tidy();
      items().forEach((l, i) => { if (tree) { const h = $(`input[name="t${l.dataset.id}"]`, l); if (h) h.value = i + ":" + parentOf(l); } else { const h = document.getElementsByName(l.dataset.weight)[0]; if (h) h.value = i; } });
      if (save && u.dataset.tree) send(u.dataset.tree, u.dataset.token, items().map(l => ({ id: +l.dataset.id, parent: +parentOf(l) }))).then(() => toast("Order saved"), e => toast(e.message, 1));
    };
    u.addEventListener("dragstart", e => { d = e.target.closest("li[draggable]"); if (!d) return; x0 = e.clientX; start = depth(d); d.classList.add("dragging"); e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", ""); });
    u.addEventListener("dragover", e => {
      if (!d) return; e.preventDefault(); const own = tree ? kids(d) : [], over = items().filter(l => l !== d && !own.includes(l)).find(l => { const r = l.getBoundingClientRect(); return e.clientY < r.top + r.height / 2; });
      if (over) over.before(d, ...own); else u.append(d, ...own);
      if (tree) { const n = Math.max(0, start + Math.round((e.clientX - x0) / 28)), by = n - depth(d); set(d, n); own.forEach(k => set(k, Math.max(n + 1, depth(k) + by))); }
    });
    u.addEventListener("drop", e => e.preventDefault()); u.addEventListener("dragend", () => { if (!d) return; d.classList.remove("dragging"); d = null; write(true); });
    u.addEventListener("keydown", e => {
      const l = e.target.closest("li[draggable]"); if (!l || !e.altKey || !e.key.startsWith("Arrow")) return; e.preventDefault(); const own = tree ? kids(l) : [];
      if (e.key === "ArrowUp" && l.previousElementSibling?.draggable) l.previousElementSibling.before(l, ...own); else if (e.key === "ArrowDown") (own.at(-1) || l).nextElementSibling?.after(l, ...own);
      else if (tree) { const by = e.key === "ArrowRight" ? 1 : e.key === "ArrowLeft" ? -1 : 0; if (by && depth(l) + by >= 0) [l, ...own].forEach(k => set(k, depth(k) + by)); }
      l.focus(); write(true);
    });
    write(false);
  });

  // ---- links open faster: the browser fetches a page when the pointer rests on its link. Links that do something, or download, are left alone.
  if (window.HTMLScriptElement?.supports?.("speculationrules") && !navigator.connection?.saveData) {
    const x = document.createElement("script"), not = ["/user/logout*", "/files/*", "/*export*", "/*download*", "/*.csv*", "/*.sql*", "/*.xml*", "/*/print*", "/pay/*", "/live/*", "/install*", "/*run-cron*"]; x.type = "speculationrules";
    x.textContent = JSON.stringify({ prefetch: [{ where: { and: [{ href_matches: "/*" }, ...not.map(p => ({ not: { href_matches: p } })), { not: { selector_matches: "[target=_blank],[download],[data-confirm]" } }] }, eagerness: "moderate" }] }); document.head.append(x);
  }

  // ---- installer
  // ---- translating what people made: copy the original, or let the browser fill the empty boxes. Nothing is saved until Save is pressed.
  $$("[data-copy-src]").forEach(b => b.addEventListener("click", () => { const t = $("textarea", b.parentNode); if (!t.value.trim() || confirm(b.textContent + "?")) t.value = t.dataset.src; }));
  const tongue = c => ({ "zh-hans": "zh", "zh-hant": "zh-Hant", "zh-hk": "zh-Hant", "pt-br": "pt", "pt-pt": "pt", nb: "no", tl: "fil" }[c] || c.split("-")[0]);
  // Only the words between the tags are translated. The tags, links and code stay as they are.
  const markup = async (src, say) => {
    if (!src.includes("<")) return say(src); const box = document.createElement("template"); box.innerHTML = src; const all = [], w = document.createTreeWalker(box.content, NodeFilter.SHOW_TEXT);
    while (w.nextNode()) if (/\p{L}/u.test(w.currentNode.data) && !w.currentNode.parentElement?.closest("script,style,code,pre")) all.push(w.currentNode);
    for (const n of all) { const [, a, x, z] = n.data.match(/^(\s*)([^]*?)(\s*)$/); n.data = a + await say(x) + z; } return box.innerHTML;
  };
  if ("Translator" in window) $$("[data-tr]").forEach(f => {
    const pair = { sourceLanguage: tongue(f.dataset.trFrom), targetLanguage: tongue(f.dataset.tr) }, b = $("[data-tr-go]", f), say = $("[role=status]", f);
    Translator.availability(pair).then(a => { b.hidden = a === "unavailable"; }).catch(() => { });
    b.addEventListener("click", async () => {
      b.disabled = true;
      try { const t = await Translator.create({ ...pair, monitor: m => m.addEventListener("downloadprogress", e => { say.textContent = `${Math.round(e.loaded * 100)}%`; }) }); for (const i of $$("[data-src]", f)) if (!i.value.trim()) i.value = await markup(i.dataset.src, x => t.translate(x)); say.textContent = "✓"; }
      catch (e) { say.textContent = e.message; } b.disabled = false;
    });
  });
  // Translates everything of the site: in this browser, or round by round on the server. See Core/Cms/AutoTranslate.cs.
  const whole = async ({ langs, token, here, quiet, say = () => { }, stop = () => false }) => {
    const ask = async (what, body) => { const r = await fetch("/admin/config/regional/auto-translate/" + what, { method: "POST", headers: { "Content-Type": "application/json", "X-Token": token }, body: JSON.stringify(body) }), j = await r.json().catch(() => ({})); if (!r.ok) throw new Error(j.error || r.status); return j; };
    const made = {}, by = async (from, to) => made[from + to] ??= await (async () => { const pair = { sourceLanguage: tongue(from), targetLanguage: tongue(to) }, a = await Translator.availability(pair).catch(() => "unavailable"); if (a === "unavailable" || quiet && a !== "available") return null; return Translator.create({ ...pair, monitor: m => m.addEventListener("downloadprogress", e => say(to, `↓ ${Math.round(e.loaded * 100)}%`)) }); })() ?? 0;
    let bad = 0;
    for (const to of langs) {
      const skip = []; let total = 0;
      for (;;) {
        if (stop()) return bad; const r = await ask(here ? "next" : "server", { lang: to, skip, quiet: !!quiet }); total = Math.max(total, r.left); say(to, total ? `${total - r.left} / ${total}` : "✓"); if (here ? !r.jobs.length : r.left <= r.skip.length) { bad += here ? 0 : r.skip.length; if (total) say(to, skip.length || !here && r.skip.length ? "–" : "✓"); break; }
        if (!here) { skip.push(...r.skip); bad += r.skip.length; continue; }
        let n = r.left;
        for (const j of r.jobs) {
          if (stop()) return bad;
          try { const t = await by(j.from, to); if (!t) { if (!quiet) say(to, "This browser doesn't know this language."); skip.push(j.key); bad++; continue; } const words = []; for (const w of j.words) words.push((await t.translate(w)).trim() || w); await ask("save", { id: j.id, words }); say(to, `${total - --n} / ${total}`); }
          catch (e) { if (e.name === "NotAllowedError") throw e; skip.push(j.key); bad++; }
        }
        if (r.jobs.every(j => made[j.from + to] === 0)) break;
      }
    }
    return bad;
  };
  { const box = $("[data-auto]"), note = $("[data-auto-note]"), halt = $("[data-auto-stop]"); let off = false;
    if (box && "Translator" in window) $("[data-auto-go=browser]").hidden = false;
    halt?.addEventListener("click", () => { off = true; halt.disabled = true; });
    $$("[data-auto-go]").forEach(b => b.addEventListener("click", async () => {
      $$("[data-auto-go]").forEach(x => x.disabled = true); halt.hidden = false; note.textContent = "Translating…";
      try { const bad = await whole({ langs: box.dataset.auto.split(","), token: box.dataset.token, here: b.dataset.autoGo === "browser", stop: () => off, say: (l, t) => { const at = $(`[data-at="${l}"]`); if (at) at.textContent = t; } }); if (bad) { note.textContent = `${bad} couldn't be translated.`; halt.hidden = true; $$("[data-auto-go]").forEach(x => x.disabled = false); } else location.reload(); }
      catch (e) { note.textContent = e.message; halt.hidden = true; $$("[data-auto-go]").forEach(x => x.disabled = false); }
    }));
    const bar = $("[data-auto-tr]"); // new and changed texts, quietly, in one window at a time and only with languages the browser has already
    if (bar && !box && "Translator" in window && navigator.locks) setTimeout(() => navigator.locks.request("kc-translate", { ifAvailable: true }, l => l && whole({ langs: bar.dataset.autoTr.split(","), token: bar.dataset.token, here: true, quiet: true }).catch(() => { })), 4000); }
  // Chrome on a computer has a translator of its own. It fills in the texts of the interface that have no translation yet.
  const auto = $("[data-fill]"), fillIn = auto?.closest("[data-fill-lang]"), note = $("[data-fill-note]");
  if (auto && "Translator" in window) {
    const code = fillIn.dataset.fillLang, pair = { sourceLanguage: "en", targetLanguage: tongue(code) };
    Translator.availability(pair).then(a => { auto.hidden = a === "unavailable"; }).catch(() => { });
    auto.addEventListener("click", async () => {
      auto.disabled = true; const at = location.pathname.replace(/\/$/, "") + "/missing?lang=" + encodeURIComponent(code); let n = 0;
      const save = async words => { const r = await fetch(at, { method: "POST", headers: { "Content-Type": "application/json", "X-Token": fillIn.dataset.token }, body: JSON.stringify(words) }); if (!r.ok) throw new Error((await r.json().catch(() => ({}))).error || r.status); };
      try {
        const t = await Translator.create({ ...pair, monitor: m => m.addEventListener("downloadprogress", e => { note.textContent = `${Math.round(e.loaded * 100)}%`; }) }), list = (await (await fetch(at)).json()).filter(x => !x.includes("<"));
        for (let i = 0; i < list.length; i += 40) { const words = {}; for (const x of list.slice(i, i + 40)) { const y = (await t.translate(x)).trim(); if (y) words[x] = y; } await save(words); n += Object.keys(words).length; note.textContent = `${n} / ${list.length}`; }
        location.reload();
      } catch (e) { note.textContent = e.message; auto.disabled = false; }
    });
  }
  $("[data-test-db]")?.addEventListener("click", async e => {
    e.preventDefault(); const b = e.target, f = b.form, d = new URLSearchParams(new FormData(f)); d.set("try", "1"); b.disabled = true; let m = $(".msg", f.parentNode); if (!m) { m = document.createElement("div"); f.before(m); } m.className = "msg"; m.setAttribute("role", "status"); m.textContent = "Checking…";
    try { const r = await fetch(f.action, { method: "POST", headers: { "X-Install": "1", "Content-Type": "application/x-www-form-urlencoded" }, body: d.toString() }), j = await r.json(); m.className = "msg " + (r.ok ? "msg-ok" : "msg-error"); m.textContent = r.ok ? j.good : j.error; } catch { m.className = "msg msg-error"; m.textContent = "The installer didn't answer. Check that the site is still running."; }
    b.disabled = false; m.scrollIntoView({ block: "nearest" });
  });
  { const box = $("[data-install]"); if (box) (async () => {
    const log = $("[data-install-log]", box), title = $("[data-install-title]", box);
    try {
      for (;;) {
        const r = await fetch("/install?step=install", { method: "POST", headers: { "X-Install": "1", "Content-Type": "application/x-www-form-urlencoded" }, body: "" }), j = await r.json(); if (!r.ok) throw new Error(j.error);
        title.textContent = j.title || "Done"; $("[data-install-count]", box).textContent = j.count; const p = Math.round(j.done / j.total * 100); $(".bar-track i", box).style.width = p + "%"; $(".bar-track", box).setAttribute("aria-valuenow", p);
        j.tables.forEach(t => { const li = document.createElement("li"); li.textContent = "CREATE TABLE " + t; log.append(li); }); log.scrollTop = log.scrollHeight; if (j.done >= j.total) break;
      }
      title.textContent = "The database schema is ready."; $("[data-install-next]", box).hidden = false; $("[data-install-next] a", box).focus();
    } catch (e) { title.textContent = e.message; title.className = "req"; }
  })(); }

  // ---- views builder
  $$("[data-chips]").forEach(b => {
    const hid = $("input[type=hidden]", b), box = $(".chosen", b), add = $("select", b); let l = hid.value.split(",").filter(Boolean), from;
    const name = v => [...add.options].find(o => o.value === v)?.textContent || v;
    const draw = () => { hid.value = l.join(","); box.innerHTML = l.map((v, i) => `<span draggable="true" data-i="${i}">${esc(name(v))} <button type="button" data-x="${i}" aria-label="Remove">×</button></span>`).join(""); hid.dispatchEvent(new Event("change", { bubbles: true })); };
    add.addEventListener("change", e => { e.stopPropagation(); if (add.value && !l.includes(add.value)) l.push(add.value); add.value = ""; draw(); });
    box.addEventListener("click", e => { if (e.target.dataset.x) { l.splice(+e.target.dataset.x, 1); draw(); } });
    box.addEventListener("dragstart", e => { from = +e.target.dataset.i; e.dataTransfer.setData("text/plain", ""); }); box.addEventListener("dragover", e => e.preventDefault());
    box.addEventListener("drop", e => { e.preventDefault(); const t = e.target.closest("[data-i]"); if (!t) return; const [m] = l.splice(from, 1); l.splice(+t.dataset.i, 0, m); draw(); }); draw();
  });
  $$("[data-view]").forEach(b => {
    const f = $("form", b), out = $("[data-preview] .card-body", b); let run = 0;
    const draw = wait(async () => { const my = ++run; try { const r = await send(b.dataset.view, f.elements._token.value, new FormData(f)); if (my === run) out.innerHTML = r.html; } catch (e) { out.innerHTML = `<div class="empty">${esc(e.message)}</div>`; } }, 350);
    f.addEventListener("change", async e => {
      if (e.target.name === "source") try { const l = await get(b.dataset.viewFields + encodeURIComponent(e.target.value)); $$("[data-fields]", f).forEach(s => { const v = s.value, first = s.options[0]?.value === "" ? s.options[0].outerHTML : ""; s.innerHTML = first + l.map(x => `<option value="${esc(x.v)}">${esc(x.t)}</option>`).join(""); s.value = v; }); } catch { /* keep the old list */ }
      draw();
    });
    f.addEventListener("input", draw); draw();
  });

  // ---- forms made with the form builder
  $$("form[data-webform]").forEach(f => {
    const rules = JSON.parse(f.dataset.rules || "[]"), calc = JSON.parse(f.dataset.calcRules || "[]"), pages = $$(".wf-page", f), steps = $$(".wf-steps li", f), end = $("[data-submit]", f); let at = 0;
    const vals = k => { const o = []; $$(`[name="w.${k}"]`, f).forEach(x => { if (x.disabled) return; if (x.type === "radio" || x.type === "checkbox") { if (x.checked) o.push(x.value); } else if (x.multiple && x.options) o.push(...[...x.selectedOptions].map(y => y.value)); else if (x.value) o.push(x.value); }); return o; };
    const test = (k, op, v) => {
      const a = vals(k), n = parseFloat(v), L = String(v).toLowerCase();
      switch (op) { case "!=": return !a.some(x => x.toLowerCase() === L); case "~": return a.some(x => x.toLowerCase().includes(L)); case ">": return a.some(x => parseFloat(x) > n); case "<": return a.some(x => parseFloat(x) < n); case "empty": return !a.length; case "filled": return a.length > 0; default: return a.some(x => x.toLowerCase() === L); }
    };
    const work = s => {
      const t = s.match(/[A-Za-z_]\w*|\d+(\.\d+)?|[-+*/()]/g) || []; let i = 0;
      const atom = () => { const x = t[i++]; if (x === "(") { const r = sum(); i++; return r; } if (x === "-") return -atom(); if (/^\d/.test(x)) return +x; return vals(x).reduce((p, q) => p + (parseFloat(q) || 0), 0); };
      const mul = () => { let r = atom(); while (t[i] === "*" || t[i] === "/") { const o = t[i++], b = atom(); r = o === "*" ? r * b : b ? r / b : 0; } return r; };
      const sum = () => { let r = mul(); while (t[i] === "+" || t[i] === "-") { const o = t[i++], b = mul(); r = o === "+" ? r + b : r - b; } return r; };
      try { return Math.round(sum() * 100) / 100; } catch { return 0; }
    };
    const go = () => {
      rules.forEach(r => { const b = $(`[data-key="${r.key}"]`, f); if (!b) return; let ok = test(r.f, r.op, r.v); if (r.f2) { const z = test(r.f2, r.op2, r.v2); ok = r.join === "or" ? ok || z : ok && z; } const show = r.mode === "hide" ? !ok : ok; b.hidden = !show; $$("input,select,textarea", b).forEach(x => x.disabled = !show); });
      calc.forEach(k => { const o = $(`[data-out-key="${k.key}"]`, f); if (o) o.textContent = work(k.formula).toLocaleString(); }); $$("[data-out]", f).forEach(x => x.nextElementSibling.textContent = x.value);
      $$("select,input[value=_other]", f).forEach(x => { const o = x.closest(".field")?.querySelector(".other"); if (o) o.hidden = x.tagName === "SELECT" ? ![...x.selectedOptions].some(y => y.value === "_other") : !x.checked; });
    };
    const page = n => { at = n; pages.forEach((p, i) => p.hidden = i !== n); steps.forEach((s, i) => i === n ? s.setAttribute("aria-current", "step") : s.removeAttribute("aria-current")); if (end) end.hidden = n < pages.length - 1; };
    if (pages.length) {
      const bad = $(".field.bad", f); page(bad ? Math.max(0, pages.indexOf(bad.closest(".wf-page"))) : 0);
      f.addEventListener("click", e => { if (e.target.closest("[data-prev]")) page(at - 1); else if (e.target.closest("[data-next]")) { const wrong = $$("input,select,textarea", pages[at]).find(x => !x.disabled && !x.checkValidity()); if (wrong) wrong.reportValidity(); else { page(at + 1); f.scrollIntoView({ behavior: "smooth" }); } } });
    }
    f.addEventListener("input", go); f.addEventListener("change", go); go();
  });
  $$("[data-sign]").forEach(s => {
    const c = $("canvas", s), g = c.getContext("2d"), h = $("input", s); let on = 0; g.lineWidth = 2.4; g.lineCap = "round"; g.strokeStyle = "#111";
    const p = e => { const r = c.getBoundingClientRect(); return [(e.clientX - r.left) * c.width / r.width, (e.clientY - r.top) * c.height / r.height]; };
    if (h.value.startsWith("data:image/png")) { const i = new Image(); i.onload = () => g.drawImage(i, 0, 0); i.src = h.value; }
    c.addEventListener("pointerdown", e => { on = 1; c.setPointerCapture(e.pointerId); g.beginPath(); g.moveTo(...p(e)); }); c.addEventListener("pointermove", e => { if (on) { g.lineTo(...p(e)); g.stroke(); } });
    c.addEventListener("pointerup", () => { on = 0; h.value = c.toDataURL("image/png"); }); $("button", s).addEventListener("click", () => { g.clearRect(0, 0, c.width, c.height); h.value = ""; });
  });

  // ---- working screens
  document.addEventListener("change", e => {
    const t = e.target; if (t.matches("[data-auto]") && t.form && t.type !== "date" || t.matches("select[data-auto]")) t.form.requestSubmit();
    if (t.matches("[data-check-all]")) { $$("input[name=pick]", t.form || t.closest("table")).forEach(x => x.checked = t.checked); total(t.form); }
    if (t.matches("input[name=pick]")) total(t.form);
  });
  function total(f) { const o = f && $("[data-sum-out]", f); if (o) o.textContent = $$("input[name=pick]:checked", f).reduce((a, x) => a + (+x.dataset.sum || 0), 0).toLocaleString("en-IN", { maximumFractionDigits: 2 }); }
  $$("[data-sum-out]").forEach(o => total(o.closest("form")));
  document.addEventListener("click", e => { const b = e.target.closest("[data-all]"); if (b) $$("input[type=radio]", b.closest("form")).forEach(r => { if (r.value === b.dataset.all) r.checked = true; }); });
  // Live boards fetch themselves again, but never while someone is typing or has a menu open.
  const live = $("main[data-refresh]");
  if (live) setInterval(async () => {
    if (document.hidden || live.contains(document.activeElement) && document.activeElement.matches("input,select,textarea") || $("details[open]", live) || $(".busy", live)) return;
    try { const r = await fetch(location.href); if (!r.ok) return; const m = $("#main", new DOMParser().parseFromString(await r.text(), "text/html")); if (m && !$(".busy", live)) live.innerHTML = m.innerHTML; } catch {}
  }, Math.max(10, +live.dataset.refresh) * 1000);

  // ---- tooltips for charts
  const tip = document.createElement("div"); tip.className = "tip"; tip.hidden = true; document.body.append(tip);
  document.addEventListener("pointermove", e => { const m = e.target.closest?.("[data-tip]"); tip.hidden = !m; if (!m) return; tip.textContent = m.dataset.tip; const w = tip.offsetWidth, x = Math.min(innerWidth - w - 8, Math.max(8, e.clientX - w / 2)); tip.style.transform = `translate(${x}px,${Math.max(8, e.clientY - tip.offsetHeight - 14)}px)`; });

  // ---- linked record picker
  function lookup(box) {
    if (box.dataset.on) return; box.dataset.on = 1;
    const hid = $("input[type=hidden]", box), inp = $("input[type=text]", box), list = document.createElement("ul"); list.className = "options"; list.hidden = true; list.setAttribute("role", "listbox"); box.append(list); let rows = [], at = -1;
    const shut = () => { list.hidden = true; inp.setAttribute("aria-expanded", "false"); };
    const pick = r => { hid.value = r.id; inp.value = r.title; inp.dataset.ok = r.title; shut(); fill(hid, r.data || {}); hid.dispatchEvent(new Event("change", { bubbles: true })); };
    const draw = () => { list.innerHTML = rows.length ? rows.map((r, i) => `<li role="option" data-i="${i}" aria-selected="${i === at}">${esc(r.title)}</li>`).join("") : "<li class=none>No matches</li>"; list.hidden = false; inp.setAttribute("aria-expanded", "true"); };
    const find = wait(async () => { try { rows = await get(`/lookup/${box.dataset.entity}?q=${encodeURIComponent(inp.value === inp.dataset.ok ? "" : inp.value)}`); at = rows.length ? 0 : -1; draw(); } catch { rows = []; draw(); } }, 160);
    inp.dataset.ok = inp.value; inp.addEventListener("focus", find); inp.addEventListener("input", () => { if (!inp.value) { hid.value = ""; hid.dispatchEvent(new Event("change", { bubbles: true })); } find(); });
    inp.addEventListener("keydown", e => { if (list.hidden) return; if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); at = Math.max(0, Math.min(rows.length - 1, at + (e.key === "ArrowDown" ? 1 : -1))); draw(); } else if (e.key === "Enter" && rows[at]) { e.preventDefault(); pick(rows[at]); } else if (e.key === "Escape") shut(); });
    list.addEventListener("mousedown", e => { const li = e.target.closest("[data-i]"); if (li) { e.preventDefault(); pick(rows[+li.dataset.i]); } });
    inp.addEventListener("blur", () => { shut(); if (inp.value !== inp.dataset.ok) { inp.value = hid.value ? inp.dataset.ok : ""; } });
  }
  // Copies values such as price from the chosen record into empty or untouched fields.
  function fill(hid, data) { const form = hid.closest("form"); if (!form) return; $$("[data-from]", form).forEach(i => { const f = i.dataset.from, cut = f.lastIndexOf("."); if (f.slice(0, cut) === hid.name && (!i.value || i.dataset.auto)) { const v = data[f.slice(cut + 1)]; if (v !== undefined) { i.value = v; i.dataset.auto = 1; } } }); }
  $$(".lookup").forEach(lookup); document.addEventListener("input", e => { if (e.target.dataset?.auto && e.isTrusted) delete e.target.dataset.auto; });

  // ---- line items and live totals
  $$("[data-lines]").forEach(fs => {
    const body = $("tbody", fs), tpl = $("template", fs); let n = 1000;
    const add = () => { const t = document.createElement("tbody"); t.innerHTML = tpl.innerHTML.replaceAll("__i__", n++); const tr = t.firstElementChild; body.append(tr); $$(".lookup", tr).forEach(lookup); return tr; };
    $("[data-add]", fs).addEventListener("click", () => $("input:not([type=hidden]),select", add())?.focus());
    fs.addEventListener("click", e => { const b = e.target.closest("[data-remove]"); if (b) { b.closest("tr").remove(); fs.dispatchEvent(new Event("change", { bubbles: true })); } });
    if (!body.children.length) add();
  });
  $$("form[data-entity]").forEach(f => {
    if (!$("[data-calc]", f)) return; let run = 0;
    const go = wait(async () => { const my = ++run, fd = new FormData(f); $$("input[type=file]", f).forEach(i => fd.delete(i.name)); try { const o = await send("/calc/" + f.dataset.entity, fd.get("_token"), fd); if (my !== run) return; $$("[data-calc]", f).forEach(x => { const k = x.dataset.calc; if (o[k] !== undefined) x.textContent = o[k]; }); $$("[data-lines]", f).forEach(fs => { let i = 0; $$("tbody tr", fs).forEach(tr => { const out = $$("[data-calc]", tr), used = $$("input,select,textarea", tr).some(x => x.type !== "hidden" && x.tagName !== "SELECT" && x.type !== "checkbox" && x.value && x.value !== "0"); if (!used) return; out.forEach(x => { const p = x.dataset.calc.split("."), v = o[`L.${p[1]}.#${i}.${p[3]}`]; if (v !== undefined) x.textContent = v; }); i++; }); }); } catch {} }, 280);
    f.addEventListener("input", go); f.addEventListener("change", go);
  });

  // ---- formatted text editor
  // The editor is loaded only on pages that have formatted text.
  let editor; const rich = t => { const src = $("script[src*='_core/karsh.js']")?.getAttribute("src") || "/theme/_core/karsh.js"; editor ||= new Promise((ok, no) => { const s = document.createElement("script"); s.src = src.replace("karsh.js", "editor.js"); s.onload = ok; s.onerror = no; document.head.append(s); }); editor.then(() => { if (!t.closest(".editor")) KarshEditor.make(t); }).catch(() => {}); };
  $$("textarea.rich").forEach(t => rich(t));
  // A text area with a format list gets the editor only for formats that keep HTML.
  $$("textarea[data-rich]").forEach(t => {
    const box = t.parentElement, f = $("[data-format]", box) || $("input[name$='.format'],input[name=format]", box), html = () => !f || /html/.test(f.value);
    const apply = () => { const w = t.closest(".editor"); if (html() && !w) rich(t); else if (!html() && w) { w.before(t); t.hidden = false; w.remove(); } }; apply(); f?.addEventListener("change", apply);
  });

  // ---- drag and drop lists
  function sortable(root, item, zone, done) {
    let d; root.addEventListener("dragstart", e => { d = e.target.closest(item); if (d) { d.classList.add("dragging"); e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", d.dataset.id); } });
    root.addEventListener("dragover", e => { const z = e.target.closest(zone); if (!d || !z) return; e.preventDefault(); const after = $$(item + ":not(.dragging)", z).find(x => { const r = x.getBoundingClientRect(); return r.width > innerWidth / 2 || zone !== ".dash" ? e.clientY < r.top + r.height / 2 : e.clientY < r.bottom && e.clientX < r.left + r.width / 2; }); (z.querySelector("ul") || z).insertBefore(d, after || null); });
    root.addEventListener("drop", e => e.preventDefault()); root.addEventListener("dragend", () => { if (!d) return; const x = d; d.classList.remove("dragging"); d = null; done(x); });
  }
  $$("[data-blocks]").forEach(m => {
    const save = () => { const o = {}; $$("[data-region]", m).forEach(r => o[r.dataset.region] = $$("li", r).map(l => +l.dataset.id)); send(m.dataset.blocks, m.dataset.token, o).then(() => toast("Layout saved"), e => toast(e.message, 1)); };
    sortable(m, "li", "[data-region]", save);
    m.addEventListener("keydown", e => { const li = e.target.closest("li"); if (!li || !e.altKey || !e.key.startsWith("Arrow")) return; e.preventDefault(); const zs = $$("[data-region]", m), z = zs.indexOf(li.closest("[data-region]")); if (e.key === "ArrowUp") li.previousElementSibling?.before(li); else if (e.key === "ArrowDown") li.nextElementSibling?.after(li); else { const to = zs[z + (e.key === "ArrowRight" ? 1 : -1)]; if (to) $("ul", to).append(li); } li.focus(); save(); });
  });
  $$("[data-dash]").forEach(m => sortable(m, ".widget", ".dash", () => send(m.dataset.dash, m.dataset.token, $$(".widget", m).map(w => +w.dataset.id)).then(() => toast("Order saved"), e => toast(e.message, 1))));
  $$("[data-board]").forEach(m => { let from; m.addEventListener("dragstart", e => from = e.target.closest("section")); sortable(m, ".card-mini", "section[data-status]", x => { const s = x.closest("section"); if (s === from) return; const fd = new FormData(); fd.set("status", s.dataset.status); send(`${m.dataset.board}/${x.dataset.id}/status`, m.dataset.token, fd).then(() => { $$("section", m).forEach(c => $("small", $("h3", c)).textContent = $$(".card-mini", c).length); toast("Moved to " + s.dataset.status); }, e => { from.append(x); toast(e.message, 1); }); }); });

  // ---- AI boxes
  const say = (log, html, mine) => { const d = document.createElement("div"); d.className = "ai-msg" + (mine ? " mine" : ""); d.innerHTML = html; log.append(d); d.scrollIntoView({ block: "nearest" }); return d; };
  $$("form.ai-box").forEach(f => f.addEventListener("submit", async e => { e.preventDefault(); const i = f.elements.q, q = i.value.trim(), log = $(".ai-log", f); if (!q) return; say(log, esc(q), 1); i.value = ""; const w = say(log, "Thinking…"); const fd = new FormData(); fd.set("q", q); try { w.innerHTML = (await send(f.dataset.aiUrl || (f.dataset.ai ? `/app/${f.dataset.ai}/ask` : "/ask"), f.elements._token.value, fd)).html; } catch (x) { w.textContent = x.message; w.classList.add("bad"); } }));
  $$("[data-ask-chips] button").forEach(b => b.addEventListener("click", () => { const f = $("form.ai-box"); f.elements.q.value = b.textContent; f.requestSubmit(); }));
  $$("[data-ai-actions]").forEach(a => a.addEventListener("click", async e => { const b = e.target.closest("[data-n]"); if (!b) return; const w = say($(".ai-log", a), "Thinking…"), fd = new FormData(); fd.set("n", b.dataset.n); b.disabled = true; try { w.innerHTML = (await send(a.dataset.aiActions, a.dataset.token, fd)).html; } catch (x) { w.textContent = x.message; w.classList.add("bad"); } b.disabled = false; }));

  // ---- graphic builder
  $$("[data-builder]").forEach(b => {
    const f = $("form", b), out = $("[data-preview]", b), el = n => f.elements[n]; let fields = [], run = 0;
    const show = () => { const api = el("source").value === "API feed", k = f.elements.kind.value, one = k === "Number" || k === "Gauge", sc = k === "Scatter"; $(".src-records", f).hidden = api; $(".src-api", f).hidden = !api; const w = n => el(n).closest(".field"); w("measure").hidden = api || sc; w("value_field").hidden = !api && !sc && el("measure").value === "Count"; w("group_by").hidden = one && !api; w("split_by").hidden = api || one || sc; w("period").hidden = api || one || !fields.find(x => x.v === el("group_by").value)?.d; $("label", w("group_by")).textContent = sc ? "Horizontal axis" : "Group by"; $("label", w("value_field")).textContent = sc ? "Vertical axis" : "Number to measure"; };
    const map = () => { const api = el("source").value === "API feed"; $$("[data-map]", f).forEach(s => { const v = s.value || s.dataset.val, sc = f.elements.kind.value === "Scatter", num = s.name === "value_field" || (sc && s.name === "group_by"); if (api) { if (s.tagName === "SELECT") { const i = document.createElement("input"); i.name = s.name; i.id = s.id; i.dataset.map = ""; i.value = v; i.placeholder = "path.in.item"; s.replaceWith(i); } return; } let sel = s; if (s.tagName === "INPUT") { sel = document.createElement("select"); sel.name = s.name; sel.id = s.id; sel.dataset.map = ""; s.replaceWith(sel); } sel.innerHTML = "<option value=''></option>" + fields.filter(x => num ? x.n : s.name === "date_field" ? x.d && x.v !== "created" : 1).map(x => `<option value="${esc(x.v)}"${x.v === v ? " selected" : ""}>${esc(x.l)}</option>`).join(""); }); show(); };
    const load = async () => { fields = []; if (el("source").value !== "API feed" && el("entity").value) try { fields = (await get(b.dataset.fields + el("entity").value)).group; } catch {} map(); draw(); };
    const draw = wait(async () => { const my = ++run; try { const r = await send(b.dataset.builder, f.elements._token.value, new FormData(f)); if (my === run) out.innerHTML = r.html; } catch (e) { if (my === run) out.innerHTML = `<div class="empty">${esc(e.message)}</div>`; } }, 250);
    f.addEventListener("change", e => ["entity", "source"].includes(e.target.name) ? load() : (e.target.name === "kind" ? map() : show(), draw())); f.addEventListener("input", e => { if (e.target.matches("input[type=text],input[type=number]")) draw(); }); load();
  });

  // ---- Razorpay
  const rz = $("#rzp"); if (rz) { const open = () => { if (!window.Razorpay) { toast("The payment window couldn't load. Check your connection and reload.", 1); return; } new Razorpay({ ...JSON.parse(rz.dataset.options), handler: r => { for (const k of ["razorpay_order_id", "razorpay_payment_id", "razorpay_signature"]) rz.elements[k].value = r[k]; rz.submit(); } }).open(); }; $("button", rz).addEventListener("click", open); addEventListener("load", open); }

  // ---- till
  if (document.body.dataset.till) {
    const B = document.body, base = B.dataset.till, sym = B.dataset.symbol, grid = $(".till-grid"), q = $("#till-q"), ul = $(".till-cart ul"), pay = $("#till-pay"), cart = new Map(); let cat = "", items = [];
    const m = n => sym + n.toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 }), v = n => $(`[name=${n}]`)?.value || "";
    const total = () => Math.max(0, [...cart.values()].reduce((s, i) => s + i.price * i.qty, 0) - (+v("discount") || 0));
    const draw = () => { ul.innerHTML = [...cart.values()].map(i => `<li><span><b>${esc(i.name)}</b><small>${m(i.price)}</small></span><span class="qty"><button data-d="-1" data-id="${i.id}" aria-label="Less">−</button><input type="number" min="0" step="any" value="${i.qty}" data-id="${i.id}" aria-label="Quantity"><button data-d="1" data-id="${i.id}" aria-label="More">+</button></span><b>${m(i.price * i.qty)}</b></li>`).join("") || "<li class=none>Tap an item or scan it</li>"; const t = total(); $("#till-total").textContent = m(t); pay.disabled = !cart.size; const g = +v("given"), ch = $(".till-change"); $(".cash").hidden = v("method") !== "Cash"; ch.hidden = !(v("method") === "Cash" && g > 0); $("b", ch).textContent = g >= t ? m(g - t) : m(t - g) + " short"; };
    const add = i => { const c = cart.get(i.id) || { ...i, qty: 0 }; if (i.stock <= c.qty) toast(`${i.name}: only ${i.stock} in stock`, 1); else { c.qty++; cart.set(i.id, c); } draw(); };
    const load = async enter => { try { const r = await get(`${base}/items?q=${encodeURIComponent(q.value)}&cat=${cat}`); if (r.exact && enter) { add(r.items[0]); q.value = ""; return load(); } items = r.items; grid.innerHTML = items.map((i, n) => `<button data-n="${n}"${i.stock <= 0 ? " disabled" : ""}>${i.image ? `<img src="${esc(i.image)}" alt="">` : ""}<b>${esc(i.name)}</b><span>${m(i.price)}</span><small>${i.stock} left</small></button>`).join("") || "<p class=none>Nothing found</p>"; } catch { toast("Items couldn't be loaded.", 1); } };
    q.addEventListener("input", wait(() => load(), 200)); q.addEventListener("keydown", e => { if (e.key === "Enter") { e.preventDefault(); load(true); } });
    grid.addEventListener("click", e => { const b = e.target.closest("[data-n]"); if (b) add(items[+b.dataset.n]); }); $(".chips").addEventListener("click", e => { const b = e.target.closest("[data-cat]"); if (!b) return; cat = b.dataset.cat; $$(".chips button").forEach(x => x.setAttribute("aria-pressed", x === b)); load(); });
    ul.addEventListener("click", e => { const b = e.target.closest("[data-d]"); if (!b) return; const c = cart.get(+b.dataset.id); if (+b.dataset.d > 0) add(c); else { c.qty--; if (c.qty <= 0) cart.delete(c.id); draw(); } }); ul.addEventListener("change", e => { const c = cart.get(+e.target.dataset.id); if (!c) return; c.qty = Math.min(+e.target.value || 0, c.stock); if (c.qty <= 0) cart.delete(c.id); draw(); }); $(".till-form").addEventListener("input", draw);
    $("#till-clear").addEventListener("click", () => { cart.clear(); draw(); });
    $("#till-hold").addEventListener("click", async () => { if (!cart.size) return toast("Add an item first.", 1); const name = prompt("Customer name or note"); if (name === null) return; try { await send(base + "/hold", B.dataset.token, { name, total: total(), items: [...cart.values()].map(i => ({ id: i.id, qty: i.qty })) }); cart.clear(); draw(); toast("Bill held"); } catch (e) { toast(e.message, 1); } });
    $("#till-held").addEventListener("click", async () => { const l = await get(base + "/held"); if (!l.length) return toast("No bills on hold"); const d = document.createElement("dialog"); d.className = "held"; d.innerHTML = l.map(h => `<button class="btn" data-id="${h.id}"><b>${esc(h.name)}</b> ${m(+h.total)}</button>`).join("") + '<button class="btn" data-x>Close</button>'; document.body.append(d); d.showModal(); d.addEventListener("click", async e => { const b = e.target.closest("button"); if (!b) return; if (b.dataset.id) { if (cart.size && !confirm("This replaces the current sale. Continue?")) return; try { const r = await send(`${base}/held/${b.dataset.id}/take`, B.dataset.token, {}); cart.clear(); r.items.forEach(i => cart.set(i.id, i)); draw(); } catch (e) { toast(e.message, 1); } } d.close(); d.remove(); }); });
    pay.addEventListener("click", async () => { pay.disabled = true; try { const r = await send(base + "/sale", B.dataset.token, { items: [...cart.values()].map(i => ({ id: i.id, qty: i.qty })), customer: v("customer"), discount: v("discount"), method: v("method"), table_no: v("table_no"), gift: v("gift") }); cart.clear(); $("[name=gift]").value = ""; $("[name=discount]").value = 0; $("[name=given]").value = ""; $("[name=customer]").value = ""; $(".till-form .lookup input[type=text]").value = ""; draw(); load(); toast(r.gift > 0 ? `${r.number}: gift card paid ${m(+r.gift)}, collect ${m(r.total - r.gift)}` : `${r.number} saved: ${m(+r.total)}`); window.open(r.print, "receipt", "width=420,height=640"); } catch (e) { toast(e.message, 1); pay.disabled = false; } q.focus(); });
    draw(); load();
  }

  // ---- chat
  document.addEventListener("change", e => { const s = e.target; if (s.matches("[data-quick]") && s.value) { const i = s.form.elements.body; i.value = s.value; s.value = ""; i.focus(); } });
  const socket = (room, on) => { let ws, dead, tries = 0; const go = () => { ws = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/ws?room=${room}`); ws.onopen = () => tries = 0; ws.onmessage = e => on(JSON.parse(e.data)); ws.onclose = () => { if (!dead) setTimeout(go, Math.min(15000, 800 * 2 ** tries++)); }; }; go(); addEventListener("pagehide", () => { dead = 1; ws.close(); }); return o => ws.readyState === 1 && ws.send(JSON.stringify(o)); };
  $$("[data-chat]").forEach(r => {
    const log = $(".chat-log", r), f = $(".chat-send", r), end = () => log.scrollTop = log.scrollHeight; end();
    socket("chat-" + r.dataset.chat, m => { if (m.t !== "msg") return; log.insertAdjacentHTML("beforeend", m.html); if (m.uid == r.dataset.me) log.lastElementChild.classList.add("mine"); end(); if (document.hidden && m.uid != r.dataset.me) document.title = "● " + document.title.replace(/^● /, ""); });
    document.addEventListener("visibilitychange", () => { if (!document.hidden) document.title = document.title.replace(/^● /, ""); });
    const go = async () => { const fd = new FormData(f); if (!fd.get("body").trim() && !fd.get("file")?.size) return; const old = f.elements.body.value; f.elements.body.value = ""; try { await send(f.getAttribute("action"), fd.get("_token"), fd); f.elements.file.value = ""; } catch (e) { f.elements.body.value = old; toast(e.message, 1); } }; f.addEventListener("submit", e => { e.preventDefault(); go(); }); f.elements.file.addEventListener("change", go);
  });

  // ---- video meetings: each browser connects straight to every other one
  $$("[data-meet]").forEach(async r => {
    const stage = $(".stage", r), log = $(".chat-log", r), ice = JSON.parse(r.dataset.ice), talk = r.dataset.send === "1", pcs = new Map(); let local = new MediaStream(), shared, rec, tx = () => {};
    const tile = (id, name, stream, me) => { let t = $(`[data-peer="${id}"]`, stage); if (!t) { t = document.createElement("figure"); t.dataset.peer = id; t.innerHTML = `<video autoplay playsinline${me ? " muted" : ""}></video><figcaption>${esc(name)}</figcaption>`; stage.append(t); } if (stream) $("video", t).srcObject = stream; return t; };
    if (talk) { try { local = await navigator.mediaDevices.getUserMedia({ video: { width: 960 }, audio: { echoCancellation: true } }); } catch { try { local = await navigator.mediaDevices.getUserMedia({ audio: true }); toast("No camera found. Joining with sound only."); } catch { toast("Allow the camera and microphone in your browser to be seen and heard.", 1); } } tile("me", "You", local, 1); }
    const peer = (id, name, start) => {
      if (pcs.has(id)) return pcs.get(id); const pc = new RTCPeerConnection({ iceServers: ice }); const p = { pc, name, queue: [] }; pcs.set(id, p); tile(id, name);
      local.getTracks().forEach(t => pc.addTrack(shared && t.kind === "video" ? shared : t, local)); if (!talk || !local.getTracks().length) { if (start) { pc.addTransceiver("video", { direction: "recvonly" }); pc.addTransceiver("audio", { direction: "recvonly" }); } }
      pc.onicecandidate = e => e.candidate && tx({ t: "signal", to: id, data: { ice: e.candidate } }); pc.ontrack = e => tile(id, name, e.streams[0]); pc.onconnectionstatechange = () => { if (pc.connectionState === "failed") pc.restartIce?.(); };
      if (start) pc.onnegotiationneeded = async () => { await pc.setLocalDescription(); tx({ t: "signal", to: id, data: { sdp: pc.localDescription } }); }; return p;
    };
    const drop = id => { pcs.get(id)?.pc.close(); pcs.delete(id); $(`[data-peer="${id}"]`, stage)?.remove(); };
    tx = socket("meet-" + r.dataset.meet, async m => {
      if (m.t === "hello") { [...pcs.keys()].forEach(drop); m.peers.forEach(p => peer(p.id, p.name, true)); }
      else if (m.t === "leave") drop(m.id);
      else if (m.t === "say") { log.insertAdjacentHTML("beforeend", `<div class="bubble"><small>${esc(m.name)}</small><p>${esc(m.text)}</p></div>`); log.scrollTop = log.scrollHeight; }
      else if (m.t === "signal") { const p = peer(m.from, m.name, false), pc = p.pc; try { if (m.data.sdp) { await pc.setRemoteDescription(m.data.sdp); for (const c of p.queue.splice(0)) await pc.addIceCandidate(c); if (m.data.sdp.type === "offer") { await pc.setLocalDescription(); tx({ t: "signal", to: m.from, data: { sdp: pc.localDescription } }); } } else if (pc.remoteDescription) await pc.addIceCandidate(m.data.ice); else p.queue.push(m.data.ice); } catch (e) { console.warn("meeting signal", e); } }
    });
    const f = $(".chat-send", r); f.addEventListener("submit", e => { e.preventDefault(); const i = f.elements.body; if (i.value.trim()) tx({ t: "say", text: i.value }); i.value = ""; });
    const swap = t => pcs.forEach(p => p.pc.getSenders().find(s => s.track?.kind === "video")?.replaceTrack(t));
    $(".meet-bar", r).addEventListener("click", async e => {
      const b = e.target.closest("[data-act]"); if (!b) return; const a = b.dataset.act;
      if (a === "mic") { const t = local.getAudioTracks()[0]; if (t) { t.enabled = !t.enabled; b.textContent = t.enabled ? "Mute" : "Unmute"; } }
      if (a === "cam") { const t = local.getVideoTracks()[0]; if (t) { t.enabled = !t.enabled; b.textContent = t.enabled ? "Camera off" : "Camera on"; } }
      if (a === "link") { try { await navigator.clipboard.writeText(location.href); toast("Link copied"); } catch { prompt("Copy this link", location.href); } }
      if (a === "screen") { if (shared) { shared.stop(); shared.onended?.(); return; } try { shared = (await navigator.mediaDevices.getDisplayMedia({ video: true })).getVideoTracks()[0]; } catch { return; } swap(shared); $("video", tile("me", "You")).srcObject = new MediaStream([shared]); b.textContent = "Stop sharing"; shared.onended = () => { shared = null; swap(local.getVideoTracks()[0] || null); $("video", tile("me", "You")).srcObject = local; b.textContent = "Share screen"; }; }
      if (a === "record") { if (rec) { rec.stop(); return; } try { const s = await navigator.mediaDevices.getDisplayMedia({ video: true, audio: true, preferCurrentTab: true }), parts = []; rec = new MediaRecorder(s); rec.ondataavailable = x => parts.push(x.data); rec.onstop = () => { s.getTracks().forEach(t => t.stop()); rec = null; b.textContent = "Record"; const l = document.createElement("a"); l.href = URL.createObjectURL(new Blob(parts, { type: "video/webm" })); l.download = "meeting.webm"; l.click(); }; rec.start(); b.textContent = "Stop recording"; } catch {} }
    });
  });
})();
