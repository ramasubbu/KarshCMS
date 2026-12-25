# Languages

The language is chosen on the **Choose language** page of the installer. The rest of the installer and the whole site then use it: menus, pages, forms, messages, dates, and the complete applications. Arabic, Persian, Urdu, Hebrew and other right-to-left languages turn the page around. The web site and the phone and desktop app use the same files.

More languages: **Configuration > Languages > Add language**. People choose their own under **My account** when that is allowed under **Detection and selection**.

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
