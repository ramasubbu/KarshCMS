# The web editor

Open any page of the site and choose **Edit page** in the toolbar. Drag components onto the page, click anything to change it, and double-click a text to type on the page. Nothing reaches visitors until **Publish**.

| Part | What it does |
|---|---|
| Add | Columns, ready-made components, your own components, and every view, form, menu, report, dashboard and record list of the site |
| Settings | Content, Style (colours, spacing, width, animation, hide on phones) and Visibility (pages, roles, languages) |
| Layers | Everything on the page by region |
| Page | New page from a starter layout, other pages, theme, discard |

Undo, redo and drafts are kept for each person. **Earlier versions** keeps the last 30 publishings.

Permissions: *Edit pages with the web editor* and *Create, change and import components*. Give the second one only to people you trust: components can contain JavaScript.

## Components

Built-in ones are in `modules/core/web_editor/components/{name}`: `{name}.info` (name, group, icon, fields, example values), `{name}.tpl.html` and `{name}.css`, with `{name}.js` if it needs one. Add a folder to add a component. People make their own under **Structure > Components**.

Lists can be filled from content or records: choose the source and match the fields in the Settings tab.

## Tables

`component`, `layout_draft` and `layout_revision`, and the columns `parent`, `slot`, `data` and `look` of `sys_block`.
