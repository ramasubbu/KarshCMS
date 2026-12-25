namespace KarshCMS.Core.Cms;

public sealed class CoreModule
{
    public string Name = "", Title = "", Description = "", Configure = "", Package = "Core";
    public bool Required, Standard;
    public string[] Depends = [];
    public List<(string Perm, string Title)> Perms = [];
}

/// <summary>The core modules, laid out as in Drupal 7: what each does, needs, and which permissions it adds.</summary>
public static class CoreModules
{
    // name | title | flags (r required, s standard profile) | needs | configure path | description;  + permission | title
    private const string Source = """
system|System|r||admin/config/system|Handles general site configuration for administrators.
+administer modules|Administer modules
+administer site configuration|Administer site configuration
+administer themes|Administer themes
+administer actions|Administer actions
+access administration pages|Use the administration pages and help
+access site in maintenance mode|Use the site in maintenance mode
+view the administration theme|View the administration theme
+access site reports|View site reports
+block IP addresses|Block IP addresses
+back up database|Download a backup of the database
user|User|r||admin/config/people/accounts|Manages the user registration and login system.
+administer permissions|Administer permissions
+administer users|Administer users
+access user profiles|View user profiles
+change own username|Change own username
+cancel account|Cancel own user account
node|Node|r||admin/structure/types|Allows content to be submitted to the site and displayed on pages.
+bypass node access|Bypass content access control
+administer content types|Administer content types
+administer nodes|Administer content
+access content overview|Access the content overview page
+access content|View published content
+view own unpublished content|View own unpublished content
+view revisions|View content revisions
+revert revisions|Revert content revisions
+delete revisions|Delete content revisions
filter|Filter|r||admin/config/content/formats|Filters text before it is shown.
+administer filters|Administer text formats and filters
field|Field|r|||Adds fields to content, users, comments and terms.
+administer fields|Administer fields
text|Text|r|field||Short and long text fields.
block|Block|s||admin/structure/block|Controls the boxes of content shown in the regions of a page.
+administer blocks|Administer blocks
color|Color|s||admin/appearance|Lets administrators change the colours of compatible themes.
comment|Comment|s|text|admin/content/comment|Allows people to comment on and discuss published content.
+administer comments|Administer comments and comment settings
+access comments|View comments
+post comments|Post comments
+skip comment approval|Skip comment approval
+edit own comments|Edit own comments
dashboard|Dashboard|s|block|admin/dashboard|A dashboard page for organising administrative tasks.
+access dashboard|View the administrative dashboard
dblog|Database logging|s||admin/reports/dblog|Records system events in the database.
field_ui|Field UI|s|field|admin/reports/fields|Screens for managing fields and their display.
file|File|s|field|admin/config/media/file-system|A file field.
help|Help|s||admin/help|Shows online help.
image|Image|s|file|admin/config/media/image-styles|Image fields and image styles.
+administer image styles|Administer image styles
list|List|s|options||List fields for making choices.
menu|Menu|s||admin/structure/menu|Lets administrators customise the site's menus.
+administer menu|Administer menus and menu items
number|Number|s|field||Whole number, decimal and float fields.
options|Options|s|field||Select list, check box and radio button controls for fields.
path|Path|s||admin/config/search/path|Lets people give pages friendly addresses.
+administer url aliases|Administer URL aliases
+create url aliases|Create and edit URL aliases
search|Search|s||admin/config/search/settings|Keyword search across the site.
+administer search|Administer search
+search content|Use search
+use advanced search|Use advanced search
shortcut|Shortcut|s||admin/config/user-interface/shortcut|Lets people keep a list of shortcut links.
+administer shortcuts|Administer shortcuts
+customize shortcut links|Edit current shortcut set
taxonomy|Taxonomy|s|options|admin/structure/taxonomy|Categorises content with vocabularies and terms.
+administer taxonomy|Administer vocabularies and terms
toolbar|Toolbar|s|||Shows the administration menu across the top of the page.
+access toolbar|Use the administration toolbar
webform|Forms|s||admin/structure/forms|Build any form: choose its elements, rules, emails and layout, and collect the answers.
+administer forms|Create and edit forms
+access form results|View and export form submissions
date|Date|s|field||Date and date-with-time fields.
link|Link|s|field||Web address, email and phone fields.
entityreference|Entity reference|s|field||Fields that point to other content or to users.
views|Views|s||admin/structure/views|Lists of content as pages, blocks and tables.
+administer views|Administer views
web_editor|Web editor|s|block|admin/structure/components|Edit any region of a page on the page itself, with ready-made and your own components.
+use web editor|Edit pages with the web editor
+administer components|Create, change and import components
workflow|Approval workflow|s|node|admin/config/workflow/approval|Content goes online only after the people you choose approve it. Works with every content type.
+administer content workflows|Create and change approval workflows
+bypass content workflow|Publish content without approval
aggregator|Aggregator|||admin/config/services/aggregator|Collects news from other sites (RSS and Atom feeds).
+administer news feeds|Administer news feeds
+access news feeds|View news feeds
blog|Blog||||Gives each person a blog.
book|Book|||admin/content/book|Lets people write related content as an ordered outline.
+administer book outlines|Administer book outlines
+add content to books|Add content and child pages to books
contact|Contact|||admin/structure/contact|Site-wide and personal contact forms.
+administer contact forms|Administer contact forms and contact form settings
+access site-wide contact form|Use the site-wide contact form
+access user contact forms|Use users' personal contact forms
forum|Forum||taxonomy,comment|admin/structure/forum|Discussion forums.
+administer forums|Administer forums
locale|Locale|||admin/config/regional/language|Adds languages and translation of the interface.
+administer languages|Administer languages
+translate interface|Translate interface texts
poll|Poll||||Collects votes on multiple choice questions.
+vote on polls|Vote on polls
+cancel own vote|Cancel and change own votes
statistics|Statistics|||admin/config/system/statistics|Logs which pages are visited.
+administer statistics|Administer statistics
+access statistics|View content access statistics
tracker|Tracker||comment||Shows recent content for each person.
translation|Content translation||locale||Lets content be translated into different languages.
+translate content|Translate content
trigger|Trigger|||admin/structure/trigger|Runs actions when something happens, such as new content or a sign-in.
rules|Rules|||admin/config/workflow/rules|Rules for the records of business apps: when this changes, do that.
connectors|API connectors|||admin/config/services/connectors|Brings in data from other web services.
+administer connectors|Administer API connectors
currency|Currency|||admin/config/regional/currency|Currencies, exchange rates and a currency switcher.
dashboards|Dashboards and reports|||admin/reports/dashboards|Build charts and reports from any records.
rest|REST API|||admin/config/services/rest|Lets other programs read and write records.
""";
    public static readonly List<CoreModule> All = Parse();
    public static CoreModule? Get(string n) => All.FirstOrDefault(m => m.Name == n);

    private static List<CoreModule> Parse()
    {
        var l = new List<CoreModule>();
        foreach (var line in Source.Split('\n').Select(x => x.TrimEnd('\r')).Where(x => x != ""))
        {
            if (line[0] == '+') { var p = line[1..].Split('|'); l[^1].Perms.Add((p[0], p[1])); continue; }
            var f = line.Split('|');
            l.Add(new CoreModule { Name = f[0], Title = f[1], Required = f[2].Contains('r'), Standard = f[2] is "r" or "s", Depends = f[3].Split(',', StringSplitOptions.RemoveEmptyEntries), Configure = f[4], Description = f[5], Package = f[0] is "webform" or "views" or "date" or "link" or "entityreference" or "rules" or "connectors" or "currency" or "dashboards" or "rest" or "web_editor" or "workflow" ? "Site building" : "Core" });
        }
        return l;
    }

    public static List<string> WithNeeds(IEnumerable<string> names)
    {
        var done = new List<string>();
        void Visit(string n) { if (done.Contains(n) || Get(n) is not { } m) return; foreach (var d in m.Depends) Visit(d); done.Add(n); }
        foreach (var r in All.Where(m => m.Required)) Visit(r.Name);
        foreach (var n in names) Visit(n);
        return done;
    }
}

/// <summary>The database schema by module, using Drupal 7's table names. Creates tables and adds missing columns.</summary>
public static class Schema
{
    public sealed record Table(string Module, string Name, string Spec, string[] Index, string About);

    // module | table | columns | indexed columns | what it holds.  Types: str (default), int, dec, text, pk
    private const string Source = """
system|variable|id:pk,name,val:text|name|Named settings.
system|module|id:pk,name,weight:int,version|name|Which modules are turned on.
system|sequence|id:pk,name,val:int|name|Running numbers.
system|menu_links|id:pk,menu_name,title,path,description,parent:int,weight:int,enabled:int,expanded:int,module|menu_name,path|Every link in every menu.
system|menu_custom|id:pk,menu_name,title,description|menu_name|The menus themselves.
system|file_managed|id:pk,name,path,size:int,uid:int,created:int,mime,status:int|path|Uploaded files.
system|flood|id:pk,name,created:int|name|Limits repeated tries.
system|mail_queue|id:pk,recipient,subject,body:text,module,state,tries:int,error,created:int|state|Outgoing email.
system|blocked_ips|id:pk,ip|ip|Blocked addresses.
system|date_formats|id:pk,name,title,format,locked:int||Named date formats.
system|url_alias|id:pk,source,alias,language|alias,source|Friendly addresses.
system|watchdog|id:pk,type,severity,message:text,uid:int,created:int,location,referer,hostname|type,created|Log messages.
system|sessions|id:pk,uid:int,hostname,seen:int,sid|sid|Who is online.
system|api_key|id:pk,title,hash,uid:int,created:int,last_used:int||REST API keys.
system|payment|id:pk,module,entity,record_id:int,amount:dec,currency,order_id,payment_id,state,uid:int,created:int|order_id,entity+record_id|Razorpay payments.
system|api_cache|id:pk,api_id:int,body:text,fetched:int||Answers from other services.
system|entity_type|id:pk,name,def:text||Record types made for business apps.
system|entity_field|id:pk,entity,name,def:text,weight:int||Extra fields on business records.
system|record_log|id:pk,entity,record_id:int,uid:int,kind,body:text,created:int|record_id+entity|History and notes of business records.
system|notice|id:pk,uid:int,body,path,seen:int,created:int|uid+seen|Messages to people using the site.
system|record_vote|id:pk,entity,record_id:int,uid:int,choice,created:int|record_id|Votes in quick polls.
system|entity_tr|id:pk,entity,record_id:int,lang_code,data:text|record_id+entity|Translations of business records.
system|cart|id:pk,sid,product_id:int,qty:int,created:int|sid|Shopping carts.
system|actions|id:pk,type,label,params:text||Things that can be done automatically.
trigger|trigger_assignments|id:pk,hook,aid:int,weight:int|hook|Which actions run on which event.
views|views_view|id:pk,name,title,description:text,config:text,enabled:int|name|Views.
user|users|id:pk,name,email,pass,picture,phone,lang,active:int,stamp,created:int,last_login:int,access:int,signature:text,timezone,init,data:text|email,name,access,created|User accounts.
user|role|id:pk,name,module,weight:int||Roles.
user|users_roles|id:pk,uid:int,role_id:int|uid|Which roles each user has.
user|role_permission|id:pk,role_id:int,perm|role_id|What each role may do.
user|password_reset|id:pk,uid:int,hash,expires:int|hash|One-time login links.
node|node_type|id:pk,type,name,description:text,help:text,title_label,settings:text,custom:int,locked:int|type|Content types.
node|node|id:pk,vid:int,type,language,title,uid:int,status:int,created:int,changed:int,comment:int,promote:int,sticky:int,tnid:int|type,uid,created,status+created,promote+status+created,changed,title|One row per piece of content.
node|node_revision|id:pk,nid:int,uid:int,title,log:text,created:int,status:int,comment:int,promote:int,sticky:int|nid|Every saved version of each piece of content.
node|history|id:pk,uid:int,nid:int,seen:int|uid+nid|What each user has read.
field|field_config|id:pk,field_name,type,cardinality:int,settings:text|field_name|Fields.
field|field_config_instance|id:pk,field_name,entity_type,bundle,data:text|bundle|Where each field is used, with its form control and display.
filter|filter_format|id:pk,format,name,weight:int,status:int|format|Text formats.
filter|filter|id:pk,format,name,weight:int,status:int,settings:text|format|Filters used by each text format.
taxonomy|taxonomy_vocabulary|id:pk,name,machine_name,description:text,weight:int|machine_name|Vocabularies.
taxonomy|taxonomy_term_data|id:pk,vid:int,parent:int,name,description:text,format,weight:int|vid|Terms.
taxonomy|taxonomy_index|id:pk,nid:int,tid:int,sticky:int,created:int|tid+created,nid|Which content has which term.
comment|comment|id:pk,nid:int,pid:int,uid:int,subject,body:text,format,hostname,created:int,changed:int,status:int,name,mail,homepage|nid+status,status,uid|Comments.
image|image_styles|id:pk,name,label||Image styles.
image|image_effects|id:pk,style,effect,weight:int,data:text|style|Effects in each image style.
shortcut|shortcut_set|id:pk,name,title||Shortcut sets.
webform|webform|id:pk,name,title,description:text,settings:text,status:int,uid:int,created:int|name|Forms.
webform|webform_component|id:pk,form_id:int,parent:int,key_name,label,type,weight:int,required:int,settings:text|form_id|The elements of each form.
webform|webform_emails|id:pk,form_id:int,recipient,subject,sender,body:text|form_id|Emails sent when a form is submitted.
webform|webform_submissions|id:pk,form_id:int,uid:int,created:int,hostname,starred:int,notes:text|form_id,created|One row per submission.
webform|webform_submitted_data|id:pk,submission:int,component:int,delta:int,data:text|submission|The answers.
web_editor|component|id:pk,name,title,grp,icon,about:text,kind,html:text,css:text,js:text,fields:text,sample:text,uid:int,created:int,changed:int|name|Components made on this site.
web_editor|layout_draft|id:pk,theme,uid:int,seq:int,cur:int,tag,changed:int,data:text|uid+theme|Unpublished changes of the web editor, one row for each step of undo.
web_editor|layout_revision|id:pk,theme,uid:int,created:int,note,data:text|theme|The blocks as they were before each publishing.
workflow|workflow|id:pk,name,title,description:text,config:text,enabled:int|name|Approval workflows with their states and steps.
workflow|workflow_node|id:pk,nid:int,wf,state,vid:int,uid:int,changed:int|nid,wf+state|The state of each piece of content, and the version that waits for approval.
workflow|workflow_history|id:pk,nid:int,source,target,uid:int,note:text,created:int|nid|Every approval step: who, when and why.
translation|i18n_string|id:pk,grp,objid,prop,lang_code,source:text,target:text,changed:int|lang_code,grp+objid|Translations of terms, menus, blocks, views, forms and other things that people made.
contact|contact|id:pk,category,recipients:text,reply:text,weight:int,selected:int||Contact form categories.
aggregator|aggregator_feed|id:pk,title,url,refresh:int,checked:int,link,description:text||News feeds.
aggregator|aggregator_item|id:pk,feed_id:int,title,link,author,description:text,created:int,guid|feed_id,guid|News items.
book|book|id:pk,nid:int,bid:int,parent:int,weight:int|nid,bid|Book outlines.
poll|poll_choice|id:pk,nid:int,label,votes:int,weight:int|nid|Poll choices.
poll|poll_vote|id:pk,nid:int,choice:int,uid:int,hostname,created:int|nid|Votes.
statistics|accesslog|id:pk,sid,title,path,url,hostname,uid:int,timer:int,created:int|path,created|Page visits.
statistics|node_counter|id:pk,nid:int,totalcount:int,daycount:int,seen:int|nid,totalcount|Views of each piece of content.
""";
    public static readonly List<Table> Tables = Source.Split('\n').Select(l => l.TrimEnd('\r').Split('|')).Where(f => f.Length >= 5)
        .Select(f => new Table(f[0], f[1], f[2], f[3].Split(',', StringSplitOptions.RemoveEmptyEntries), f[4])).ToList();

    public static async Task<List<string>> Install(Db db, string module)
    {
        var made = new List<string>();
        foreach (var t in Tables.Where(t => t.Module == module)) { await db.Ensure(t.Name, t.Spec, t.Index); made.Add(t.Name); }
        return made;
    }

    /// <summary>The CREATE TABLE statements for the chosen database, for reading or for setting up by hand.</summary>
    public static string Sql(Db db, IEnumerable<string> modules, IEnumerable<EntityDef> records)
    {
        var sb = new StringBuilder($"-- KarshCMS schema for {db.Kind}\n");
        void Add(string name, string about, IEnumerable<(string, string)> cols) => sb.Append($"\n-- {about}\n{db.Sql($"CREATE TABLE {{{name}}} (\n  {string.Join(",\n  ", cols.Select(c => $"[{c.Item1}] {db.SqlType(c.Item2)}"))}\n)")};\n");
        foreach (var t in Tables.Where(t => modules.Contains(t.Module))) Add(t.Name, t.About, t.Spec.Split(',').Select(c => c.Split(':')).Select(c => (c[0], c.Length > 1 ? c[1] : "str")));
        foreach (var e in records) Add(e.Name, e.Plural, EntityStore.Columns(e));
        return sb.ToString();
    }
}
