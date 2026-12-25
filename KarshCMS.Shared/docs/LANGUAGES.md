# Languages

The language is chosen on the **Choose language** page of the installer. The rest of the installer and the whole site then use it: menus, pages, forms, messages, dates, and the complete applications. Arabic, Persian, Urdu, Hebrew and other right-to-left languages turn the page around. The web site and the phone and desktop app use the same files.

More languages: **Configuration > Languages > Add language**. People choose their own under **My account** when that is allowed under **Detection and selection**.

## Change the language of everything

**Configuration > Site language**, or the globe in the black bar at the top. Choose a language and press **Change language**: the web site, the administration pages and the apps follow at once. When people may choose their own language, tick **Use it for everyone** to end that. Nothing that people wrote is changed, so you can always change back.

## Several languages on one site

1. Open **Configuration > Languages > Add languages** and tick every language you want. The installer has the same list under **Add more languages**. They are turned on for the web site, the administration pages and every application at once, and a language switcher is put in the header.
2. Press the button on **Configuration > Translate automatically**, or translate by hand: open **Configuration > Translate content**. It has a tab for each kind of text and shows what is done per language.
3. Add the **Language switcher** to the site: as a component in the web editor (group Menus; drop-down, links or buttons), or as a block under **Structure > Blocks**.

It works as in Drupal 7:

- **Content**: every language has a page of its own with its own text, pictures and address. The pages belong together (`tnid`), and the switcher leads from one to the other. Content from before the second language must be told its language once, on the first tab.
- **Taxonomy, menus, blocks and components, views, content types, fields, forms and the site name**: the original stays, and each language gets a translation beside it (table `i18n_string`). Many of these pages have a **Translate** tab too.

Lists show the version in the visitor's language. Content without that version is shown in the original language, so nothing is missing. A view can show every language instead. When an original is changed, its translation must be checked again. The web editor always shows the original texts.

Every page has the language code in its address, such as `/hi/about`. The default language has no code. The black bar and the applications have a switcher too; an application opens in the language of the last page.

## Translate automatically

**Configuration > Translate automatically** makes the same content in every language: pages, taxonomy, menus, blocks, components, views, forms, public records of the applications, and the program's own texts. It shows what is left for each language. Three things can do the work:

- **This browser**: Chrome or Edge on a computer, free. Keep the page open.
- **A translation server** that works like LibreTranslate, such as your own.
- **An AI key** (Configuration). The service charges for it.

A server or an AI key also works from the phone and desktop app, and without an open page.

Tick **Translate new and changed content automatically** to keep all languages up to date. What a person translated or corrected is never overwritten. Tags, links, code and replacements such as `[site:name]` are never sent, so they can't be damaged. Polls and forum topics are not copied. A content type with an approval workflow starts its translations in the first state.

The code is in `Core/Cms/AutoTranslate.cs`.

## Where the words come from

A later one wins:

1. `KarshCMS.Shared/languages/{code}.json`: words that come with the program.
2. `sites/_languages/{code}.json`: the translation of Drupal 7 by its volunteers. It is fetched from ftp.drupal.org when a language is chosen. Without internet this is skipped.
3. The site's own translations, under **Configuration > Translate interface**.

A text without a translation stays in English. **Translate interface** shows how many are done and fills in the rest:

- **Get Drupal's translations** fetches step 2 again.
- **Translate in this browser** uses the translator inside Chrome or Edge on a computer. It is free and works on that computer. It appears only when the browser knows the language.
- **Translate with AI** needs an AI key. Press it again until everything is done: it takes 400 texts at a time.

Machine translations can be wrong. Read the important pages, and correct texts in the list.

## For developers

- `languages/languages.txt` lists every language: code, English name, own name, `rtl`, and its place among the most spoken.
- `languages/strings.json` lists the English texts of the CMS and the applications. Texts of modules are read from the modules themselves.
- Write `c.T("Text")` in pages. Text that was written without it is still translated when the whole text is known (`Core/Engine/Locale.cs`, and `themes/_core/translate.js` for text that appears later).
- Text directly in a table cell or an article is what people entered, so it is not translated. Put `translate="no"` around anything else that must stay as it is.
- Stored values, such as the status of a record, stay in English in the database.
