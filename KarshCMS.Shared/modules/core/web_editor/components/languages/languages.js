const d = el.querySelector("details"); if (!d) return;
document.addEventListener("click", e => { if (!d.contains(e.target)) d.open = false; });
d.addEventListener("keydown", e => { if (e.key === "Escape") { d.open = false; d.querySelector("summary").focus(); } });
