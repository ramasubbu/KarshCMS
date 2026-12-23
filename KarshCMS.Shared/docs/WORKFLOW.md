# Approval workflow and database backup

## Approval workflow

Module: `modules/core/workflow`. Code: `Core/Cms/Workflows.cs`. Tables: `workflow`, `workflow_node`, `workflow_history`.

1. Open **Configuration, Approval workflows**. *Editorial approval* is ready: Draft, Needs review, Published, Archived.
2. Tick the content types that follow it. The same choice is on the edit page of each content type.
3. Under **Steps**, choose the roles that may do each step. Administrators always can.

A state says whether visitors see the content. A step is a button that leads from one or more states to another. It can ask for a note.

| Where | What people see |
|---|---|
| Edit page | The box *Approval*: save as draft, submit, or approve |
| The content itself | The present state, the last note and the buttons this person may use |
| Content, Approval | Everything that waits for this person |
| The bell in the toolbar | A message when something waits, or when your content was approved or sent back |

The rules are applied in `Nodes.Save`. The edit page, the web editor, the REST API, bulk operations and triggers all follow them.

- When somebody who can't publish changes a published page, the present version stays online. The new one is kept as a revision until it is approved. A workflow can take the page offline instead.
- Authors can't approve their own content, unless the workflow allows it.
- *Bypass content workflow* lets a role set any state directly.
- Content from before the workflow keeps its status.

## Database backup

**Configuration, Back up the database** downloads one `.sql` file with this site's tables only, also when several sites share the database. It works with MySQL and MariaDB, SQLite, SQL Server and PostgreSQL. The permission is *Download a backup of the database*.

For PostgreSQL and SQL Server the file holds tables, records, keys and indexes, but no foreign keys.

Uploaded files aren't in the database. Copy the site's folder in `KarshCMS.Web/sites`, and `sites/_keys`, as well.
