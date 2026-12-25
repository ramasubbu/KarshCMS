# KarshCMS

A Drupal 7 style content management system and business app platform. Everything (pages, admin, apps, modules, themes, REST API) is in `KarshCMS.Shared`. Two thin hosts run it:

- `KarshCMS.Web` serves it as a website.
- `KarshCMS` (MAUI) runs it inside the Windows, Android, iOS and Mac app, with its own database on the device. It never asks for an address.

## Start

1. Open `KarshCMS.slnx` in Visual Studio, right-click **KarshCMS.Web**, choose **Set as Startup Project** and press F5. Or run `.\install.ps1`.
2. Fill in the installer at `http://localhost:5263/install`. SQLite needs no setup. SQL Server, MySQL and PostgreSQL also work.
3. Sign in. Add Razorpay, SMTP and AI keys under **Configuration**, or per app under that app's **Settings**.

The app: set **KarshCMS** as the startup project and press F5. By default it has its own data. To make it show the data of a website instead, give the site its own app: see **Several sites** below.

## Several sites

One server holds every site, and each site can have its own app. `add-site shop "My Shop"` makes a site and its app, and `build-app shop run` opens the app. `site1` and `site2` are set up this way. Everything about it is in `KarshCMS.Shared/docs/MULTISITE.md`.

## Where things are

| Folder | Holds |
|---|---|
| `KarshCMS.Shared/Core/Engine` | Database layer, records, formulas, rules, themes, blocks, charts, installer |
| `KarshCMS.Shared/Core/Cms` | Content, fields, users, permissions, menus, forms, views, configuration |
| `KarshCMS.Shared/Core/Pages` | Installer, admin, apps, shop, till, books, chat, meetings, feed, notebook, API |
| `KarshCMS.Shared/Core/Http` | Requests and responses, and the server inside the app |
| `KarshCMS.Shared/modules` | One text file per app. See `docs/MODULES.md` to write your own. |
| `KarshCMS.Shared/languages` | Every language and its words. See `docs/LANGUAGES.md`. |
| `KarshCMS.Shared/themes` | Built-in themes. Uploaded ones go in `sites/<site>/themes`. |
| `KarshCMS.Shared/sites` | Every site described once, for the web server and the apps. See `docs/MULTISITE.md`. |
| `KarshCMS.Web/sites` | Settings, database, uploads and keys each website made while running. Not in Git. Back this up. |

`sites/_keys` unlocks the saved secrets. Without it, saved passwords and API keys must be typed again.

## Before going live

- Serve it over https, and set **Public address** in Configuration.
- Behind a proxy on another machine, add its address to `KnownProxies` in `Program.cs`.
- Video meetings outside one network need a TURN server. Set the `ice_servers` variable.
- Point Razorpay's webhook at `/pay/webhook` and save its secret.

## Licence

Karsh CMS is open source under the [MIT License](LICENSE.md), free for personal and commercial use. Outside software is listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
