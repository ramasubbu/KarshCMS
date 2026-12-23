window.parlourHtmlEditor = {
    clean(html) {
        const template = document.createElement("template");
        template.innerHTML = html || "";
        template.content.querySelectorAll("script, iframe, object, embed").forEach(node => node.remove());
        return template.innerHTML;
    },
    initialize(id, html, dotnet) {
        const editor = document.getElementById(id);
        if (!editor) return false;
        if (editor.dataset.ready === "true") return true;
        editor.innerHTML = this.clean(html);
        editor.dataset.ready = "true";
        let updateTimer;
        editor.addEventListener("input", () => {
            clearTimeout(updateTimer);
            updateTimer = setTimeout(() => dotnet.invokeMethodAsync("ReceiveVisualHtmlAsync", this.clean(editor.innerHTML)), 180);
        });
        return true;
    },
    setContent(id, html) {
        const editor = document.getElementById(id);
        if (editor) editor.innerHTML = this.clean(html);
    },
    getContent(id) {
        const editor = document.getElementById(id);
        return editor ? this.clean(editor.innerHTML) : "";
    },
    execute(id, tool) {
        const editor = document.getElementById(id);
        if (!editor) return;
        editor.focus();
        const commands = {
            "Bold": ["bold"], "Italic": ["italic"], "Underline": ["underline"],
            "Strikethrough": ["strikeThrough"], "Bulleted list": ["insertUnorderedList"],
            "Numbered list": ["insertOrderedList"], "Undo": ["undo"], "Redo": ["redo"],
            "Clear formatting": ["removeFormat"], "Align left": ["justifyLeft"],
            "Align center": ["justifyCenter"], "Align right": ["justifyRight"],
            "Align justified": ["justifyFull"], "Horizontal rule": ["insertHorizontalRule"]
        };
        if (commands[tool]) {
            if (tool.startsWith("Heading ")) document.execCommand("formatBlock", false, tool.toLowerCase().replace(" ", ""));
            else if (tool === "Paragraph") document.execCommand("formatBlock", false, "p");
            else if (tool === "Block quote") document.execCommand("formatBlock", false, "blockquote");
            else document.execCommand(commands[tool][0], false);
        } else if (tool.startsWith("Heading ")) {
            document.execCommand("formatBlock", false, tool.toLowerCase().replace(" ", ""));
        } else if (tool === "Paragraph") {
            document.execCommand("formatBlock", false, "p");
        } else if (tool === "Block quote") {
            document.execCommand("formatBlock", false, "blockquote");
        } else if (tool === "Link") {
            const href = prompt("Enter the link address", "https://");
            if (href) document.execCommand("createLink", false, href);
        } else if (tool === "Image") {
            const src = prompt("Enter an image URL or use Upload image below");
            if (src) document.execCommand("insertImage", false, src);
        }
        editor.dispatchEvent(new Event("input", { bubbles: true }));
    }
};

window.parlourAdminIcons = {
    initialize(selector) {
        const root = document.querySelector(selector);
        if (!root || root.dataset.adminIconsReady === "true") return;
        root.dataset.adminIconsReady = "true";
        const apply = (container) => {
            container.querySelectorAll("button:not(.html-editor-toolbar button)").forEach(button => {
                if (button.dataset.iconified === "true" || button.querySelector("svg")) return;
                const label = `${button.getAttribute("aria-label") || ""} ${button.title || ""} ${button.innerText || ""}`.trim().toLowerCase();
                let path = "<path d=\"M5 12h14m-6-6 6 6-6 6\"/>";
                if (/close|cancel|dismiss|remove|delete|deactivate|sign out|logout/.test(label)) path = "<path d=\"m6 6 12 12M18 6 6 18\"/>";
                else if (/edit|pencil/.test(label)) path = "<path d=\"M12 20h9\"/><path d=\"M16.5 3.5a2.1 2.1 0 0 1 3 3L8 18l-4 1 1-4Z\"/>";
                else if (/save|submit|upload|send|approve|activate/.test(label)) path = "<path d=\"M5 12 10 17 20 7\"/>";
                else if (/add|new|create|gallery image/.test(label)) path = "<path d=\"M12 5v14M5 12h14\"/>";
                else if (/previous/.test(label)) path = "<path d=\"m15 18-6-6 6-6\"/>";
                else if (/next/.test(label)) path = "<path d=\"m9 18 6-6-6-6\"/>";
                else if (/search|filter/.test(label)) path = "<circle cx=\"10.8\" cy=\"10.8\" r=\"6.5\"/><path d=\"m16 16 4 4\"/>";
                const icon = document.createElementNS("http://www.w3.org/2000/svg", "svg");
                icon.setAttribute("viewBox", "0 0 24 24");
                icon.setAttribute("aria-hidden", "true");
                icon.setAttribute("focusable", "false");
                icon.innerHTML = path;
                button.prepend(icon);
                button.classList.add("admin-icon-button");
                button.dataset.iconified = "true";
            });
        };
        apply(root);
        new MutationObserver(records => records.forEach(record => record.addedNodes.forEach(node => {
            if (node.nodeType === Node.ELEMENT_NODE) {
                if (node.matches?.("button")) apply(node.parentElement || root);
                else apply(node);
            }
        }))).observe(root, { childList: true, subtree: true });
    }
};
