# Complete applications inside KarshCMS

A module describes tables, rules and reports. A complete application also has its own pages, services and styles.
Each one is in `modules/{module}/app` as a normal Razor project, so the web site and the phone and desktop app run the same pages.

* It opens at `/apps/{module}`. In the phone and desktop app it opens in its own window.
* People sign in once, with their KarshCMS account. The roles of the product decide what they may do.
* Turning the module off closes the application and hides its links. Its tables stay.
* The CMS's own lists and reports of the same records are at `/app/{module}?view=records`.

## Add an application

1. Put its pages in `modules/{module}/app` and reference `KarshCMS.Shared.csproj`.
2. Write a class that inherits `ProductApp` and a small page that uses `ProductShell`. `modules/karsh_crm/app/Cms` is a short example.
3. Write links without a leading slash (`href="leads"`), because the application doesn't start at the root of the site.
4. Add the project to `modules/products.props` and the class to `modules/ProductList.cs`.
5. Put `home = /apps/{module}` in the `.info` file.

## The same on every platform

Pages, services, sign-in rules and browser helpers are all in `KarshCMS.Shared`. The web and MAUI projects only open the window. Change these once and every platform follows:

| In `KarshCMS.Shared` | What it decides |
|---|---|
| `Core/Products/ProductGate.cs` | Who may open an application: visitors, people without a role, products that are turned off |
| `Core/Products/ProductShell.razor`, `ProductWindow.razor` | The page around an application on the web, and in the app |
| `wwwroot/product.css`, `wwwroot/product.js` | The opening and error messages; downloads and printing in the app |
| `Pages/*.razor` | Your own Blazor pages. An `@page` address wins over the CMS on the web and in the app |

Never put a page or a rule in `KarshCMS.Web` or `KarshCMS`. A page there is missing on the other platforms.

On Android, iOS and Mac a page can't save or print by itself. Inside an application, a download or a print is handed to the app, which offers to save or share the file. Something to print is given as an HTML file with its styles inside.
