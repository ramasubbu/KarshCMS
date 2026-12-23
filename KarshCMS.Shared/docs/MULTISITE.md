# Several sites from one source

Every site (tenant) is described once, in `KarshCMS.Shared/sites/{name}`. The web server and the apps read the same folder:

- **Web:** one server answers for every site by its address. It creates a site that is described but doesn't exist yet.
- **Apps with a server address:** each site can have its own app, which opens that site on the server.
- **Apps without a server address:** the CMS runs in the app with all sites on the device. The app asks once which site to open, and **Switch site** in the toolbar changes it.

Each site has its own tables, people, modules, theme and uploads. A login for one site never works on another.

| Place | Holds |
|---|---|
| `KarshCMS.Shared/sites/{name}/site.json` | Name, domains, table prefix, theme and modules for the server; `server` (for trying out), `live` (for the stores), `start` and `color` for the app. No passwords. |
| `KarshCMS.Shared/sites/{name}/app.props` | App name, app ID, version and colour for building the app. |
| `KarshCMS.Shared/sites/{name}/icon.svg`, `splash.svg` | Optional. The site's own picture for the icon and opening screen. |
| `KarshCMS.Web/sites/{address}/settings.json` | Written by the CMS when the site is created. The connection is encrypted. |
| `KarshCMS.Web/sites/{address}/schema/{date}.sql` | Every table change the CMS made for this site on that day, as a script. |
| `KarshCMS.Web/sites/{address}/setup.log` | Whether the site was created, and why not. |

## Modules and themes of one site, or of all

| Folder | Who has it |
|---|---|
| `KarshCMS.Shared/modules`, `KarshCMS.Shared/themes` | Every site |
| `KarshCMS.Shared/sites/default/modules`, `.../themes` | Every site |
| `KarshCMS.Shared/sites/site1/modules`, `.../themes` | Only site1 |

A theme or module that is made in the browser is kept in `KarshCMS.Web/sites/{address}` and follows the same rule: made on the default site, every site can use it; made on another site, only that site can. When the same name is in two folders, the site's own one is used. Being available doesn't turn a module on: each site chooses its own on its Modules page.

`site1` comes with the theme `site1_theme` and the module `site1_feedback`, `site2` with `site2_theme` and `site2_visitors`, as examples.

## Add a site

    add-site shop "My Shop" -Domains shop.example.com -Color "#7c3aed" -Modules ecommerce

The running server creates it within a minute at `http://shop.localhost:5263`. It uses the main site's database with the prefix `shop_`, and the main site's administrator can log in with the same password. The password is copied once; changing it on one site doesn't change the other. `-Database sqlite` gives it a database file of its own. A site with a separate MySQL, PostgreSQL or SQL Server database is added under **Sites > Add site**.

## Put a site on its domain

1. Point the domain at the server and give the server a certificate for it.
2. Add the domain to `domains` in the site's `site.json`. The server notices within a minute. `localhost` keeps working. On a published server put the same `site.json` in `sites/{address}`, or publish again.
3. Put `https://` and the domain in `live` in the same file.

## Build a site's app

    build-app shop run            Windows, for a try
    build-app shop run-android    connected phone or emulator
    build-app shop windows        dist\shop\windows
    build-app shop android        dist\shop\android
    pwsh build-app.ps1 shop ios   on a Mac; also: mac

The stores need your own signing key or Apple account. Pressing F5 in Visual Studio builds the general app: all sites on the device.

The folder `KarshCMS.Web/sites` stays with the web server on purpose. It holds what is created while running: encrypted connections, uploads and keys. These must not go into an app.

Never put a database password in an app. Back up `KarshCMS.Web/sites`, including `_keys`, together with the databases.
