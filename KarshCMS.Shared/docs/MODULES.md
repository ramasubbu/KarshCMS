# Writing a KarshCMS app

Each module has its own folder, as in Drupal 7:

```
modules/crm/
  crm.info                    name, description, package, dependencies, style sheets, scripts
  crm.module                  record types, rules, reports, screens and roles
  templates/*.tpl.html        one template for each kind of page
  scss/crm.scss               the source of css/crm.css, which is made again when this file changes
  css/crm.css
  js/crm.js
  app/                        only for products with a complete application, see APPS.md
```

Turning it on creates the tables, forms, lists, boards, calendars, dashboards, roles, REST API and AI actions. In `.module`, lines that start with a space belong to the entity above them.

**Templates.** `dashboard`, `list`, `record`, `form`, `import`, `reports`, `report`, `screen`, `settings`, `setup`, `public-list` and `public-record`. For one record type, add a file that starts with its name, such as `crm_lead--list.tpl.html`; for one screen `screen--today.tpl.html`. Available: `{{{ content }}}`, `{{ title }}`, `{{ module.title }}`, `{{ module.tagline }}`, `{{ entity.label }}`, `{{ user.name }}`, `{{ part }}`, with `{% if %}` and `{% for %}`.

**SCSS.** Variables, nesting, `&`, `@media`, `@mixin`, `@include` and `@import` work. Clear the cache after a change so browsers load it again.

A module made in the browser is one file that starts with `name:`, `package:`, `description:` and `depends:` lines; that still works.

```
name: Library
package: My apps
description: Lend books to members.
tagline: Books, members and loans in one place.
depends: party, accounts

entity lib_book "Book" "Books" public path=books
  name text "Title" required
  copies int "Copies" default=1

entity lib_loan "Loan" date=due
  number auto(LN-) "Number"
  book ref(lib_book) "Book" required
  due date "Due back" required
  status status(Out|Returned|Lost)

rule "Take one" on lib_loan when created() do require book.copies > 0 "No copies left." ; add book.copies -1
kpi "Books out" count lib_loan where status = 'Out'
chart "Loans by state" lib_loan by status
report "Loans by book" lib_loan by book
report "Loan register" lib_loan columns number,book,due,status where status = 'Out'
role "Librarian" view,create,edit: lib_loan; view: lib_book
ai "Draft a reminder" on lib_loan "Draft a polite reminder to return this book."
seed lib_book name=Thirukkural|copies=3 ; name=Ponniyin Selvan|copies=2
```

## Fields

`name type "Label" flags`

| Type | Holds |
|---|---|
| text, long, html, code | Words. html is cleaned of scripts; code is not, so keep it for administrators. |
| int, decimal, money, percent | Numbers |
| date, datetime, time, bool | Dates, times, yes or no |
| select(A\|B), status(A\|B) | One choice. status also gives the board view and step buttons. |
| ref(entity), user | A link to another record or to a person |
| image, file, email, phone, url, color, tags, secret | What they say. secret is encrypted. |
| formula(expression) | Worked out for you. Add `text` after the label when the result is words. |
| sum(child.field), count(child) | Totals of line items |
| auto(PREFIX-) | Running number |

Flags: `required`, `unique`, `readonly`, `hidden`, `private` (staff only), `list` (show in lists), `money`, `default=...` (also `today`, `now`, `me`), `help="..."`, `from=link.field` (copies a value when left empty).

These names are built in and can't be fields: id, published, uid, lang, alias, parent_id, created, changed.

## Entity options

`parent=x` makes line items. `title=field` or `title=a+b` names records. `date=field` picks the calendar date. `public path=books` gives public pages, limited by `publicwhere="status = 'Open'"`. `submit=anonymous` or `submit=authenticated` gives a public form with `cta="..."` and `thanks="..."`. `owner` or `owner=customer.user` lets people see their own records. `pay=total payfield=payment_status onpaid="payment_status:Paid"` adds Razorpay. `comments`, `hidden`, `printtitle="..."`. `group="Billing"` folds a record type under that heading in the side menu.

`extend other_entity` followed by indented fields adds fields to another app's record.

## Reports

`report "Title" entity columns a,b sum b where condition` lists records with totals. `report "Title" entity by field sum a,b where condition` groups them. Both get date filters, CSV and print, and appear under Reports in the app.

## Working screens

`screen "Title" kind of=entity ... about="One line"` adds a screen to the app's menu and home page.

| Kind | What it does | Main options |
|---|---|---|
| todo | What needs doing now. The first one also shows on the app's home page | `items="Label: entity where status = 'New'; ..."` |
| register | One mark or a few numbers for everyone in a group, with a month sheet | `of group into link date`, `mark` or `cells` |
| marks | A class's marks in one subject, kept as lines of each result | `of group into link by child key cells common` |
| timetable | A week; finds double bookings | `of group day slot show clash` |
| schedule | A day with a column for each person or room | `of by time minutes from to` |
| map | Beds, tables, rooms or flats as tiles | `of group show who whowhen whoshow new newlabel` |
| flow | A live board that moves work along | `of states skip date by lines show stamp` |
| pipeline | A board with money totals | `of sum by won lost show` |
| desk | Find a person, tick what they owe, take payment, print a receipt | `of into link amount where set show` |
| lend | Give out and take back, with fines | `of item who taken due out back days fine rate` |
| run | One record for each of many, or one document from many with `lines` | `of where make link ask once set edit` |
| profile | Everything about one person, in time order | `of show alert trend` |
| statement | An account with a running balance | `of plus minus`, each `entity.link.amount.date where ...` |
| pivot, rank, gantt, find, match | Totals across months, merit lists, time lines, filtered search, matching | see the built-in modules |
| labels, letter | Cards and tags with bar codes; certificates filled from a record | `code look`, `heading body` |
| tool | Calculators | `name=emi`, `gold`, `gst`, `land` or `split` |

`action "Button" on=entity make=entity set="field = expression; ..." lines="child>newchild: field = expression" then="status = 'Done'" when="condition"` adds a button that opens the next document filled in, such as an invoice from a quote.

| change | Changes one field for many records at once: a new price list, a pay rise, the next class | `of field`, `group`, `where`, `show`, `button` |

`run` screens also take `month=1`, which works on one month at a time, and `pull="days = count hr_attendance.employee where mark = 'Absent'; loan = first hr_loan.employee"`, which fills fields from other records.

`remind "Fee due soon" sch_fee where payment_status = 'Unpaid' and due <= week mail student.parent_email "School fee due" "The fee of {balance} is due on {due}."` sends one email for each matching record, once. The daily run sends them.

In a rule, `notify manager "Leave to approve: {title}"` puts a notice under that person's bell. `pick` on a record type lets other people choose its records in a form without seeing the list.

In `where`, dates can be compared with `today`, `tomorrow`, `week` (7 days), `soon` (30 days), `monthstart` and `yearstart`.

## Expressions

`+ - * / %`, `= != < > <= >=`, `and or not`, `'text'`, `link.field`, `parent.field`, and: if, round, abs, floor, min, max, pow, today, now, days, hours, adddays, monthname, age, upper, lower, len, text, contains, empty.
In rules also: created(), deleted(), changed('field'), becomes('field','Value').

## Rule actions

Separate with ` ; `. Add `each child` before `do` to run once per line item.

- `set field = value`, `set link.field = value`
- `add link.field value` (use a minus to take away)
- `create entity field = value, field = value`
- `require condition "Message"` stops the save
- `tally stock.qty -qty by product = product, store = parent.store` changes a figure kept for each combination and starts it when there is none. Add `only` to skip when there is none, or `min 0 "Message"` to stop below a limit
- `fetch store = staff.store by person = cashier` looks a value up in another record type
- `consume recipe.dish = dish times qty take recipe_item.stock_item use_qty` uses up what a recipe lists
- `mail address "Subject" "Text with {field}"`
- `post "Sales" dr "Cash" total cr "Sales" total` writes a balanced voucher when Finance and Accounting is installed

## C#

For behaviour a file can't describe, add a class in `KarshCMS.Shared/Core/Pages` and register routes in its `Map()`:

```csharp
Router.Get("hello/{name}", "access admin", async c => new Page("Hello", $"<p>{H(c.R["name"])}</p>"));
```

Call `Map()` from `Core/Host.cs`. It then works on the web and in the phone and desktop app.

## Modules made from your own projects

There is one module for each project of the Karsh folder, in the package "Karsh projects". Table names are the site's prefix, then a short name of at most five letters, then the table: `cms_kcrm_leads`. Turning a module on makes the tables that are missing and keeps those that exist. Turning it off hides its pages and keeps its tables. People are KarshCMS accounts: a project's own user, role and sign-in tables are not made, and columns that pointed to them are fields of type `user`.
