# Outside software in Karsh CMS

Each item keeps its own licence. When you pass on Karsh CMS or an app made with it, pass these notices on too. Check the licence of the exact version you ship, because licences can change between versions.

## Packages built into the program

| Package | Used for | Licence |
|---|---|---|
| .NET, ASP.NET Core, Blazor, .NET MAUI, Microsoft.Extensions.* | The platform | MIT |
| Microsoft.Data.Sqlite | SQLite databases | MIT |
| Microsoft.Data.SqlClient | SQL Server databases | MIT |
| SQLite | SQLite databases | Public domain |
| MySqlConnector | MySQL and MariaDB databases | MIT |
| Npgsql | PostgreSQL databases | PostgreSQL Licence |
| AngleSharp | Reading and cleaning HTML | MIT |
| Dapper | Product applications | Apache 2.0 |
| QRCoder | QR codes in product applications | MIT |
| Tesseract | Reading text in pictures | Apache 2.0 |
| UglyToad.PdfPig | Reading PDF files | Apache 2.0 |
| Bootstrap | Style of the product applications | MIT |

## Translations

| Taken from | Where | Licence |
|---|---|---|
| Django, Wagtail, django CMS, django-oscar | Part of the words in `KarshCMS.Shared/languages` | BSD 3-Clause |
| django-allauth | The same | MIT |
| Home Assistant frontend | The same | Apache 2.0 |
| Unicode CLDR | Names of languages | Unicode Licence |
| Drupal 7 translations | Not in this repository. Each site fetches them from drupal.org | GPL 2 or later |

The full licence texts are in `KarshCMS.Shared/languages/LICENSES.txt`.

## Loaded from the internet by some product applications

| Library | Licence |
|---|---|
| Bootstrap Icons, Chart.js, html2canvas, jsPDF, jsPDF-AutoTable, Plyr | MIT |
| Material Design Icons, PDF.js, Tesseract.js, SheetJS Community Edition | Apache 2.0 |
| Google Fonts: DM Sans, DM Mono, Manrope, Inter, JetBrains Mono, Plus Jakarta Sans, Poppins, Satisfy, Roboto | SIL Open Font Licence 1.1 or Apache 2.0 |

## Fonts in this repository

| Font | Where | Licence |
|---|---|---|
| Anton, Archivo Black, Cardo, DM Sans, Fira Sans, Gelasio, Montserrat, Poppins | `KarshCMS.Shared/themes/_core/fonts` | SIL Open Font Licence 1.1, see `LICENSE.txt` in that folder |
| Open Sans | `KarshCMS/Resources/Fonts` | SIL Open Font Licence 1.1 or Apache 2.0, depending on the version |

Full texts: [MIT](https://opensource.org/license/mit), [Apache 2.0](https://www.apache.org/licenses/LICENSE-2.0), [PostgreSQL](https://opensource.org/license/postgresql), [SIL OFL 1.1](https://openfontlicense.org).
