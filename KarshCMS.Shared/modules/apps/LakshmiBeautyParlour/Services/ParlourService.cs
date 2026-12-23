using System.Collections.Concurrent;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using LakshmiBeautyParlour.Shared.Services;
using KarshCMS.Core.Products;
using KarshCMS.Core.Products.Sql;

namespace LakshmiBeautyParlour.Shared.Services;

public sealed class ParlourService(
    ProductAccount account,
    ILogger<ParlourService> logger,
    AdminSessionStore adminSessions) : IParlourService
{
    private readonly IConfiguration configuration = account.Configuration("lbp");
    private static readonly ConcurrentDictionary<string, OtpEntry> TestimonialOtps = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, DateTimeOffset> LastOtpRequests = new(StringComparer.Ordinal);
    private static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(10);

    public Task<IReadOnlyList<ParlourImage>> GetImagesAsync(int take, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => GetImagesCoreAsync(take, cancellationToken));

    public Task<IReadOnlyList<ParlourCategory>> GetActiveGalleryCategoriesAsync(CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand("SELECT category.setting_key, category.setting_value FROM parlour_settings category LEFT JOIN parlour_settings active ON active.setting_key = CONCAT('gallery-category-active-', SUBSTRING(category.setting_key, 18)) WHERE category.setting_key LIKE 'gallery-category-%' AND category.setting_key NOT LIKE 'gallery-category-active-%' AND COALESCE(active.setting_value, '1') = '1' ORDER BY category.setting_value;", connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var categories = new List<ParlourCategory>();
            while (await reader.ReadAsync(cancellationToken)) categories.Add(new ParlourCategory(reader.GetString(0)["gallery-category-".Length..], reader.GetString(1)));
            return (IReadOnlyList<ParlourCategory>)categories;
        });

    public Task<PagedParlourImages> GetAdminImagesPageAsync(
        string adminToken,
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            page = Math.Clamp(page, 1, 100_000);
            pageSize = Math.Clamp(pageSize, 1, 48);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var countCommand = new MySqlCommand("SELECT COUNT(*) FROM parlour_images;", connection);
            var totalCount = Convert.ToInt32(await countCommand.ExecuteScalarAsync(cancellationToken));
            await using var command = new MySqlCommand(
                """
                SELECT image_key, category, alt_text, content_type, base64_content, is_active, title, description
                FROM parlour_images
                ORDER BY display_order DESC, image_key
                LIMIT @pageSize OFFSET @offset;
                """,
                connection);
            command.Parameters.AddWithValue("@pageSize", pageSize);
            command.Parameters.AddWithValue("@offset", (long)(page - 1) * pageSize);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var items = new List<ParlourImage>();
            while (await reader.ReadAsync(cancellationToken))
            {
                items.Add(new ParlourImage(
                    reader.GetString("image_key"),
                    reader.GetString("category"),
                    reader.GetString("alt_text"),
                    reader.GetString("content_type"),
                    reader.GetString("base64_content"),
                    reader.GetBoolean("is_active"), reader.GetString("title"), reader.GetString("description")));
            }

            return new PagedParlourImages(items, page, pageSize, totalCount);
        });

    public Task<PagedParlourImages> GetAdminImagesPageByCategoryAsync(
        string adminToken, string category, int page, int pageSize, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            page = Math.Clamp(page, 1, 100_000);
            pageSize = Math.Clamp(pageSize, 1, 48);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var countCommand = new MySqlCommand("SELECT COUNT(*) FROM parlour_images WHERE category = @category;", connection);
            countCommand.Parameters.AddWithValue("@category", category);
            var totalCount = Convert.ToInt32(await countCommand.ExecuteScalarAsync(cancellationToken));
            await using var command = new MySqlCommand(
                "SELECT image_key, category, alt_text, content_type, base64_content, is_active, title, description FROM parlour_images WHERE category = @category ORDER BY display_order DESC, image_key LIMIT @pageSize OFFSET @offset;",
                connection);
            command.Parameters.AddWithValue("@category", category);
            command.Parameters.AddWithValue("@pageSize", pageSize);
            command.Parameters.AddWithValue("@offset", (long)(page - 1) * pageSize);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var images = new List<ParlourImage>();
            while (await reader.ReadAsync(cancellationToken))
                images.Add(new ParlourImage(reader.GetString("image_key"), reader.GetString("category"), reader.GetString("alt_text"), reader.GetString("content_type"), reader.GetString("base64_content"), reader.GetBoolean("is_active"), reader.GetString("title"), reader.GetString("description")));
            return new PagedParlourImages(images, page, pageSize, totalCount);
        });

    private async Task<IReadOnlyList<ParlourImage>> GetImagesCoreAsync(int take, CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            SELECT image_key, category, alt_text, content_type, base64_content, is_active, title, description
            FROM parlour_images
            WHERE is_active = 1
                AND NOT EXISTS (SELECT 1 FROM parlour_settings inactive WHERE inactive.setting_key = CONCAT('gallery-category-active-', parlour_images.category) AND inactive.setting_value = '0')
            ORDER BY display_order DESC, image_key
            LIMIT @take;
            """,
            connection);
        command.Parameters.AddWithValue("@take", Math.Clamp(take, 1, 24));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var images = new List<ParlourImage>();
        while (await reader.ReadAsync(cancellationToken))
        {
            images.Add(new ParlourImage(
                reader.GetString("image_key"),
                reader.GetString("category"),
                reader.GetString("alt_text"),
                reader.GetString("content_type"),
                reader.GetString("base64_content"),
                reader.GetBoolean("is_active"), reader.GetString("title"), reader.GetString("description")));
        }

        return images;
    }

    public Task<IReadOnlyList<ParlourTestimonial>> GetApprovedTestimonialsAsync(
        int take,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => GetApprovedTestimonialsCoreAsync(take, cancellationToken));

    private async Task<IReadOnlyList<ParlourTestimonial>> GetApprovedTestimonialsCoreAsync(
        int take,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            SELECT id, customer_name, city, service_name, rating, story, is_sample
            FROM parlour_testimonials
            WHERE is_sample = 1 OR (is_approved = 1 AND publication_consent = 1)
            ORDER BY created_at_utc DESC
            LIMIT @take;
            """,
            connection);
        command.Parameters.AddWithValue("@take", Math.Clamp(take, 1, 12));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var testimonials = new List<ParlourTestimonial>();
        while (await reader.ReadAsync(cancellationToken))
        {
            testimonials.Add(new ParlourTestimonial(
                reader.GetString("id"),
                reader.GetString("customer_name"),
                reader.GetString("city"),
                reader.GetString("service_name"),
                reader.GetInt32("rating"),
                reader.GetString("story"),
                reader.GetBoolean("is_sample")));
        }

        return testimonials;
    }

    public Task<PagedTestimonials> GetApprovedTestimonialsPageAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => GetApprovedTestimonialsPageCoreAsync(page, pageSize, cancellationToken));

    private async Task<PagedTestimonials> GetApprovedTestimonialsPageCoreAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 12);
        await using var connection = await OpenConnectionAsync(cancellationToken);

        await using var countCommand = new MySqlCommand(
            "SELECT COUNT(*) FROM parlour_testimonials WHERE is_sample = 1 OR (is_approved = 1 AND publication_consent = 1);",
            connection);
        var totalCount = Convert.ToInt32(await countCommand.ExecuteScalarAsync(cancellationToken));

        await using var command = new MySqlCommand(
            """
            SELECT id, customer_name, city, service_name, rating, story, is_sample
            FROM parlour_testimonials
            WHERE is_sample = 1 OR (is_approved = 1 AND publication_consent = 1)
            ORDER BY is_sample ASC, created_at_utc DESC
            LIMIT @pageSize OFFSET @offset;
            """,
            connection);
        command.Parameters.AddWithValue("@pageSize", pageSize);
        command.Parameters.AddWithValue("@offset", (page - 1) * pageSize);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var items = new List<ParlourTestimonial>();
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new ParlourTestimonial(
                reader.GetString("id"),
                reader.GetString("customer_name"),
                reader.GetString("city"),
                reader.GetString("service_name"),
                reader.GetInt32("rating"),
                reader.GetString("story"),
                reader.GetBoolean("is_sample")));
        }

        return new PagedTestimonials(items, page, pageSize, totalCount);
    }

    public Task<IReadOnlyList<BeautyService>> GetServicesAsync(CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand(
                """
                SELECT service_id, service_name, category, description, icon, display_order, is_active, price, image_key
                FROM parlour_services
                WHERE is_active = 1
                ORDER BY display_order, service_name;
                """,
                connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var services = new List<BeautyService>();
            while (await reader.ReadAsync(cancellationToken))
            {
                services.Add(ReadBeautyService(reader));
            }
            await reader.DisposeAsync();
            var inactive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var categoryStates = new MySqlCommand("SELECT category.setting_value FROM parlour_settings category JOIN parlour_settings active ON active.setting_key = CONCAT('service-category-active-', SUBSTRING(category.setting_key, 18)) WHERE category.setting_key LIKE 'service-category-%' AND category.setting_key NOT LIKE 'service-category-active-%' AND active.setting_value = '0';", connection))
            await using (var statesReader = await categoryStates.ExecuteReaderAsync(cancellationToken))
                while (await statesReader.ReadAsync(cancellationToken)) inactive.Add(statesReader.GetString(0));
            return (IReadOnlyList<BeautyService>)services.Where(service => !inactive.Contains(service.Category)).ToList();
        });

    public Task<BusinessProfile> GetBusinessProfileAsync(CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            await using var connection = await OpenConnectionAsync(cancellationToken);
            BusinessProfile profile;
            await using var command = new MySqlCommand(
                """
                SELECT business_name, phone, email, address, city, state, whatsapp, instagram, working_hours, logo_image_key
                FROM parlour_business_profile
                WHERE profile_id = 1;
                """,
                connection);
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                if (!await reader.ReadAsync(cancellationToken))
                {
                    throw new ParlourConfigurationException("The business contact profile has not been configured.");
                }

                profile = new BusinessProfile(
                    reader.GetString("business_name"),
                    reader.GetString("phone"),
                    reader.GetString("email"),
                    reader.GetString("address"),
                    reader.GetString("city"),
                    reader.GetString("state"),
                    reader.GetString("whatsapp"),
                    reader.GetString("instagram"),
                    reader.GetString("working_hours"),
                    reader.GetString("logo_image_key"));
            }

            return profile with { PageContents = await GetPageContentsAsync(connection, cancellationToken) };
        });

    public async Task<BusinessProfile> GetAdminBusinessProfileAsync(
        string adminToken,
        CancellationToken cancellationToken)
    {
        VerifyAdminToken(adminToken);
        return await GetBusinessProfileAsync(cancellationToken);
    }

    public Task<SubmissionResult> SubmitBookingAsync(
        BookingForm form,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => SubmitBookingCoreAsync(form, cancellationToken));

    private async Task<SubmissionResult> SubmitBookingCoreAsync(
        BookingForm form,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            INSERT INTO parlour_bookings
                (id, full_name, email, phone, service_name, city, state, appointment_date, time_slot, notes, created_at_utc)
            VALUES
                (@id, @fullName, @email, @phone, @service, @city, @state, @appointmentDate, @timeSlot, @notes, UTC_TIMESTAMP());
            """,
            connection);

        var id = Guid.NewGuid().ToString("N");
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@fullName", form.FullName.Trim());
        command.Parameters.AddWithValue("@email", form.Email.Trim());
        command.Parameters.AddWithValue("@phone", form.Phone.Trim());
        command.Parameters.AddWithValue("@service", form.Service);
        command.Parameters.AddWithValue("@city", form.City.Trim());
        command.Parameters.AddWithValue("@state", form.State.Trim());
        command.Parameters.AddWithValue("@appointmentDate", form.AppointmentDate!.Value.ToDateTime(TimeOnly.MinValue));
        command.Parameters.AddWithValue("@timeSlot", form.TimeSlot);
        command.Parameters.AddWithValue("@notes", form.Notes.Trim());
        await command.ExecuteNonQueryAsync(cancellationToken);

        var subject = $"New appointment request - {form.Service}";
        var details = $"""
            A new appointment request was received.

            Name: {form.FullName}
            Email: {form.Email}
            Phone: {form.Phone}
            Service: {form.Service}
            Location: {form.City}, {form.State}
            Requested date: {form.AppointmentDate:dd MMM yyyy}
            Requested time: {form.TimeSlot} (local time)
            Notes: {form.Notes}

            Request ID: {id}
            """;

        var notification = await SendEmailsAsync(
            subject,
            details,
            form.Email,
            "Your appointment request is with Lakshmi Parlour",
            $"Hello {form.FullName},\n\nWe have received your request for {form.Service} in {form.City}, {form.State} on {form.AppointmentDate:dd MMM yyyy} at {form.TimeSlot} (local time). Our team will contact you to confirm availability.\n\nRequest ID: {id}\n\nLakshmi Parlour",
            cancellationToken);

        return notification;
    }

    public Task<SubmissionResult> SubmitContactAsync(
        ContactForm form,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => SubmitContactCoreAsync(form, cancellationToken));

    private async Task<SubmissionResult> SubmitContactCoreAsync(
        ContactForm form,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            INSERT INTO parlour_contact_messages
                (id, full_name, email, subject, message, created_at_utc)
            VALUES
                (@id, @fullName, @email, @subject, @message, UTC_TIMESTAMP());
            """,
            connection);

        var id = Guid.NewGuid().ToString("N");
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@fullName", form.FullName.Trim());
        command.Parameters.AddWithValue("@email", form.Email.Trim());
        command.Parameters.AddWithValue("@subject", form.Subject.Trim());
        command.Parameters.AddWithValue("@message", form.Message.Trim());
        await command.ExecuteNonQueryAsync(cancellationToken);

        var details = $"""
            A new contact message was received.

            Name: {form.FullName}
            Email: {form.Email}
            Subject: {form.Subject}

            Message:
            {form.Message}

            Request ID: {id}
            """;
        return await SendEmailsAsync(
            "Website enquiry received",
            details,
            form.Email,
            "We received your message",
            $"Hello {form.FullName},\n\nThank you for contacting Lakshmi Parlour. Your message has been received and our team will be in touch.\n\nRequest ID: {id}\n\nLakshmi Parlour",
            cancellationToken);
    }

    public Task RequestTestimonialOtpAsync(string email, CancellationToken cancellationToken) =>
        RequestTestimonialOtpCoreAsync(email, cancellationToken);

    public Task<SubmissionResult> SubmitTestimonialAsync(
        TestimonialForm form,
        string otp,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => SubmitTestimonialCoreAsync(form, otp, cancellationToken));

    private async Task<SubmissionResult> SubmitTestimonialCoreAsync(
        TestimonialForm form,
        string otp,
        CancellationToken cancellationToken)
    {
        VerifyTestimonialOtp(form.Email, otp);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            INSERT INTO parlour_testimonials
                (id, customer_name, email, city, service_name, rating, story,
                 publication_consent, is_approved, created_at_utc)
            VALUES
                (@id, @customerName, @email, @city, @service, @rating, @story,
                 1, 0, UTC_TIMESTAMP());
            """,
            connection);

        var id = Guid.NewGuid().ToString("N");
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@customerName", form.CustomerName.Trim());
        command.Parameters.AddWithValue("@email", form.Email.Trim());
        command.Parameters.AddWithValue("@city", form.City.Trim());
        command.Parameters.AddWithValue("@service", form.Service);
        command.Parameters.AddWithValue("@rating", form.Rating);
        command.Parameters.AddWithValue("@story", form.Story.Trim());
        await command.ExecuteNonQueryAsync(cancellationToken);

        var details = $"""
            A customer story is ready for moderation.

            Name: {form.CustomerName}
            Email: {form.Email}
            Location: {form.City}
            Service: {form.Service}
            Rating: {form.Rating}/5

            Story:
            {form.Story}

            Review ID: {id}
            """;
        return await SendEmailsAsync(
            "Customer story awaiting approval",
            details,
            form.Email,
            "Thank you for sharing your experience",
            $"Hello {form.CustomerName},\n\nThank you for sharing your experience with Lakshmi Parlour. Your story has been received and will only appear publicly after our team reviews it.\n\nLakshmi Parlour",
            cancellationToken);
    }

    private async Task RequestTestimonialOtpCoreAsync(string email, CancellationToken cancellationToken)
    {
        if (!MailAddress.TryCreate(email?.Trim(), out var address))
        {
            throw new ArgumentException("Enter a valid email address.", nameof(email));
        }

        var normalizedEmail = address.Address.Trim().ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;
        if (LastOtpRequests.TryGetValue(normalizedEmail, out var previousRequest) &&
            now - previousRequest < TimeSpan.FromSeconds(60))
        {
            throw new ParlourRateLimitException("Please wait a minute before requesting another verification code.");
        }

        LastOtpRequests[normalizedEmail] = now;
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        TestimonialOtps[normalizedEmail] = new OtpEntry(
            SHA256.HashData(Encoding.UTF8.GetBytes(code)),
            now.Add(OtpLifetime),
            0);

        var mailSettings = configuration.GetSection("SmtpSettings");
        var host = mailSettings["Host"];
        var username = mailSettings["Username"];
        var password = mailSettings["Password"];
        var fromEmail = mailSettings["FromEmail"];
        var fromName = mailSettings["FromName"];
        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(fromEmail))
        {
            TestimonialOtps.TryRemove(normalizedEmail, out _);
            LastOtpRequests.TryRemove(normalizedEmail, out _);
            throw new ParlourConfigurationException("Email verification is not configured on the server.");
        }

        var sent = await TrySendEmailAsync(
            host,
            mailSettings.GetValue("Port", 587),
            username,
            password,
            fromEmail,
            fromName,
            normalizedEmail,
            null,
            "Your Lakshmi Parlour verification code",
            $"Your one-time code is {code}. It expires in 10 minutes. If you did not request this, you can ignore this email.",
            mailSettings.GetValue("UseSsl", true),
            cancellationToken);
        if (!sent)
        {
            TestimonialOtps.TryRemove(normalizedEmail, out _);
            LastOtpRequests.TryRemove(normalizedEmail, out _);
            throw new ParlourServiceException(
                "The verification email could not be sent.",
                new SmtpException("SMTP delivery failed."));
        }
    }

    private static void VerifyTestimonialOtp(string email, string otp)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        if (!TestimonialOtps.TryGetValue(normalizedEmail, out var entry) ||
            entry.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            TestimonialOtps.TryRemove(normalizedEmail, out _);
            throw new ParlourOtpVerificationException("Request a new email verification code.");
        }

        var suppliedHash = SHA256.HashData(Encoding.UTF8.GetBytes(otp.Trim()));
        if (CryptographicOperations.FixedTimeEquals(entry.CodeHash, suppliedHash))
        {
            TestimonialOtps.TryRemove(normalizedEmail, out _);
            return;
        }

        var updated = entry with { Attempts = entry.Attempts + 1 };
        if (updated.Attempts >= 5)
        {
            TestimonialOtps.TryRemove(normalizedEmail, out _);
        }
        else
        {
            TestimonialOtps.TryUpdate(normalizedEmail, updated, entry);
        }

        throw new ParlourOtpVerificationException("The verification code is not valid.");
    }

    public Task<IReadOnlyList<ParlourTestimonial>> GetPendingTestimonialsAsync(
        string adminToken,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => GetPendingTestimonialsCoreAsync(adminToken, cancellationToken));

    private async Task<IReadOnlyList<ParlourTestimonial>> GetPendingTestimonialsCoreAsync(
        string adminToken,
        CancellationToken cancellationToken)
    {
        VerifyAdminToken(adminToken);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            SELECT id, customer_name, city, service_name, rating, story, is_sample
            FROM parlour_testimonials
            WHERE is_approved = 0 AND publication_consent = 1
            ORDER BY created_at_utc ASC;
            """,
            connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var testimonials = new List<ParlourTestimonial>();
        while (await reader.ReadAsync(cancellationToken))
        {
            testimonials.Add(new ParlourTestimonial(
                reader.GetString("id"),
                reader.GetString("customer_name"),
                reader.GetString("city"),
                reader.GetString("service_name"),
                reader.GetInt32("rating"),
                reader.GetString("story"),
                reader.GetBoolean("is_sample")));
        }

        return testimonials;
    }

    public Task<IReadOnlyList<ParlourTestimonial>> GetPublishedTestimonialsAsync(string adminToken, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand(
                """
                SELECT id, customer_name, city, service_name, rating, story, is_sample
                FROM parlour_testimonials
                WHERE is_sample = 0 AND is_approved = 1 AND publication_consent = 1
                ORDER BY created_at_utc DESC;
                """,
                connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var testimonials = new List<ParlourTestimonial>();
            while (await reader.ReadAsync(cancellationToken))
            {
                testimonials.Add(new ParlourTestimonial(
                    reader.GetString("id"),
                    reader.GetString("customer_name"),
                    reader.GetString("city"),
                    reader.GetString("service_name"),
                    reader.GetInt32("rating"),
                    reader.GetString("story"),
                    reader.GetBoolean("is_sample")));
            }

            return (IReadOnlyList<ParlourTestimonial>)testimonials;
        });

    public Task<IReadOnlyList<AdminDemoTestimonial>> GetDemoTestimonialsAsync(string adminToken, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand("SELECT id, customer_name, city, service_name, rating, story FROM parlour_testimonials WHERE is_sample = 1 ORDER BY created_at_utc DESC;", connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var stories = new List<AdminDemoTestimonial>();
            while (await reader.ReadAsync(cancellationToken))
                stories.Add(new AdminDemoTestimonial(reader.GetString("id"), reader.GetString("customer_name"), reader.GetString("city"), reader.GetString("service_name"), reader.GetInt32("rating"), reader.GetString("story")));
            return (IReadOnlyList<AdminDemoTestimonial>)stories;
        });

    public Task SaveDemoTestimonialAsync(string adminToken, AdminDemoTestimonial story, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            if (string.IsNullOrWhiteSpace(story.CustomerName) || story.CustomerName.Length > 100 ||
                string.IsNullOrWhiteSpace(story.City) || story.City.Length > 80 ||
                string.IsNullOrWhiteSpace(story.Service) || story.Service.Length > 80 ||
                story.Rating is < 1 or > 5 || string.IsNullOrWhiteSpace(story.Story) || story.Story.Length > 1200)
                throw new ArgumentException("Complete the guest story details and keep the story under 1,200 characters.");

            await using var connection = await OpenConnectionAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(story.Id))
            {
                await using var update = new MySqlCommand("UPDATE parlour_testimonials SET customer_name = @name, city = @city, service_name = @service, rating = @rating, story = @story WHERE id = @id AND is_sample = 1;", connection);
                AddDemoTestimonialParameters(update, story);
                update.Parameters.AddWithValue("@id", story.Id);
                if (await update.ExecuteNonQueryAsync(cancellationToken) == 0) throw new KeyNotFoundException("This demo story no longer exists.");
                return;
            }

            await using var insert = new MySqlCommand("INSERT INTO parlour_testimonials (id, customer_name, email, city, service_name, rating, story, publication_consent, is_approved, is_sample, created_at_utc) VALUES (@id, @name, 'demo@example.invalid', @city, @service, @rating, @story, 0, 1, 1, UTC_TIMESTAMP());", connection);
            AddDemoTestimonialParameters(insert, story);
            insert.Parameters.AddWithValue("@id", Guid.NewGuid().ToString("N"));
            await insert.ExecuteNonQueryAsync(cancellationToken);
        });

    private static void AddDemoTestimonialParameters(MySqlCommand command, AdminDemoTestimonial story)
    {
        command.Parameters.AddWithValue("@name", story.CustomerName.Trim());
        command.Parameters.AddWithValue("@city", story.City.Trim());
        command.Parameters.AddWithValue("@service", story.Service.Trim());
        command.Parameters.AddWithValue("@rating", story.Rating);
        command.Parameters.AddWithValue("@story", story.Story.Trim());
    }

    public Task DeleteDemoTestimonialAsync(string adminToken, string id, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand("DELETE FROM parlour_testimonials WHERE id = @id AND is_sample = 1;", connection);
            command.Parameters.AddWithValue("@id", id);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0) throw new KeyNotFoundException("This demo story no longer exists.");
        });

    public Task DeletePublishedTestimonialAsync(string adminToken, string id, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand("DELETE FROM parlour_testimonials WHERE id = @id AND is_sample = 0 AND is_approved = 1;", connection);
            command.Parameters.AddWithValue("@id", id);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0) throw new KeyNotFoundException("This published guest story no longer exists.");
        });

    public Task SetTestimonialApprovalAsync(
        string adminToken,
        string id,
        bool approved,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => SetTestimonialApprovalCoreAsync(adminToken, id, approved, cancellationToken));

    private async Task SetTestimonialApprovalCoreAsync(
        string adminToken,
        string id,
        bool approved,
        CancellationToken cancellationToken)
    {
        VerifyAdminToken(adminToken);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            approved
                ? "UPDATE parlour_testimonials SET is_approved = 1 WHERE id = @id AND is_approved = 0 AND publication_consent = 1;"
                : "DELETE FROM parlour_testimonials WHERE id = @id AND is_approved = 0;",
            connection);
        command.Parameters.AddWithValue("@id", id);
        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            throw new KeyNotFoundException("The pending review no longer exists.");
        }
    }

    public Task SaveImageAsync(
        string adminToken,
        string category,
        string altText,
        string contentType,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken,
        string? title = null,
        string? description = null) =>
        ExecuteDatabaseOperationAsync(() => SaveImageCoreAsync(
            adminToken, category, altText, contentType, content, cancellationToken, title, description));

    private async Task SaveImageCoreAsync(
        string adminToken,
        string category,
        string altText,
        string contentType,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken,
        string? title,
        string? description)
    {
        VerifyAdminToken(adminToken);

        if (string.IsNullOrWhiteSpace(category) || category.Length > 60 ||
            string.IsNullOrWhiteSpace(altText) ||
            altText.Length > 200 || (title?.Length ?? 0) > 160 || (description?.Length ?? 0) > 500 ||
            content.Length is < 12 or > 1_500_000 ||
            !HasValidImageSignature(contentType, content.Span))
        {
            throw new ArgumentException("Choose a supported photo under 1.5 MB and provide a short caption.");
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using (var categoryCheck = new MySqlCommand("SELECT 1 FROM parlour_settings WHERE setting_key = @galleryKey OR setting_key = @serviceKey LIMIT 1;", connection))
        {
            var serviceKey = category.StartsWith("svc-", StringComparison.Ordinal) ? category[4..] : category;
            categoryCheck.Parameters.AddWithValue("@galleryKey", $"gallery-category-{category}");
            categoryCheck.Parameters.AddWithValue("@serviceKey", $"service-category-{serviceKey}");
            if (await categoryCheck.ExecuteScalarAsync(cancellationToken) is null)
            {
                throw new ArgumentException("Choose an existing service or gallery category.");
            }
        }
        await using var orderCommand = new MySqlCommand(
            "SELECT COALESCE(MAX(display_order), 0) + 1 FROM parlour_images;",
            connection);
        var displayOrder = Convert.ToInt32(await orderCommand.ExecuteScalarAsync(cancellationToken));
        await using var command = new MySqlCommand(
            """
            INSERT INTO parlour_images
                (image_key, category, alt_text, content_type, base64_content, display_order, title, description)
            VALUES
                (@key, @category, @altText, @contentType, @base64, @displayOrder, @title, @description);
            """,
            connection);
        command.Parameters.AddWithValue("@key", $"user-{Guid.NewGuid():N}");
        command.Parameters.AddWithValue("@category", category);
        command.Parameters.AddWithValue("@altText", altText.Trim());
        command.Parameters.AddWithValue("@contentType", contentType);
        command.Parameters.AddWithValue("@base64", Convert.ToBase64String(content.Span));
        command.Parameters.AddWithValue("@displayOrder", displayOrder);
        command.Parameters.AddWithValue("@title", string.IsNullOrWhiteSpace(title) ? altText.Trim() : title.Trim());
        command.Parameters.AddWithValue("@description", description?.Trim() ?? "");
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task DeleteImageAsync(string adminToken, string key, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(() => DeleteImageCoreAsync(adminToken, key, cancellationToken));

    public Task SaveImageDetailsAsync(string adminToken, string key, string title, string description, bool isActive, string? replacementContentType, ReadOnlyMemory<byte>? replacementContent, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            if (string.IsNullOrWhiteSpace(key) || key.Length > 40 || string.IsNullOrWhiteSpace(title) || title.Length > 160 || description.Length > 500)
                throw new ArgumentException("Add an image title under 160 characters and a description under 500 characters.");
            if (replacementContent is { } replacement && (replacement.Length is < 12 or > 1_500_000 || !HasValidImageSignature(replacementContentType ?? "", replacement.Span)))
                throw new ArgumentException("Choose a valid JPEG, PNG or WebP photo under 1.5 MB.");
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using (var exists = new MySqlCommand("SELECT 1 FROM parlour_images WHERE image_key = @key LIMIT 1;", connection))
            {
                exists.Parameters.AddWithValue("@key", key);
                if (await exists.ExecuteScalarAsync(cancellationToken) is null) throw new KeyNotFoundException("This gallery image no longer exists.");
            }
            await using var command = new MySqlCommand("UPDATE parlour_images SET title = @title, description = @description, alt_text = @altText, is_active = @active, content_type = COALESCE(@contentType, content_type), base64_content = COALESCE(@base64, base64_content) WHERE image_key = @key;", connection);
            command.Parameters.AddWithValue("@title", title.Trim());
            command.Parameters.AddWithValue("@description", description.Trim());
            command.Parameters.AddWithValue("@altText", title.Trim());
            command.Parameters.AddWithValue("@active", isActive);
            command.Parameters.AddWithValue("@contentType", replacementContent is null ? DBNull.Value : replacementContentType!);
            command.Parameters.AddWithValue("@base64", replacementContent is null ? DBNull.Value : Convert.ToBase64String(replacementContent.Value.Span));
            command.Parameters.AddWithValue("@key", key);
            await command.ExecuteNonQueryAsync(cancellationToken);
        });

    private async Task DeleteImageCoreAsync(string adminToken, string key, CancellationToken cancellationToken)
    {
        VerifyAdminToken(adminToken);
        if (string.IsNullOrWhiteSpace(key) || key.Length > 40)
        {
            throw new ArgumentException("Choose a valid gallery photo.");
        }

        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using (var usage = new MySqlCommand(
            """
            SELECT EXISTS(
                SELECT 1 FROM parlour_services WHERE image_key = @key
                UNION ALL
                SELECT 1 FROM parlour_page_contents WHERE banner_image_key = @key
            );
            """,
            connection))
        {
            usage.Parameters.AddWithValue("@key", key);
            if (Convert.ToInt32(await usage.ExecuteScalarAsync(cancellationToken)) != 0)
            {
                throw new InvalidOperationException("This photo is assigned to a service or page banner. Unassign it before deleting.");
            }
        }

        await using var command = new MySqlCommand(
            "DELETE FROM parlour_images WHERE image_key = @key;",
            connection);
        command.Parameters.AddWithValue("@key", key);
        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            throw new KeyNotFoundException("The selected gallery photo no longer exists.");
        }
    }

    public Task<string> SignInAdminAsync(string email, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(adminSessions.SignIn(email, password));
    }

    public Task SignOutAdminAsync(string adminToken, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        adminSessions.Revoke(adminToken);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ParlourBooking>> GetBookingsAsync(
        string adminToken,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand(
                """
                SELECT id, full_name, email, phone, service_name, city, state, appointment_date,
                       time_slot, notes, status, amount, is_manual
                FROM parlour_bookings
                ORDER BY created_at_utc DESC;
                """,
                connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var bookings = new List<ParlourBooking>();
            while (await reader.ReadAsync(cancellationToken))
            {
                bookings.Add(new ParlourBooking(
                    reader.GetString("id"),
                    reader.GetString("full_name"),
                    reader.GetString("email"),
                    reader.GetString("phone"),
                    reader.GetString("service_name"),
                    reader.GetString("city"),
                    reader.GetString("state"),
                    DateOnly.FromDateTime(reader.GetDateTime("appointment_date")),
                    reader.GetString("time_slot"),
                    reader.GetString("notes"),
                    reader.GetString("status"),
                    reader.IsDBNull(reader.GetOrdinal("amount")) ? null : reader.GetDecimal("amount"),
                    reader.GetBoolean("is_manual")));
            }

            return (IReadOnlyList<ParlourBooking>)bookings;
        });

    public Task AddManualBookingAsync(string adminToken, ManualBookingForm booking, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            if (string.IsNullOrWhiteSpace(booking.FullName) || booking.FullName.Length > 100 ||
                booking.Email.Length > 254 || booking.Phone.Length is < 7 or > 20 ||
                string.IsNullOrWhiteSpace(booking.Service) || booking.Service.Length > 80 ||
                string.IsNullOrWhiteSpace(booking.City) || booking.City.Length > 80 ||
                string.IsNullOrWhiteSpace(booking.State) || booking.State.Length > 80 ||
                booking.AppointmentDate is null || string.IsNullOrWhiteSpace(booking.TimeSlot) || booking.TimeSlot.Length > 40 ||
                booking.Notes.Length > 1000 || booking.Amount is < 0 or > 9_999_999 ||
                booking.Status is not ("New" or "Confirmed" or "Completed" or "Cancelled"))
                throw new ArgumentException("Complete the required booking details and check the amount and status.");

            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand(
                "INSERT INTO parlour_bookings (id, full_name, email, phone, service_name, city, state, appointment_date, time_slot, notes, status, amount, is_manual, created_at_utc) VALUES (@id, @name, @email, @phone, @service, @city, @state, @date, @time, @notes, @status, @amount, 1, UTC_TIMESTAMP());",
                connection);
            command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString("N"));
            command.Parameters.AddWithValue("@name", booking.FullName.Trim());
            command.Parameters.AddWithValue("@email", booking.Email.Trim());
            command.Parameters.AddWithValue("@phone", booking.Phone.Trim());
            command.Parameters.AddWithValue("@service", booking.Service.Trim());
            command.Parameters.AddWithValue("@city", booking.City.Trim());
            command.Parameters.AddWithValue("@state", booking.State.Trim());
            command.Parameters.AddWithValue("@date", booking.AppointmentDate.Value.ToDateTime(TimeOnly.MinValue));
            command.Parameters.AddWithValue("@time", booking.TimeSlot.Trim());
            command.Parameters.AddWithValue("@notes", booking.Notes.Trim());
            command.Parameters.AddWithValue("@status", booking.Status);
            command.Parameters.AddWithValue("@amount", booking.Amount is null ? DBNull.Value : booking.Amount.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        });

    public Task SetBookingStatusAsync(
        string adminToken,
        string id,
        string status,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            status = status == "Pending" ? "New" : status;
            if (status is not ("New" or "Confirmed" or "Completed" or "Cancelled"))
            {
                throw new ArgumentException("Choose a valid booking status.");
            }

            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand(
                "UPDATE parlour_bookings SET status = @status WHERE id = @id;",
                connection);
            command.Parameters.AddWithValue("@status", status);
            command.Parameters.AddWithValue("@id", id);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                throw new KeyNotFoundException("The booking no longer exists.");
            }
        });

    public Task<IReadOnlyList<ParlourContactMessage>> GetContactMessagesAsync(
        string adminToken,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand(
                """
                SELECT id, full_name, email, subject, message, created_at_utc
                FROM parlour_contact_messages
                ORDER BY created_at_utc DESC
                LIMIT 200;
                """,
                connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var messages = new List<ParlourContactMessage>();
            while (await reader.ReadAsync(cancellationToken))
            {
                var createdAt = DateTime.SpecifyKind(reader.GetDateTime("created_at_utc"), DateTimeKind.Utc);
                messages.Add(new ParlourContactMessage(
                    reader.GetString("id"),
                    reader.GetString("full_name"),
                    reader.GetString("email"),
                    reader.GetString("subject"),
                    reader.GetString("message"),
                    new DateTimeOffset(createdAt)));
            }

            return (IReadOnlyList<ParlourContactMessage>)messages;
        });

    public async Task SendCustomerEmailAsync(
        string adminToken,
        string email,
        string subject,
        string message,
        CancellationToken cancellationToken)
    {
        VerifyAdminToken(adminToken);
        if (!MailAddress.TryCreate(email?.Trim(), out var recipient) ||
            string.IsNullOrWhiteSpace(subject) ||
            subject.Length > 180 ||
            string.IsNullOrWhiteSpace(message) ||
            message.Length > 5000)
        {
            throw new ArgumentException("Enter a valid recipient, subject and message.");
        }

        var mailSettings = configuration.GetSection("SmtpSettings");
        var host = mailSettings["Host"];
        var username = mailSettings["Username"];
        var password = mailSettings["Password"];
        var fromEmail = mailSettings["FromEmail"];
        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(fromEmail))
        {
            throw new ParlourConfigurationException("Customer email is not configured on the server.");
        }

        var sent = await TrySendEmailAsync(
            host,
            mailSettings.GetValue("Port", 587),
            username,
            password,
            fromEmail,
            mailSettings["FromName"],
            recipient.Address,
            null,
            subject.Trim(),
            message.Trim(),
            mailSettings.GetValue("UseSsl", true),
            cancellationToken);
        if (!sent)
        {
            throw new ParlourServiceException("The customer email could not be sent.", new SmtpException("SMTP delivery failed."));
        }
    }

    public Task<IReadOnlyList<BeautyService>> GetAllServicesAsync(
        string adminToken,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand(
                """
                SELECT service_id, service_name, category, description, icon, display_order, is_active, price, image_key
                FROM parlour_services
                ORDER BY display_order, service_name;
                """,
                connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var services = new List<BeautyService>();
            while (await reader.ReadAsync(cancellationToken))
            {
                services.Add(ReadBeautyService(reader));
            }

            return (IReadOnlyList<BeautyService>)services;
        });

    public Task<IReadOnlyList<ParlourCategory>> GetServiceCategoriesAsync(string adminToken, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            var legacyNames = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var command = new MySqlCommand("SELECT DISTINCT category FROM parlour_services ORDER BY category;", connection))
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                while (await reader.ReadAsync(cancellationToken)) legacyNames.Add(reader.GetString(0));
            var categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            await using (var command = new MySqlCommand("SELECT setting_key, setting_value FROM parlour_settings WHERE setting_key LIKE 'service-category-%' AND setting_key NOT LIKE 'service-category-active-%' ORDER BY setting_value;", connection))
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                while (await reader.ReadAsync(cancellationToken)) categories[reader.GetString(0)["service-category-".Length..]] = reader.GetString(1);
            foreach (var name in legacyNames)
                if (!categories.Values.Contains(name, StringComparer.OrdinalIgnoreCase)) categories.TryAdd(SlugifyCategory(name), name);
            var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            await using (var command = new MySqlCommand("SELECT setting_key, setting_value FROM parlour_settings WHERE setting_key LIKE 'service-category-active-%';", connection))
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
                while (await reader.ReadAsync(cancellationToken)) states[reader.GetString(0)["service-category-active-".Length..]] = reader.GetString(1) != "0";
            return (IReadOnlyList<ParlourCategory>)categories.Select(pair => new ParlourCategory(pair.Key, pair.Value, !states.TryGetValue(pair.Key, out var active) || active)).OrderBy(category => category.Name).ToList();
        });

    public Task<IReadOnlyList<ParlourCategory>> GetGalleryCategoriesAsync(string adminToken, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand("SELECT category.setting_key, category.setting_value, COALESCE(active.setting_value, '1') AS is_active FROM parlour_settings category LEFT JOIN parlour_settings active ON active.setting_key = CONCAT('gallery-category-active-', SUBSTRING(category.setting_key, 18)) WHERE category.setting_key LIKE 'gallery-category-%' AND category.setting_key NOT LIKE 'gallery-category-active-%' ORDER BY category.setting_value;", connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var categories = new List<ParlourCategory>();
            while (await reader.ReadAsync(cancellationToken))
            {
                var key = reader.GetString(0)["gallery-category-".Length..];
                categories.Add(new ParlourCategory(key, reader.GetString(1), reader.GetString(2) != "0"));
            }
            return (IReadOnlyList<ParlourCategory>)categories;
        });

    public Task AddCategoryAsync(string adminToken, string categoryType, string name, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            var type = categoryType == "service" ? "service" : categoryType == "gallery" ? "gallery" : throw new ArgumentException("Invalid category type.");
            var trimmed = name?.Trim() ?? "";
            if (trimmed.Length is < 2 or > 40) throw new ArgumentException("Category name must be between 2 and 40 characters.");
            var slug = SlugifyCategory(trimmed);
            if (slug.Length == 0) throw new ArgumentException("Enter a category name containing letters or numbers.");
            await using var connection = await OpenConnectionAsync(cancellationToken);
            await using var command = new MySqlCommand("INSERT INTO parlour_settings (setting_key, setting_value) VALUES (@key, @value) ON DUPLICATE KEY UPDATE setting_value = VALUES(setting_value);", connection);
            command.Parameters.AddWithValue("@key", $"{type}-category-{slug}");
            command.Parameters.AddWithValue("@value", trimmed);
            await command.ExecuteNonQueryAsync(cancellationToken);
        });

    public Task SaveCategoryAsync(string adminToken, string categoryType, string key, string oldName, string name, bool isActive, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            var type = categoryType == "service" ? "service" : categoryType == "gallery" ? "gallery" : throw new ArgumentException("Invalid category type.");
            var normalizedKey = SlugifyCategory(key);
            var trimmed = name?.Trim() ?? "";
            if (normalizedKey.Length is < 1 or > 40 || trimmed.Length is < 2 or > 40) throw new ArgumentException("Category name must be between 2 and 40 characters.");
            await using var connection = await OpenConnectionAsync(cancellationToken);
            if (type == "service" && !string.Equals(oldName, trimmed, StringComparison.Ordinal))
            {
                await using var rename = new MySqlCommand("UPDATE parlour_services SET category = @newName WHERE category = @oldName;", connection);
                rename.Parameters.AddWithValue("@newName", trimmed);
                rename.Parameters.AddWithValue("@oldName", oldName);
                await rename.ExecuteNonQueryAsync(cancellationToken);
            }
            await using var command = new MySqlCommand("INSERT INTO parlour_settings (setting_key, setting_value) VALUES (@key, @name) ON DUPLICATE KEY UPDATE setting_value = VALUES(setting_value);", connection);
            command.Parameters.AddWithValue("@key", $"{type}-category-{normalizedKey}");
            command.Parameters.AddWithValue("@name", trimmed);
            await command.ExecuteNonQueryAsync(cancellationToken);
            await using var state = new MySqlCommand("INSERT INTO parlour_settings (setting_key, setting_value) VALUES (@key, @active) ON DUPLICATE KEY UPDATE setting_value = VALUES(setting_value);", connection);
            state.Parameters.AddWithValue("@key", $"{type}-category-active-{normalizedKey}");
            state.Parameters.AddWithValue("@active", isActive ? "1" : "0");
            await state.ExecuteNonQueryAsync(cancellationToken);
        });

    public Task DeleteCategoryAsync(string adminToken, string categoryType, string key, CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            var type = categoryType == "service" ? "service" : categoryType == "gallery" ? "gallery" : throw new ArgumentException("Invalid category type.");
            await using var connection = await OpenConnectionAsync(cancellationToken);
            if (type == "gallery")
            {
                await using var usage = new MySqlCommand("SELECT COUNT(*) FROM parlour_images WHERE category = @key;", connection);
                usage.Parameters.AddWithValue("@key", key);
                if (Convert.ToInt32(await usage.ExecuteScalarAsync(cancellationToken)) > 0) throw new InvalidOperationException("This collection contains photos. Move or remove them before deleting the collection.");
            }
            else
            {
                await using var usage = new MySqlCommand("SELECT COUNT(*) FROM parlour_services WHERE category = COALESCE((SELECT setting_value FROM parlour_settings WHERE setting_key = @settingKey), '') OR LOWER(REPLACE(category, ' ', '-')) = @slug;", connection);
                usage.Parameters.AddWithValue("@settingKey", $"service-category-{SlugifyCategory(key)}");
                usage.Parameters.AddWithValue("@slug", SlugifyCategory(key));
                if (Convert.ToInt32(await usage.ExecuteScalarAsync(cancellationToken)) > 0) throw new InvalidOperationException("Services use this type. Reassign them before deleting it.");
            }
            await using var command = new MySqlCommand("DELETE FROM parlour_settings WHERE setting_key = @key;", connection);
            command.Parameters.AddWithValue("@key", $"{type}-category-{SlugifyCategory(key)}");
            await command.ExecuteNonQueryAsync(cancellationToken);
            await using var state = new MySqlCommand("DELETE FROM parlour_settings WHERE setting_key = @key;", connection);
            state.Parameters.AddWithValue("@key", $"{type}-category-active-{SlugifyCategory(key)}");
            await state.ExecuteNonQueryAsync(cancellationToken);
        });

    private static string SlugifyCategory(string value) =>
        string.Join('-', value.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(character => char.IsAsciiLetterOrDigit(character) || character == '-')
            .Aggregate(new System.Text.StringBuilder(), (builder, character) => builder.Append(character)).ToString().Trim('-');

    public Task SaveServiceAsync(
        string adminToken,
        BeautyService service,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            if (string.IsNullOrWhiteSpace(service.Id) || service.Id.Length > 40 ||
                string.IsNullOrWhiteSpace(service.Name) || service.Name.Length > 80 ||
                string.IsNullOrWhiteSpace(service.Category) || service.Category.Length > 40 ||
                string.IsNullOrWhiteSpace(service.Description) || service.Description.Length > 500 ||
                service.Icon.Length > 20 || service.DisplayOrder is < 0 or > 1000 ||
                service.Price is < 0 or > 9_999_999 ||
                service.ImageKey.Length > 40 ||
                (!string.IsNullOrEmpty(service.ImageKey) && !service.ImageKey.StartsWith("user-", StringComparison.Ordinal)))
            {
                throw new ArgumentException("Complete the service name, category and description.");
            }

            await using var connection = await OpenConnectionAsync(cancellationToken);
            if (!string.IsNullOrEmpty(service.ImageKey))
            {
                await using var imageCheck = new MySqlCommand(
                    "SELECT 1 FROM parlour_images WHERE image_key = @key LIMIT 1;",
                    connection);
                imageCheck.Parameters.AddWithValue("@key", service.ImageKey.Trim());
                if (await imageCheck.ExecuteScalarAsync(cancellationToken) is null)
                {
                    throw new ArgumentException("Choose an existing uploaded photo for this service.");
                }
            }

            await using var command = new MySqlCommand(
                """
                INSERT INTO parlour_services
                    (service_id, service_name, category, description, icon, display_order, is_active, price, image_key)
                VALUES
                    (@id, @name, @category, @description, @icon, @displayOrder, @isActive, @price, @imageKey)
                ON DUPLICATE KEY UPDATE
                    service_name = VALUES(service_name),
                    category = VALUES(category),
                    description = VALUES(description),
                    icon = VALUES(icon),
                    display_order = VALUES(display_order),
                    is_active = VALUES(is_active),
                    price = VALUES(price),
                    image_key = VALUES(image_key);
                """,
                connection);
            command.Parameters.AddWithValue("@id", service.Id.Trim());
            command.Parameters.AddWithValue("@name", service.Name.Trim());
            command.Parameters.AddWithValue("@category", service.Category.Trim());
            command.Parameters.AddWithValue("@description", service.Description.Trim());
            command.Parameters.AddWithValue("@icon", string.IsNullOrWhiteSpace(service.Icon) ? "✿" : service.Icon.Trim());
            command.Parameters.AddWithValue("@displayOrder", service.DisplayOrder);
            command.Parameters.AddWithValue("@isActive", service.IsActive);
            command.Parameters.AddWithValue("@price", service.Price is null ? 40000m : service.Price.Value);
            command.Parameters.AddWithValue("@imageKey", service.ImageKey.Trim());
            await command.ExecuteNonQueryAsync(cancellationToken);
        });

    public Task SaveBusinessProfileAsync(
        string adminToken,
        BusinessProfile profile,
        CancellationToken cancellationToken) =>
        ExecuteDatabaseOperationAsync(async () =>
        {
            VerifyAdminToken(adminToken);
            if (string.IsNullOrWhiteSpace(profile.BusinessName) || profile.BusinessName.Length > 120 ||
                profile.Phone.Length > 40 || profile.Email.Length > 254 ||
                profile.Address.Length > 250 || profile.City.Length > 80 ||
                profile.State.Length > 80 || profile.WhatsApp.Length > 40 ||
                profile.Instagram.Length > 250 || profile.WorkingHours.Length > 200 ||
                profile.LogoImageKey.Length > 40 ||
                (!string.IsNullOrEmpty(profile.LogoImageKey) && !profile.LogoImageKey.StartsWith("user-", StringComparison.Ordinal)))
            {
                throw new ArgumentException("Review the business contact details and try again.");
            }

            var allowedPageKeys = new HashSet<string>(
                ["home", "booking", "services", "about", "gallery", "testimonials", "contact"],
                StringComparer.Ordinal);
            if (profile.PageContents.Count > allowedPageKeys.Count ||
                profile.PageContents.Any(page =>
                    !allowedPageKeys.Contains(page.PageKey) ||
                    string.IsNullOrWhiteSpace(page.Title) ||
                    page.Title.Length > 160 ||
                    page.Eyebrow.Length > 100 ||
                    page.Accent.Length > 160 ||
                    page.Intro.Length > 500 ||
                    page.Body.Length > 2000 ||
                    page.BannerImageKey.Length > 40 || page.HtmlContent.Length > 1_000_000 ||
                    (!string.IsNullOrEmpty(page.BannerImageKey) &&
                     !page.BannerImageKey.StartsWith("user-", StringComparison.Ordinal))) ||
                profile.PageContents.Select(page => page.PageKey).Distinct(StringComparer.Ordinal).Count() != profile.PageContents.Count)
            {
                throw new ArgumentException("Review the page copy, banner image and page selection.");
            }

            await using var connection = await OpenConnectionAsync(cancellationToken);
            foreach (var page in profile.PageContents.Where(page => !string.IsNullOrEmpty(page.BannerImageKey)))
            {
                await using var imageCheck = new MySqlCommand(
                    "SELECT 1 FROM parlour_images WHERE image_key = @key LIMIT 1;",
                    connection);
                imageCheck.Parameters.AddWithValue("@key", page.BannerImageKey.Trim());
                if (await imageCheck.ExecuteScalarAsync(cancellationToken) is null)
                {
                    throw new ArgumentException($"Choose an existing uploaded photo for the {page.PageKey} page banner.");
                }
            }

            if (!string.IsNullOrEmpty(profile.LogoImageKey))
            {
                await using var logoCheck = new MySqlCommand(
                    "SELECT 1 FROM parlour_images WHERE image_key = @key LIMIT 1;",
                    connection);
                logoCheck.Parameters.AddWithValue("@key", profile.LogoImageKey.Trim());
                if (await logoCheck.ExecuteScalarAsync(cancellationToken) is null)
                {
                    throw new ArgumentException("Choose an existing uploaded photo for the site logo.");
                }
            }

            await using var command = new MySqlCommand(
                """
                INSERT INTO parlour_business_profile
                    (profile_id, business_name, phone, email, address, city, state, whatsapp, instagram, working_hours, logo_image_key)
                VALUES
                    (1, @name, @phone, @email, @address, @city, @state, @whatsapp, @instagram, @hours, @logoImageKey)
                ON DUPLICATE KEY UPDATE
                    business_name = VALUES(business_name),
                    phone = VALUES(phone),
                    email = VALUES(email),
                    address = VALUES(address),
                    city = VALUES(city),
                    state = VALUES(state),
                    whatsapp = VALUES(whatsapp),
                    instagram = VALUES(instagram),
                    working_hours = VALUES(working_hours),
                    logo_image_key = VALUES(logo_image_key);
                """,
                connection);
            command.Parameters.AddWithValue("@name", profile.BusinessName.Trim());
            command.Parameters.AddWithValue("@phone", profile.Phone.Trim());
            command.Parameters.AddWithValue("@email", profile.Email.Trim());
            command.Parameters.AddWithValue("@address", profile.Address.Trim());
            command.Parameters.AddWithValue("@city", profile.City.Trim());
            command.Parameters.AddWithValue("@state", profile.State.Trim());
            command.Parameters.AddWithValue("@whatsapp", profile.WhatsApp.Trim());
            command.Parameters.AddWithValue("@instagram", profile.Instagram.Trim());
            command.Parameters.AddWithValue("@hours", profile.WorkingHours.Trim());
            command.Parameters.AddWithValue("@logoImageKey", profile.LogoImageKey.Trim());
            await command.ExecuteNonQueryAsync(cancellationToken);

            foreach (var page in profile.PageContents)
            {
                await using var pageCommand = new MySqlCommand(
                    """
                    INSERT INTO parlour_page_contents
                        (page_key, eyebrow, title, accent, intro, body, banner_image_key, html_content)
                    VALUES
                        (@key, @eyebrow, @title, @accent, @intro, @body, @imageKey, @htmlContent)
                    ON DUPLICATE KEY UPDATE
                        eyebrow = VALUES(eyebrow),
                        title = VALUES(title),
                        accent = VALUES(accent),
                        intro = VALUES(intro),
                        body = VALUES(body),
                        banner_image_key = VALUES(banner_image_key),
                        html_content = VALUES(html_content);
                    """,
                    connection);
                pageCommand.Parameters.AddWithValue("@key", page.PageKey);
                pageCommand.Parameters.AddWithValue("@eyebrow", page.Eyebrow.Trim());
                pageCommand.Parameters.AddWithValue("@title", page.Title.Trim());
                pageCommand.Parameters.AddWithValue("@accent", page.Accent.Trim());
                pageCommand.Parameters.AddWithValue("@intro", page.Intro.Trim());
                pageCommand.Parameters.AddWithValue("@body", page.Body.Trim());
                pageCommand.Parameters.AddWithValue("@imageKey", page.BannerImageKey.Trim());
                pageCommand.Parameters.AddWithValue("@htmlContent", page.HtmlContent ?? "");
                await pageCommand.ExecuteNonQueryAsync(cancellationToken);
            }
        });

    private static async Task<IReadOnlyList<ParlourPageContent>> GetPageContentsAsync(
        MySqlConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand(
            """
            SELECT page_key, eyebrow, title, accent, intro, body, banner_image_key, html_content
            FROM parlour_page_contents
            ORDER BY FIELD(page_key, 'home', 'services', 'about', 'gallery', 'testimonials', 'contact');
            """,
            connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var pages = new List<ParlourPageContent>();
        while (await reader.ReadAsync(cancellationToken))
        {
            pages.Add(new ParlourPageContent(
                reader.GetString("page_key"),
                reader.GetString("eyebrow"),
                reader.GetString("title"),
                reader.GetString("accent"),
                reader.GetString("intro"),
                reader.GetString("body"),
                reader.GetString("banner_image_key"),
                reader.GetString("html_content")));
        }

        return pages;
    }

    private async Task<T> ExecuteDatabaseOperationAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (MySqlException exception)
        {
            logger.LogError(exception, "A parlour database operation failed.");
            throw new ParlourServiceException("The parlour database operation failed.", exception);
        }
    }

    private async Task ExecuteDatabaseOperationAsync(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (MySqlException exception)
        {
            logger.LogError(exception, "A parlour database operation failed.");
            throw new ParlourServiceException("The parlour database operation failed.", exception);
        }
    }

    private async Task<MySqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ParlourConfigurationException(
                "The database is not configured. Set ConnectionStrings__DefaultConnection on the server.");
        }

        var connection = new MySqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Makes the tables and starter content, once for each site.</summary>
    public async Task CreateAsync()
    {
        await using var connection = await OpenConnectionAsync(CancellationToken.None);
        await EnsureSchemaAsync(connection, CancellationToken.None);
    }

    private static async Task EnsureSchemaAsync(MySqlConnection connection, CancellationToken cancellationToken)
    {
        var statements = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS parlour_bookings (
                id CHAR(32) NOT NULL PRIMARY KEY,
                full_name VARCHAR(100) NOT NULL,
                email VARCHAR(254) NOT NULL,
                phone VARCHAR(20) NOT NULL,
                service_name VARCHAR(80) NOT NULL,
                city VARCHAR(80) NOT NULL,
                state VARCHAR(80) NOT NULL,
                appointment_date DATE NOT NULL,
                time_slot VARCHAR(30) NOT NULL,
                notes VARCHAR(1000) NOT NULL,
                status VARCHAR(20) NOT NULL DEFAULT 'New',
                amount DECIMAL(10,2) NULL,
                is_manual TINYINT(1) NOT NULL DEFAULT 0,
                created_at_utc DATETIME NOT NULL,
                INDEX ix_parlour_bookings_created_at (created_at_utc)
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS parlour_contact_messages (
                id CHAR(32) NOT NULL PRIMARY KEY,
                full_name VARCHAR(100) NOT NULL,
                email VARCHAR(254) NOT NULL,
                subject VARCHAR(120) NOT NULL,
                message VARCHAR(2000) NOT NULL,
                created_at_utc DATETIME NOT NULL,
                INDEX ix_parlour_contact_created_at (created_at_utc)
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS parlour_images (
                image_key VARCHAR(40) NOT NULL PRIMARY KEY,
                category VARCHAR(40) NOT NULL DEFAULT 'studio',
                alt_text VARCHAR(200) NOT NULL,
                content_type VARCHAR(80) NOT NULL,
                base64_content LONGTEXT NOT NULL,
                display_order INT NOT NULL,
                is_active TINYINT(1) NOT NULL DEFAULT 1,
                title VARCHAR(160) NOT NULL DEFAULT '',
                description VARCHAR(500) NOT NULL DEFAULT ''
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS parlour_testimonials (
                id CHAR(32) NOT NULL PRIMARY KEY,
                customer_name VARCHAR(100) NOT NULL,
                email VARCHAR(254) NOT NULL,
                city VARCHAR(80) NOT NULL,
                service_name VARCHAR(80) NOT NULL,
                rating TINYINT NOT NULL,
                story VARCHAR(1200) NOT NULL,
                publication_consent TINYINT(1) NOT NULL,
                is_approved TINYINT(1) NOT NULL DEFAULT 0,
                is_sample TINYINT(1) NOT NULL DEFAULT 0,
                created_at_utc DATETIME NOT NULL,
                INDEX ix_parlour_testimonials_visibility (is_approved, publication_consent, created_at_utc)
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS parlour_services (
                service_id VARCHAR(40) NOT NULL PRIMARY KEY,
                service_name VARCHAR(80) NOT NULL,
                category VARCHAR(40) NOT NULL,
                description VARCHAR(500) NOT NULL,
                icon VARCHAR(20) NOT NULL DEFAULT '✿',
                display_order INT NOT NULL DEFAULT 0,
                is_active TINYINT(1) NOT NULL DEFAULT 1,
                price DECIMAL(10,2) NULL,
                image_key VARCHAR(40) NOT NULL DEFAULT ''
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS parlour_business_profile (
                profile_id TINYINT NOT NULL PRIMARY KEY,
                business_name VARCHAR(120) NOT NULL,
                phone VARCHAR(40) NOT NULL,
                email VARCHAR(254) NOT NULL,
                address VARCHAR(250) NOT NULL,
                city VARCHAR(80) NOT NULL,
                state VARCHAR(80) NOT NULL,
                whatsapp VARCHAR(40) NOT NULL,
                instagram VARCHAR(250) NOT NULL,
                working_hours VARCHAR(200) NOT NULL,
                logo_image_key VARCHAR(40) NOT NULL DEFAULT ''
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS parlour_page_contents (
                page_key VARCHAR(40) NOT NULL PRIMARY KEY,
                eyebrow VARCHAR(100) NOT NULL DEFAULT '',
                title VARCHAR(160) NOT NULL,
                accent VARCHAR(160) NOT NULL DEFAULT '',
                intro VARCHAR(500) NOT NULL DEFAULT '',
                body VARCHAR(2000) NOT NULL DEFAULT '',
                banner_image_key VARCHAR(40) NOT NULL DEFAULT '',
                html_content LONGTEXT NOT NULL
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """,
            """
            CREATE TABLE IF NOT EXISTS parlour_settings (
                setting_key VARCHAR(60) NOT NULL PRIMARY KEY,
                setting_value VARCHAR(200) NOT NULL
            ) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
            """
        };

        foreach (var statement in statements)
        {
            await using var command = new MySqlCommand(statement, connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var category in new[] { ("studio", "Studio"), ("skin", "Skin rituals"), ("hair", "Hair & styling"), ("bridal", "Bridal artistry"), ("makeup", "Makeup") })
        {
            await using var seed = new MySqlCommand("INSERT IGNORE INTO parlour_settings (setting_key, setting_value) VALUES (@key, @value);", connection);
            seed.Parameters.AddWithValue("@key", $"gallery-category-{category.Item1}");
            seed.Parameters.AddWithValue("@value", category.Item2);
            await seed.ExecuteNonQueryAsync(cancellationToken);
        }

        await EnsureColumnAsync(connection, "parlour_images", "category", "VARCHAR(40) NOT NULL DEFAULT 'studio'", cancellationToken);
        await using (var imageCategorySize = new MySqlCommand("ALTER TABLE parlour_images MODIFY category VARCHAR(60) NOT NULL DEFAULT 'studio';", connection))
            await imageCategorySize.ExecuteNonQueryAsync(cancellationToken);
        await EnsureColumnAsync(connection, "parlour_images", "is_active", "TINYINT(1) NOT NULL DEFAULT 1", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_images", "title", "VARCHAR(160) NOT NULL DEFAULT ''", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_images", "description", "VARCHAR(500) NOT NULL DEFAULT ''", cancellationToken);
        await using (var imageTitles = new MySqlCommand("UPDATE parlour_images SET title = alt_text WHERE title = '';", connection))
            await imageTitles.ExecuteNonQueryAsync(cancellationToken);
        await EnsureColumnAsync(connection, "parlour_bookings", "status", "VARCHAR(20) NOT NULL DEFAULT 'New'", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_bookings", "amount", "DECIMAL(10,2) NULL", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_bookings", "is_manual", "TINYINT(1) NOT NULL DEFAULT 0", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_testimonials", "is_sample", "TINYINT(1) NOT NULL DEFAULT 0", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_services", "price", "DECIMAL(10,2) NULL", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_services", "image_key", "VARCHAR(40) NOT NULL DEFAULT ''", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_business_profile", "logo_image_key", "VARCHAR(40) NOT NULL DEFAULT ''", cancellationToken);
        await EnsureColumnAsync(connection, "parlour_page_contents", "html_content", "LONGTEXT NOT NULL", cancellationToken);

        await using (var profileCommand = new MySqlCommand(
            """
            INSERT IGNORE INTO parlour_business_profile
                (profile_id, business_name, phone, email, address, city, state, whatsapp, instagram, working_hours)
            VALUES
                (1, 'Lakshmi Parlour', '', '', '', 'Bengaluru', 'Karnataka', '', '', 'By appointment');
            """,
            connection))
        {
            await profileCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        var pageDefaults = new[]
        {
            new ParlourPageContent("home", "A Bengaluru beauty house", "Feel like yourself.", "Only more radiant.", "Considered beauty, a gentler pace, and a little time that’s just for you. Come as you are; leave feeling wonderfully, unmistakably you.", "Appointment requests welcome from Bengaluru and across India.", ""),
            new ParlourPageContent("booking", "Your time, your way", "Let’s find your", "little moment.", "Share your service, preferred time and location. We’ll contact you to confirm availability.", "", ""),
            new ParlourPageContent("services", "The service edit", "A little care,", "just for you.", "Thoughtful beauty for everyday rituals and the days that stay with you. Tell us what you have in mind and we’ll help you find the right appointment.", "Service details and prices are confirmed with you before booking.", ""),
            new ParlourPageContent("about", "A little about us", "Beauty feels best", "when it feels like you.", "A warm welcome, a thoughtful conversation and care that leaves room for your own kind of beautiful.", "Lakshmi Parlour is rooted in Bengaluru and welcomes enquiries from across India.", ""),
            new ParlourPageContent("gallery", "The gallery", "Little details.", "Lovely moments.", "A growing collection of our beauty studio, our creative direction and the details that make a visit feel personal.", "Gallery photographs are added and managed by the parlour.", ""),
            new ParlourPageContent("testimonials", "Guest stories", "Kind words,", "when they’re yours.", "Every experience is personal. We share guest stories only with permission, and only after our team has reviewed them.", "Stories are submitted by verified guests and approved by the parlour.", ""),
            new ParlourPageContent("contact", "A warm hello", "We’re listening.", "What’s on your mind?", "Ask a question, share an idea or tell us what you’re looking for. Our team will be in touch.", "We’re based in Bengaluru, Karnataka, and welcome enquiries from all over India.", "")
        };
        foreach (var page in pageDefaults)
        {
            await using var pageCommand = new MySqlCommand(
                """
                INSERT IGNORE INTO parlour_page_contents
                    (page_key, eyebrow, title, accent, intro, body, banner_image_key)
                VALUES
                    (@key, @eyebrow, @title, @accent, @intro, @body, '');
                """,
                connection);
            pageCommand.Parameters.AddWithValue("@key", page.PageKey);
            pageCommand.Parameters.AddWithValue("@eyebrow", page.Eyebrow);
            pageCommand.Parameters.AddWithValue("@title", page.Title);
            pageCommand.Parameters.AddWithValue("@accent", page.Accent);
            pageCommand.Parameters.AddWithValue("@intro", page.Intro);
            pageCommand.Parameters.AddWithValue("@body", page.Body);
            await pageCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        // Keep a useful, editable starter menu in new installations. Existing
        // administrator-managed services are preserved by INSERT IGNORE.
        var starterServices = new (string Id, string Name, string Category, string Description, int Order)[]
        {
            ("bridal-hd", "Bridal HD Makeup", "Bridal", "A polished, camera-ready bridal look tailored to your features, outfit and celebration.", 1),
            ("bridal-airbrush", "Bridal Airbrush Makeup", "Bridal", "A lightweight airbrush finish planned around your skin, venue and preferred level of coverage.", 2),
            ("bridal-ultra-hd", "Bridal Ultra HD Makeup", "Bridal", "A refined high-definition bridal look, with a personal consultation to plan the finish.", 3),
            ("bridal-ultra-hd-plus", "Bridal Ultra HD Plus", "Bridal", "An elevated bridal makeup option with time to plan the look and finishing details.", 4),
            ("engagement-hd", "Engagement Makeup", "Engagement", "Makeup for engagement celebrations, planned to complement your outfit and event.", 5),
            ("engagement-airbrush", "Engagement Airbrush Makeup", "Engagement", "A light airbrush finish for engagement portraits and celebrations.", 6),
            ("mehendi-makeup", "Mehendi Makeup", "Wedding celebrations", "A joyful, long-wearing look for mehendi and pre-wedding celebrations.", 7),
            ("reception-makeup", "Reception Makeup", "Wedding celebrations", "A reception look designed around your outfit, lighting and personal style.", 8),
            ("party-hd", "Party Makeup", "Occasion makeup", "Event makeup for parties and special occasions, with a finish chosen for your plans.", 9),
            ("party-airbrush", "Party Airbrush Makeup", "Occasion makeup", "A smooth airbrush option for parties, celebrations and evening events.", 10),
            ("celebrity-makeup", "Celebrity Makeup", "Makeup artistry", "A camera-ready makeup service for appearances, shoots and special events.", 11),
            ("fashion-makeup", "Fashion Makeup", "Makeup artistry", "Creative makeup for fashion shoots, portfolios and editorial concepts.", 12),
            ("commercial-makeup", "Commercial and Ad Makeup", "Makeup artistry", "Makeup support for advertising, commercial shoots and production days.", 13),
            ("family-makeup", "Family Makeup", "Wedding celebrations", "Makeup for family members attending weddings and celebrations.", 14),
            ("groom-makeup", "Groom Makeup", "Wedding celebrations", "Natural-looking grooming and camera-ready finishing for the groom.", 15),
            ("bridal-hair", "Bridal Hair Styling", "Hair styling", "Bridal hair styling coordinated with your outfit, jewellery and chosen makeup look.", 16),
            ("hair-styling", "Hair Styling", "Hair styling", "Occasion and event hair styling, shaped around your hair and the look you want.", 17),
            ("saree-draping", "Saree Draping", "Wedding styling", "Saree draping for weddings and special occasions, with pleats and finishing secured for your event.", 18),
            ("pre-bridal", "Pre-Bridal Preparation", "Pre-bridal", "A consultation to plan beauty appointments and preparation in the lead-up to your wedding.", 19),
            ("bridal-basic", "Classic Bridal Makeup", "Bridal", "A classic bridal makeup look with products and finish chosen to suit your preferences and celebration.", 20),
            ("bridal-signature", "Bridal Signature Makeup", "Bridal", "A signature bridal look planned around your features, outfit and ceremony.", 21),
            ("engagement-ultra-hd", "Engagement Ultra HD Makeup", "Engagement", "A high-definition finish for engagement celebrations and photographs.", 22),
            ("engagement-ultra-hd-plus", "Engagement Ultra HD Plus", "Engagement", "An elevated high-definition engagement look with a dedicated planning conversation.", 23),
            ("engagement-signature", "Engagement Signature Makeup", "Engagement", "A signature look for your engagement, shaped around your style and event.", 24),
            ("party-ultra-hd", "Party Ultra HD Makeup", "Occasion makeup", "A high-definition makeup finish for parties and special occasions.", 25),
            ("party-ultra-hd-plus", "Party Ultra HD Plus", "Occasion makeup", "An elevated high-definition look for an occasion or celebration.", 26),
            ("party-basic", "Classic Party Makeup", "Occasion makeup", "A classic makeup service for parties, gatherings and celebrations.", 27),
            ("family-hd", "Family HD Makeup", "Wedding celebrations", "Camera-ready makeup for family members attending a wedding or celebration.", 28),
            ("family-airbrush", "Family Airbrush Makeup", "Wedding celebrations", "An airbrush makeup option for family members at weddings and events.", 29),
            ("groom-hd", "Groom HD Makeup", "Wedding celebrations", "Subtle high-definition grooming and makeup for wedding photography.", 30),
            ("groom-airbrush", "Groom Airbrush Makeup", "Wedding celebrations", "A lightweight airbrush finish for the groom on the wedding day.", 31),
            ("celebrity-bridal", "Celebrity Bridal Makeup", "Makeup artistry", "A bespoke bridal makeup consultation and artist service for your celebration.", 32),
            ("celebrity-engagement", "Celebrity Engagement Makeup", "Makeup artistry", "An occasion makeup look for engagement celebrations and portraits.", 33),
            ("celebrity-party", "Celebrity Party Makeup", "Makeup artistry", "A tailored camera-ready makeup service for parties and events.", 34),
            ("bridal-package", "Bridal Makeup Package", "Bridal", "Discuss a tailored bridal package with the services and event schedule you need.", 35),
            ("bridal-engagement-package", "Bridal and Engagement Package", "Wedding celebrations", "Plan coordinated bridal and engagement services with the parlour team.", 36),
            ("reception-airbrush", "Reception Airbrush Makeup", "Wedding celebrations", "An airbrush makeup option for reception looks and photography.", 37),
            ("groom-basic", "Classic Groom Makeup", "Wedding celebrations", "Natural grooming and finishing for a polished wedding day look.", 38)
        };
        foreach (var service in starterServices)
        {
            await using var serviceCommand = new MySqlCommand(
                """
                INSERT IGNORE INTO parlour_services
                    (service_id, service_name, category, description, icon, display_order, is_active, price, image_key)
                VALUES (@id, @name, @category, @description, '✳', @order, 1, NULL, '');
                """,
                connection);
            serviceCommand.Parameters.AddWithValue("@id", service.Id);
            serviceCommand.Parameters.AddWithValue("@name", service.Name);
            serviceCommand.Parameters.AddWithValue("@category", service.Category);
            serviceCommand.Parameters.AddWithValue("@description", service.Description);
            serviceCommand.Parameters.AddWithValue("@order", service.Order);
            await serviceCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!await HasSettingAsync(connection, "photo-removal-v4", cancellationToken))
        {
            await using (var delete = new MySqlCommand(
                """
                DELETE FROM parlour_images
                WHERE image_key IN ('hero','skin','hair','bridal','makeup','skin-ritual','bridal-makeup',
                    'studio-01','studio-02','studio-03','studio-04','studio-05','studio-06');
                """,
                connection))
            {
                await delete.ExecuteNonQueryAsync(cancellationToken);
            }
            await AddSettingAsync(connection, "photo-removal-v4", "done", cancellationToken);
        }

        if (!await HasSettingAsync(connection, "service-seed-v2", cancellationToken))
        {
            var defaultServices = new[]
            {
                ("skin", "Skin rituals", "Skin", "Facials and skin-focused care shaped around your preferences.", "✳", 1),
                ("hair", "Hair & styling", "Hair", "Hair care and occasion styling with a personal touch.", "❋", 2),
                ("bridal", "Bridal artistry", "Bridal", "Bridal styling and finishing touches planned around your day.", "✿", 3),
                ("bridal-makeup", "Bridal makeup", "Bridal", "A makeup consultation and bridal look tailored to your features and celebration.", "✧", 4),
                ("nails", "Hands & nails", "Nails", "Manicure, pedicure and nail-care appointments.", "◌", 5),
                ("makeup", "Makeup", "Makeup", "Party, engagement and occasion makeup.", "✧", 6),
                ("personal", "Personal care", "Other", "Tell us what you have in mind and we’ll help.", "❀", 7)
            };
            foreach (var item in defaultServices)
            {
                await using var command = new MySqlCommand(
                    """
                    INSERT IGNORE INTO parlour_services
                        (service_id, service_name, category, description, icon, display_order, is_active)
                    VALUES (@id, @name, @category, @description, @icon, @displayOrder, 1);
                    """,
                    connection);
                command.Parameters.AddWithValue("@id", item.Item1);
                command.Parameters.AddWithValue("@name", item.Item2);
                command.Parameters.AddWithValue("@category", item.Item3);
                command.Parameters.AddWithValue("@description", item.Item4);
                command.Parameters.AddWithValue("@icon", item.Item5);
                command.Parameters.AddWithValue("@displayOrder", item.Item6);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await AddSettingAsync(connection, "service-seed-v2", "done", cancellationToken);
        }

        if (!await HasSettingAsync(connection, "service-seed-v3", cancellationToken))
        {
            var bridalServices = new[]
            {
                ("bridal-consultation", "Bridal beauty consultation", "Bridal", "A planning conversation to explore your preferences, outfits, schedule and the look you want for your celebration.", "✿", 8),
                ("bridal-trial", "Bridal makeup trial", "Bridal", "A dedicated trial to refine your bridal makeup look before the wedding day.", "✧", 9),
                ("engagement-makeup", "Engagement makeup", "Bridal", "Camera-ready makeup for engagement ceremonies and pre-wedding celebrations.", "✧", 10),
                ("mehndi-makeup", "Mehndi ceremony makeup", "Bridal", "A fresh, celebration-ready makeup look for your mehndi or haldi function.", "❋", 11),
                ("reception-makeup", "Reception makeup", "Bridal", "A distinct reception look, planned to complement your outfit, jewellery and event.", "✿", 12),
                ("pre-bridal-care", "Pre-bridal skin care", "Pre-Bridal", "A gentle skin-care appointment planned ahead of your celebration, based on your needs.", "✳", 13),
                ("bridal-hair", "Bridal hair styling", "Bridal", "Wedding-day hair styling planned to complement your makeup, outfit and chosen accessories.", "❋", 14)
            };
            foreach (var item in bridalServices)
            {
                await using var command = new MySqlCommand(
                    """
                    INSERT IGNORE INTO parlour_services
                        (service_id, service_name, category, description, icon, display_order, is_active)
                    VALUES (@id, @name, @category, @description, @icon, @displayOrder, 1);
                    """,
                    connection);
                command.Parameters.AddWithValue("@id", item.Item1);
                command.Parameters.AddWithValue("@name", item.Item2);
                command.Parameters.AddWithValue("@category", item.Item3);
                command.Parameters.AddWithValue("@description", item.Item4);
                command.Parameters.AddWithValue("@icon", item.Item5);
                command.Parameters.AddWithValue("@displayOrder", item.Item6);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await AddSettingAsync(connection, "service-seed-v3", "done", cancellationToken);
        }

        if (!await HasSettingAsync(connection, "service-seed-v4", cancellationToken))
        {
            var occasionServices = new[]
            {
                ("airbrush-bridal-makeup", "Airbrush bridal makeup", "Bridal", "A lightweight bridal makeup option planned around your skin preferences, outfit and celebration.", "✧", 15),
                ("saree-draping", "Saree draping", "Bridal", "Saree draping and finishing for wedding ceremonies, receptions and special occasions.", "❋", 16),
                ("occasion-hair-styling", "Occasion hair styling", "Hair", "Personalised hair styling for celebrations and special events.", "❋", 17),
                ("guest-makeup", "Wedding guest makeup", "Makeup", "A polished, event-ready makeup look for wedding guests and family celebrations.", "✧", 18)
            };
            foreach (var item in occasionServices)
            {
                await using var command = new MySqlCommand(
                    """
                    INSERT IGNORE INTO parlour_services
                        (service_id, service_name, category, description, icon, display_order, is_active)
                    VALUES (@id, @name, @category, @description, @icon, @displayOrder, 1);
                    """,
                    connection);
                command.Parameters.AddWithValue("@id", item.Item1);
                command.Parameters.AddWithValue("@name", item.Item2);
                command.Parameters.AddWithValue("@category", item.Item3);
                command.Parameters.AddWithValue("@description", item.Item4);
                command.Parameters.AddWithValue("@icon", item.Item5);
                command.Parameters.AddWithValue("@displayOrder", item.Item6);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await AddSettingAsync(connection, "service-seed-v4", "done", cancellationToken);
        }

        if (!await HasSettingAsync(connection, "testimonial-demo-v2", cancellationToken))
        {
            await using (var removeExamples = new MySqlCommand(
                "DELETE FROM parlour_testimonials WHERE is_sample = 1;",
                connection))
            {
                await removeExamples.ExecuteNonQueryAsync(cancellationToken);
            }

            var examples = new[]
            {
                ("Sample Story", "Bengaluru", "Skin rituals", "Illustrative demo content only. Replace this with a real guest story shared with their permission."),
                ("Sample Story", "Mysuru", "Hair & styling", "Illustrative demo content only. This is not a real customer review."),
                ("Sample Story", "Chennai", "Bridal artistry", "Illustrative demo content only. Publish real guest feedback only after email verification and consent."),
                ("Sample Story", "Hyderabad", "Bridal makeup", "Illustrative demo content only. Replace with a verified guest's own words before using as social proof."),
                ("Sample Story", "Kochi", "Makeup", "Illustrative demo content only. This is not an actual customer testimonial.")
            };
            foreach (var example in examples)
            {
                await using var command = new MySqlCommand(
                    """
                    INSERT IGNORE INTO parlour_testimonials
                        (id, customer_name, email, city, service_name, rating, story,
                         publication_consent, is_approved, is_sample, created_at_utc)
                    VALUES
                        (@id, @name, 'demo@example.invalid', @city, @service, 5, @story, 0, 1, 1, UTC_TIMESTAMP());
                    """,
                    connection);
                command.Parameters.AddWithValue("@id", Guid.NewGuid().ToString("N"));
                command.Parameters.AddWithValue("@name", example.Item1);
                command.Parameters.AddWithValue("@city", example.Item2);
                command.Parameters.AddWithValue("@service", example.Item3);
                command.Parameters.AddWithValue("@story", example.Item4);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await AddSettingAsync(connection, "testimonial-demo-v2", "done", cancellationToken);
        }

        if (!await HasSettingAsync(connection, "gallery-demo-v3", cancellationToken))
        {
            await using (var removeExtraDemo = new MySqlCommand("DELETE FROM parlour_images WHERE image_key = 'demo-gallery-makeup-02';", connection))
            {
                await removeExtraDemo.ExecuteNonQueryAsync(cancellationToken);
            }

            static string? TryReadImageBase64(string fileName)
            {
                var candidates = new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "wwwroot", "images", fileName),
                    Path.Combine(AppContext.BaseDirectory, "wwwroot", "_content", "LakshmiBeautyParlour.Shared", "images", fileName),
                    Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "KarshCMS.Shared", "modules", "apps", "LakshmiBeautyParlour", "wwwroot", "images", fileName)),
                    Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "KarshCMS.Shared", "modules", "apps", "LakshmiBeautyParlour", "wwwroot", "images", fileName))
                };
                foreach (var path in candidates)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            return Convert.ToBase64String(File.ReadAllBytes(path));
                        }
                    }
                    catch
                    {
                        // Ignore unreadable candidate paths and continue.
                    }
                }

                return null;
            }

            var galleryDemos = new (string Key, string Category, string Title, string Alt, string Description, string FileName, int Order)[]
            {
                ("demo-gallery-studio-01", "studio", "Traditional studio makeup session", "Traditional woman receiving studio makeup session", "A realistic traditional makeup session prepared in the studio for a graceful finish.", "makeup-artist.jpg", 110),
                ("demo-gallery-studio-02", "studio", "Bridal preparation portrait", "Traditional bridal preparation makeup portrait", "An elegant bridal preparation moment highlighting traditional makeup artistry.", "bridal-beauty.jpg", 109),
                ("demo-gallery-skin-01", "skin", "Pre-makeup skin glow ritual", "Traditional bridal skin glow before makeup", "A fresh, glowing skin preparation look before traditional occasion makeup.", "engagement-makeup.jpg", 108),
                ("demo-gallery-skin-02", "skin", "Radiant festive skin finish", "Traditional festive makeup with radiant skin finish", "A smooth, radiant skin finish complementing traditional women makeup styling.", "party-makeup.jpg", 107),
                ("demo-gallery-hair-01", "hair", "Traditional bridal hairstyle", "Traditional bridal hairstyle with elegant makeup", "A classic bridal hairstyle paired with refined traditional makeup details.", "bridal-hair.jpg", 106),
                ("demo-gallery-hair-02", "hair", "Saree draping and makeup look", "Traditional saree draping with festive makeup", "A graceful saree draping and hair styling look completed with traditional makeup.", "saree-draping.jpg", 105),
                ("demo-gallery-bridal-01", "bridal", "Classic bridal makeup look", "Classic traditional bridal makeup portrait", "A timeless bridal makeup look with traditional detailing and a polished finish.", "bridal-beauty.jpg", 104),
                ("demo-gallery-bridal-02", "bridal", "Elegant engagement makeup look", "Elegant traditional engagement makeup portrait", "An elegant engagement-ready traditional makeup look with soft, radiant tones.", "engagement-makeup.jpg", 103),
                ("demo-gallery-makeup-01", "makeup", "Festive occasion makeup glow", "Traditional festive occasion makeup look", "A vibrant traditional occasion makeup look with a camera-ready festive glow.", "party-makeup.jpg", 102)
            };

            foreach (var demo in galleryDemos)
            {
                var content = TryReadImageBase64(demo.FileName);
                if (string.IsNullOrWhiteSpace(content))
                {
                    continue;
                }

                await using var command = new MySqlCommand(
                    """
                    INSERT INTO parlour_images
                        (image_key, category, alt_text, content_type, base64_content, is_active, title, description, display_order)
                    VALUES
                        (@key, @category, @alt, 'image/jpeg', @content, 1, @title, @description, @displayOrder)
                    ON DUPLICATE KEY UPDATE
                        category = VALUES(category),
                        alt_text = VALUES(alt_text),
                        content_type = VALUES(content_type),
                        base64_content = VALUES(base64_content),
                        is_active = VALUES(is_active),
                        title = VALUES(title),
                        description = VALUES(description),
                        display_order = VALUES(display_order);
                    """,
                    connection);
                command.Parameters.AddWithValue("@key", demo.Key);
                command.Parameters.AddWithValue("@category", demo.Category);
                command.Parameters.AddWithValue("@alt", demo.Alt);
                command.Parameters.AddWithValue("@content", content);
                command.Parameters.AddWithValue("@title", demo.Title);
                command.Parameters.AddWithValue("@description", demo.Description);
                command.Parameters.AddWithValue("@displayOrder", demo.Order);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await AddSettingAsync(connection, "gallery-demo-v1", "done", cancellationToken);
            await AddSettingAsync(connection, "gallery-demo-v2", "done", cancellationToken);
            await AddSettingAsync(connection, "gallery-demo-v3", "done", cancellationToken);
        }

        await using var defaultServicePrices = new MySqlCommand("UPDATE parlour_services SET price = 40000 WHERE price IS NULL;", connection);
        await defaultServicePrices.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task EnsureColumnAsync(
        MySqlConnection connection,
        string table,
        string column,
        string definition,
        CancellationToken cancellationToken)
    {
        await using var check = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND COLUMN_NAME = @column;
            """,
            connection);
        check.Parameters.AddWithValue("@table", table);
        check.Parameters.AddWithValue("@column", column);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(cancellationToken)) == 0)
        {
            await using var alter = new MySqlCommand($"ALTER TABLE `{table}` ADD COLUMN `{column}` {definition};", connection);
            await alter.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<bool> HasSettingAsync(
        MySqlConnection connection,
        string key,
        CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand(
            "SELECT COUNT(*) FROM parlour_settings WHERE setting_key = @key;",
            connection);
        command.Parameters.AddWithValue("@key", key);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken)) != 0;
    }

    private static async Task AddSettingAsync(
        MySqlConnection connection,
        string key,
        string value,
        CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand(
            "INSERT IGNORE INTO parlour_settings (setting_key, setting_value) VALUES (@key, @value);",
            connection);
        command.Parameters.AddWithValue("@key", key);
        command.Parameters.AddWithValue("@value", value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private void VerifyAdminToken(string token)
    {
        if (!adminSessions.IsValid(token))
        {
            throw new UnauthorizedAccessException("The studio session has expired. Sign in again.");
        }
    }

    private static bool HasValidImageSignature(string contentType, ReadOnlySpan<byte> content)
    {
        return contentType switch
        {
            "image/jpeg" => content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF,
            "image/png" => content[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            "image/webp" => content[..4].SequenceEqual("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8),
            _ => false
        };
    }

    private async Task<SubmissionResult> SendEmailsAsync(
        string subject,
        string details,
        string customerEmail,
        string confirmationSubject,
        string confirmationBody,
        CancellationToken cancellationToken)
    {
        var mailSettings = configuration.GetSection("SmtpSettings");
        var host = mailSettings["Host"];
        var username = mailSettings["Username"];
        var password = mailSettings["Password"];
        var fromEmail = mailSettings["FromEmail"];
        var fromName = mailSettings["FromName"];
        var recipient = mailSettings["ContactRecipient"];

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(fromEmail) ||
            string.IsNullOrWhiteSpace(recipient))
        {
            logger.LogError("SMTP settings are incomplete. Configure the SmtpSettings environment variables.");
            return new SubmissionResult(false, false);
        }

        var port = mailSettings.GetValue("Port", 587);
        var useSsl = mailSettings.GetValue("UseSsl", true);
        var teamNotified = await TrySendEmailAsync(
            host, port, username, password, fromEmail, fromName, recipient, customerEmail,
            subject, details, useSsl, cancellationToken);

        var customerAcknowledged = false;
        if (teamNotified)
        {
            customerAcknowledged = await TrySendEmailAsync(
                host, port, username, password, fromEmail, fromName, customerEmail, null,
                confirmationSubject, confirmationBody, useSsl, cancellationToken);
        }

        return new SubmissionResult(teamNotified, customerAcknowledged);
    }

#pragma warning disable CA1416 // The database service runs in Web/MAUI server processes, never in browser WebAssembly.
    private async Task<bool> TrySendEmailAsync(
        string host,
        int port,
        string username,
        string password,
        string fromEmail,
        string? fromName,
        string recipient,
        string? replyTo,
        string subject,
        string body,
        bool useSsl,
        CancellationToken cancellationToken)
    {
        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(fromEmail, string.IsNullOrWhiteSpace(fromName) ? "Lakshmi Parlour" : fromName),
                Subject = subject,
                Body = body,
                IsBodyHtml = false,
                BodyEncoding = Encoding.UTF8,
                SubjectEncoding = Encoding.UTF8
            };
            message.To.Add(new MailAddress(recipient));
            if (!string.IsNullOrWhiteSpace(replyTo))
            {
                message.ReplyToList.Add(new MailAddress(replyTo));
            }

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = useSsl,
                Credentials = new NetworkCredential(username, password),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 15000
            };
            await client.SendMailAsync(message, cancellationToken);
            return true;
        }
        catch (SmtpException exception)
        {
            logger.LogError(exception, "Email delivery failed for a parlour form submission.");
            return false;
        }
    }
#pragma warning restore CA1416

    private static BeautyService ReadBeautyService(MySqlDataReader reader) =>
        new(
            reader.GetString("service_id"),
            reader.GetString("service_name"),
            reader.GetString("category"),
            reader.GetString("description"),
            reader.GetString("icon"),
            reader.GetInt32("display_order"),
            reader.GetBoolean("is_active"),
            reader.IsDBNull(reader.GetOrdinal("price")) ? null : reader.GetDecimal("price"),
            reader.GetString("image_key"));

    private sealed record OtpEntry(byte[] CodeHash, DateTimeOffset ExpiresAtUtc, int Attempts);
}

