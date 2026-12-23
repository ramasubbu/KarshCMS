namespace KarshCrm.Shared.Services;

public sealed record CrmField(string Name, string Label, string Type = "text", string? Placeholder = null);
public sealed record CrmModule(string Key, string Label, string Plural, string Icon, string Group, string Description, string[] Statuses, CrmField[] Fields);

public sealed class CrmRecord
{
    public long Id { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public Dictionary<string, string> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string this[string key] { get => Values.GetValueOrDefault(key, ""); set => Values[key] = value; }
}

public static class ModuleCatalog
{
    private static CrmField F(string name, string label, string type = "text", string? placeholder = null) => new(name, label, type, placeholder);

    public static readonly CrmModule[] All =
    [
        new("leads", "Leads", "Leads", "◉", "Sales", "Capture, qualify and convert prospects into customers.", ["New", "Assigned", "Contacted", "Qualified", "Proposal", "Won", "Lost", "Disqualified"], [F("Name","Lead name"),F("Company","Company"),F("Source","Source"),F("Status","Status"),F("Value","Estimated value"),F("Email","Email","email")]),
        new("customers", "Customers", "Customers", "▣", "Sales", "A complete view of every customer relationship and account.", ["Active", "Onboarding", "At risk", "Inactive"], [F("Name","Customer name"),F("Type","Customer type"),F("Status","Status"),F("Value","Lifetime value"),F("Email","Email","email"),F("Phone","Phone","tel")]),
        new("contacts", "Contacts", "Contacts", "♧", "Sales", "Manage stakeholders and the people behind every account.", ["Active", "Inactive"], [F("Name","Contact name"),F("Company","Customer"),F("Role","Contact role"),F("Email","Email","email"),F("Phone","Phone","tel"),F("Status","Status")]),
        new("opportunities", "Opportunities", "Opportunities", "↗", "Sales", "Track deal value, probability and progress across your pipeline.", ["Discovery", "Qualified", "Proposal", "Negotiation", "Won", "Lost"], [F("Name","Opportunity"),F("Company","Customer"),F("Amount","Deal value"),F("Stage","Stage"),F("Probability","Probability %","number"),F("Owner","Owner")]),
        new("activities", "Activities", "Activities", "◷", "Work", "Calls, meetings and emails that keep relationships moving.", ["Planned", "Completed", "Cancelled"], [F("Name","Activity"),F("Company","Related to"),F("Type","Type"),F("Due","Date & time","datetime-local"),F("Owner","Owner"),F("Status","Status")]),
        new("tasks", "Tasks", "Tasks", "☑", "Work", "Stay on top of follow-ups, priorities and team commitments.", ["Open", "In progress", "Completed", "Overdue"], [F("Name","Task"),F("Company","Related to"),F("Priority","Priority"),F("Due","Due date","date"),F("Owner","Assigned to"),F("Status","Status")]),
        new("campaigns", "Campaigns", "Campaigns", "◎", "Marketing", "Plan campaigns and understand the leads and revenue they create.", ["Draft", "Active", "Paused", "Completed"], [F("Name","Campaign"),F("Type","Channel"),F("Budget","Budget"),F("Reach","Audience"),F("Status","Status"),F("EndDate","End date","date")]),
        new("segments", "Segments", "Segments", "◈", "Marketing", "Build customer segments for targeted engagement and loyalty.", ["Active", "Paused"], [F("Name","Segment"),F("Type","Audience"),F("Count","Members"),F("Value","Revenue"),F("Rule","Segment type"),F("Status","Status")]),
        new("products", "Products & Services", "Products & Services", "◫", "Sales", "Manage products, services and India-ready tax rates.", ["Active", "Inactive"], [F("Name","Product or service"),F("Type","Category"),F("Price","Price"),F("Tax","GST rate"),F("Status","Status"),F("Billing","Billing model")]),
        new("quotations", "Quotations", "Quotations", "▤", "Sales", "Create and track customer proposals with GST-aware totals.", ["Draft", "Pending approval", "Approved", "Sent", "Accepted", "Rejected"], [F("Name","Quotation #"),F("Company","Customer"),F("Amount","Total value"),F("Status","Status"),F("Due","Valid until","date"),F("Owner","Owner")]),
        new("orders", "Sales Orders", "Sales Orders", "▧", "Sales", "Turn accepted quotations into orders and onboarding plans.", ["Confirmed", "Processing", "Onboarding", "Completed", "Cancelled"], [F("Name","Order #"),F("Company","Customer"),F("Amount","Order value"),F("Status","Status"),F("Due","Order date","date"),F("Details","Description")]),
        new("tickets", "Support Tickets", "Support Tickets", "◌", "Service", "Resolve customer requests with clear priority and ownership.", ["Open", "In progress", "Waiting on customer", "Resolved", "Closed"], [F("Name","Ticket"),F("Company","Customer"),F("Subject","Subject"),F("Priority","Priority"),F("Status","Status"),F("Due","Created","date")]),
        new("contracts", "Contracts & Renewals", "Contracts & Renewals", "⌁", "Service", "Keep contracts, service terms and renewals in view.", ["Active", "Renewal due", "Renewed", "Expired"], [F("Name","Contract"),F("Company","Customer"),F("Amount","Contract value"),F("Status","Status"),F("Due","Renewal date","date"),F("Type","Term")]),
        new("companies", "Companies", "Companies", "⌂", "Admin", "Manage tenant companies and GST registration details.", ["Active", "Inactive"], [F("Name","Company"),F("Country","Country"),F("Status","Status"),F("GSTIN","GSTIN"),F("City","City"),F("Industry","Industry")]),
        new("branches", "Branches & Teams", "Branches & Teams", "⌖", "Admin", "Organize branches, regions and sales teams.", ["Active", "Inactive"], [F("Name","Branch"),F("Company","Company"),F("Location","Location"),F("Status","Status"),F("Users","Team size","number"),F("Region","Region")]),
        new("users", "Users & Access", "Users", "♙", "Admin", "Manage team members, roles and access to CRM data.", ["Active", "Invited", "Suspended"], [F("Name","Name"),F("Email","Email","email"),F("Role","Role"),F("Branch","Branch"),F("Status","Status"),F("LastSeen","Last active")]),
        new("roles", "Roles & Permissions", "Roles", "⚿", "Admin", "Configure role-based access across teams and modules.", ["Active", "Inactive"], [F("Name","Role"),F("Scope","Access scope"),F("Permissions","Permissions","number"),F("Type","Type"),F("Status","Status"),F("Updated","Last updated","date")]),
        new("workflows", "Workflows & Approvals", "Workflows", "⤳", "Admin", "Automate lead assignment, approvals and customer follow-ups.", ["Active", "Paused"], [F("Name","Workflow"),F("Trigger","When"),F("Action","Then"),F("Module","Module"),F("Status","Status"),F("Runs","Runs")]),
        new("reports", "Reports & Analytics", "Reports", "▥", "Insights", "Explore sales, marketing, customer and service performance.", ["Ready", "Scheduled", "Processing"], [F("Name","Report"),F("Category","Category"),F("Updated","Last updated","date"),F("Period","Period"),F("Status","Status"),F("Action","Action")]),
        new("documents", "Documents", "Documents", "▱", "Work", "Keep customer proposals and supporting documents organized.", ["Ready", "Processing", "Archived"], [F("Name","Document"),F("Company","Customer"),F("Type","Type"),F("Size","File size"),F("Uploaded","Uploaded","date"),F("Owner","Owner")]),
        new("notifications", "Notifications", "Notifications", "♢", "Work", "Review important activity, approvals and renewal reminders.", ["Unread", "Read", "Archived"], [F("Name","Notification"),F("Details","Details"),F("Category","Category"),F("When","When","datetime-local"),F("Status","Status"),F("Priority","Priority")]),
        new("integrations", "Integrations", "Integrations", "⤧", "Admin", "Connect communications, accounting and business tools.", ["Connected", "Not connected", "Coming soon"], [F("Name","Integration"),F("Type","Category"),F("Status","Status"),F("Updated","Last checked","date"),F("Account","Account"),F("Health","Health")]),
        new("settings", "CRM Configuration", "Settings", "⚙", "Admin", "Configure lifecycle stages, numbering and tenant preferences.", ["Active", "Inactive"], [F("Name","Setting"),F("Module","Module"),F("Value","Value"),F("Type","Configuration"),F("Status","Status"),F("Updated","Last updated","date")]),
        new("communications", "Communications", "Communications", "✉", "Service", "Track customer email, SMS and WhatsApp conversations.", ["Draft", "Queued", "Sent", "Delivered", "Failed"], [F("Name","Message"),F("Channel","Channel"),F("Company","Customer"),F("Status","Status"),F("Due","Scheduled","datetime-local"),F("Owner","Owner")]),
        new("portal", "Customer Portal", "Portal users", "◉", "Service", "Manage customer access to shared documents and service requests.", ["Invited", "Active", "Suspended"], [F("Name","Customer"),F("Status","Access"),F("Users","Users","number"),F("LastSeen","Last active"),F("Email","Primary email","email"),F("Type","Account type")]),
        new("commissions", "Sales Commissions", "Commissions", "₹", "Insights", "Review commission calculations and approval status.", ["Pending", "Approved", "Paid", "Reversed"], [F("Name","Commission"),F("Owner","Salesperson"),F("Amount","Commission amount"),F("Status","Status"),F("Period","Period"),F("Type","Plan")]),
        new("taxation", "GST & Tax Settings", "Tax rules", "▤", "Admin", "Configure tax profiles for India-ready quotation calculations.", ["Active", "Inactive"], [F("Name","Tax profile"),F("Type","Tax type"),F("Rate","Rate"),F("Scope","Applies to"),F("Status","Status"),F("Updated","Last updated","date")]),
        new("audit", "Audit & Compliance", "Audit events", "◷", "Admin", "Review important user actions and record changes.", ["Success", "Blocked", "Failed"], [F("Name","Event"),F("Owner","User"),F("Target","Record"),F("Permission","Permission"),F("When","Timestamp","datetime-local"),F("Status","Result")]),
        new("tenants", "Tenant & Plan", "Tenant settings", "⌂", "Admin", "Review tenant status, subscription and usage limits.", ["Trial", "Active", "Suspended", "Expired"], [F("Name","Tenant"),F("Plan","Subscription"),F("Status","Status"),F("Users","Users"),F("Companies","Companies"),F("Renewal","Renewal date","date")])
    ];

    public static CrmModule? Find(string key) =>
        All.FirstOrDefault(module => module.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
}
