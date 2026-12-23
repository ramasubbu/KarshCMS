using System.ComponentModel.DataAnnotations;

namespace LakshmiBeautyParlour.Shared.Services;

public sealed class BookingForm : IValidatableObject
{
    [Required, StringLength(100)]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, RegularExpression(@"^(?:\+91[\s-]?)?[6-9](?:[\s-]?\d){9}$", ErrorMessage = "Enter a valid Indian mobile number.")]
    public string Phone { get; set; } = "";

    [Required, StringLength(80)]
    public string Service { get; set; } = "";

    [Required, StringLength(80)]
    public string City { get; set; } = "";

    [Required, StringLength(80)]
    public string State { get; set; } = "";

    [Required]
    public DateOnly? AppointmentDate { get; set; }

    [Required]
    public string TimeSlot { get; set; } = "";

    [StringLength(1000)]
    public string Notes { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please agree to be contacted about your request.")]
    public bool Consent { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TimeSlot is not ("Morning · 9 am – 12 pm" or "Afternoon · 12 pm – 4 pm" or "Evening · 4 pm – 7 pm"))
        {
            yield return new ValidationResult("Choose one of the listed time windows.", [nameof(TimeSlot)]);
        }

        if (AppointmentDate is { } date && date < DateOnly.FromDateTime(DateTime.Today))
        {
            yield return new ValidationResult("Choose today or a future date.", [nameof(AppointmentDate)]);
        }
    }
}

public sealed class ManualBookingForm
{
    [Required, StringLength(100)] public string FullName { get; set; } = "";
    [EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, StringLength(20)] public string Phone { get; set; } = "";
    [Required, StringLength(80)] public string Service { get; set; } = "";
    [Required, StringLength(80)] public string City { get; set; } = "";
    [Required, StringLength(80)] public string State { get; set; } = "";
    [Required] public DateOnly? AppointmentDate { get; set; }
    [Required, StringLength(40)] public string TimeSlot { get; set; } = "Morning";
    [StringLength(1000)] public string Notes { get; set; } = "";
    [Range(0, 9999999)] public decimal? Amount { get; set; }
    [Required] public string Status { get; set; } = "New";
}

public sealed class ContactForm
{
    [Required, StringLength(100)]
    public string FullName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, StringLength(120)]
    public string Subject { get; set; } = "";

    [Required, StringLength(2000, MinimumLength = 10)]
    public string Message { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please agree to be contacted about your message.")]
    public bool Consent { get; set; }
}

public sealed class TestimonialForm : IValidatableObject
{
    [Required, StringLength(100)]
    public string CustomerName { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [Required, StringLength(80)]
    public string City { get; set; } = "";

    [Required, StringLength(80)]
    public string Service { get; set; } = "";

    [Range(1, 5)]
    public int Rating { get; set; } = 5;

    [Required, StringLength(1200, MinimumLength = 20)]
    public string Story { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please agree before we consider publishing your story.")]
    public bool PublicationConsent { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        yield break;
    }
}

public sealed record BeautyService(
    string Id,
    string Name,
    string Category,
    string Description,
    string Icon,
    int DisplayOrder,
    bool IsActive,
    decimal? Price,
    string ImageKey);

public sealed record ParlourCategory(string Key, string Name, bool IsActive = true);

public sealed record ParlourPageContent(
    string PageKey,
    string Eyebrow,
    string Title,
    string Accent,
    string Intro,
    string Body,
    string BannerImageKey,
    string HtmlContent = "");

public sealed record BusinessProfile(
    string BusinessName,
    string Phone,
    string Email,
    string Address,
    string City,
    string State,
    string WhatsApp,
    string Instagram,
    string WorkingHours,
    string LogoImageKey = "")
{
    public IReadOnlyList<ParlourPageContent> PageContents { get; init; } = [];
}

public sealed record ParlourBooking(
    string Id,
    string FullName,
    string Email,
    string Phone,
    string Service,
    string City,
    string State,
    DateOnly AppointmentDate,
    string TimeSlot,
    string Notes,
    string Status,
    decimal? Amount = null,
    bool IsManual = false);

public sealed record AdminDemoTestimonial(
    string Id,
    string CustomerName,
    string City,
    string Service,
    int Rating,
    string Story);

public sealed record ParlourContactMessage(
    string Id,
    string FullName,
    string Email,
    string Subject,
    string Message,
    DateTimeOffset CreatedAtUtc);

public sealed record PagedTestimonials(
    IReadOnlyList<ParlourTestimonial> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ParlourImage(
    string Key,
    string Category,
    string AltText,
    string ContentType,
    string Base64Content,
    bool IsActive = true,
    string Title = "",
    string Description = "");

public sealed record PagedParlourImages(
    IReadOnlyList<ParlourImage> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ParlourTestimonial(
    string Id,
    string CustomerName,
    string City,
    string Service,
    int Rating,
    string Story,
    bool IsSample = false);

public sealed record SubmissionResult(bool TeamNotified, bool CustomerAcknowledged);

public sealed class ParlourConfigurationException(string message) : Exception(message)
{
}

public sealed class ParlourServiceException(string message, Exception innerException)
    : Exception(message, innerException)
{
}

public sealed class ParlourOtpVerificationException(string message) : Exception(message)
{
}

public sealed class ParlourRateLimitException(string message) : Exception(message)
{
}
