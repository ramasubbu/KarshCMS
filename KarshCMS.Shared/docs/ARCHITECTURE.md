# How KarshCMS is built

KarshCMS follows the architecture of Drupal 7 (reviewed against release 7.103), written in C#.

| Drupal 7 | KarshCMS |
|---|---|
| index.php | `Core/Engine/FrontController.cs` |
| hook_menu router | `Router` in `Core/Engine/Ctx.cs`; each page class has a `Map()` |
| core modules and hook_permission | `Core/Cms/CoreModules.cs` |
| hook_schema | `Schema` in `Core/Cms/CoreModules.cs`, with Drupal's table names |
| module_invoke_all | `Hooks.On` and `Hooks.Fire` in `Core/Cms/Nodes.cs` |
| Node API, node types, revisions, access | `Core/Cms/Nodes.cs`, `Core/Cms/NodePages.cs` |
| Field API and Field UI | `Core/Cms/Fields.cs`, `FieldUi` in `Core/Cms/StructurePages.cs` |
| Filter module | `Filters` in `Core/Cms/Nodes.cs` |
| Users, roles, permissions | `Core/Cms/UserPages.cs` |
| Block, Menu, Taxonomy | `Core/Cms/StructurePages.cs`, `Blocks` in `Core/Engine/Themes.cs` |
| Configuration, Modules, Reports, Help | `Core/Cms/ConfigPages.cs`, `Core/Cms/AdminPages.cs` |
| Blog, Book, Forum, Poll, Aggregator, Contact, Tracker, Statistics, Trigger | `Core/Cms/Extras.cs` |
| Webform (contributed) | `Core/Cms/Forms.cs` |
| Views (contributed) | `Core/Cms/Views.cs` |
| install.php and profiles | `Core/Pages/InstallPage.cs`, `Core/Engine/Installer.cs` |
| sites/ folder | `sites/<address>/` with its own settings, database, files, themes and modules |
| contributed modules | `modules/{name}/{name}.info` and `{name}.module`, see MODULES.md |

A site with no business app installed is a plain content management system: the Apps menu, app screens and app permissions only exist once an app is turned on under Modules.
