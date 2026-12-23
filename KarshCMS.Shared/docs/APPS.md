# Complete applications inside KarshCMS

A module describes tables, rules and reports. A complete application also has its own pages, services and styles.
Each one is in `modules/apps/{Project}` as a normal Razor project, so the web site and the phone and desktop app run the same pages.

* It opens at `/apps/{module}`. In the phone and desktop app it opens in its own window.
* People sign in once, with their KarshCMS account. The roles of the product decide what they may do.
* Turning the module off closes the application and hides its links. Its tables stay.
* The CMS's own lists and reports of the same records are at `/app/{module}?view=records`.

## Add an application

1. Put its pages in `modules/apps/{Project}` and reference `KarshCMS.Shared.csproj`.
2. Write a class that inherits `ProductApp` and a small page that uses `ProductShell`. `KarshCRM/Cms` is a short example.
3. Write links without a leading slash (`href="leads"`), because the application doesn't start at the root of the site.
4. Add the project to `apps.props` and the class to `ProductList.cs`.
5. Put `home: /apps/{module}` in the `.module` file.
