using System.ComponentModel.DataAnnotations;

namespace LakshmiBeautyParlour.Shared.Services;

/// <summary>Booking details submitted by a guest.</summary>
public sealed record CreateBookingRequest
{
    [Required, StringLength(100)]
    public required string FullName { get; init; }

    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }

    [Required, StringLength(20)]
    public required string Phone { get; init; }

    [Required, StringLength(80)]
    public required string Service { get; init; }

    [Required, StringLength(80)]
    public required string City { get; init; }

    [Required, StringLength(80)]
    public required string State { get; init; }

    public required DateTimeOffset AppointmentDate { get; init; }

    [Required, StringLength(40)]
    public required string TimeSlot { get; init; }

    [StringLength(1000)]
    public string Notes { get; init; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Consent is required.")]
    public bool Consent { get; init; }
}

/// <summary>A guest message sent to the parlour.</summary>
public sealed record CreateContactRequest
{
    [Required, StringLength(100)]
    public required string FullName { get; init; }

    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }

    [Required, StringLength(120)]
    public required string Subject { get; init; }

    [Required, StringLength(2000, MinimumLength = 10)]
    public required string Message { get; init; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Consent is required.")]
    public bool Consent { get; init; }
}

/// <summary>Request to email a testimonial verification code.</summary>
public sealed record RequestTestimonialOtpRequest
{
    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }
}

/// <summary>A testimonial submitted after email verification.</summary>
public sealed record CreateTestimonialRequest
{
    [Required, StringLength(100)]
    public required string CustomerName { get; init; }

    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }

    [Required, StringLength(80)]
    public required string City { get; init; }

    [Required, StringLength(80)]
    public required string Service { get; init; }

    [Range(1, 5)]
    public int Rating { get; init; }

    [Required, StringLength(1200, MinimumLength = 20)]
    public required string Story { get; init; }

    [Required, RegularExpression(@"^\d{6}$")]
    public required string Otp { get; init; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Publication consent is required.")]
    public bool PublicationConsent { get; init; }
}

/// <summary>Credentials used to open the private content studio.</summary>
public sealed record AdminSignInRequest
{
    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }

    [Required, StringLength(200, MinimumLength = 1)]
    public required string Password { get; init; }
}

/// <summary>Short-lived access token returned to an authenticated studio session.</summary>
public sealed record AdminSessionResponse(string AccessToken, DateTimeOffset ExpiresAtUtc);

/// <summary>New image content for the parlour gallery.</summary>
public sealed record SaveGalleryImageRequest
{
    [Required, StringLength(40)]
    public required string Category { get; init; }

    [Required, StringLength(200)]
    public required string AltText { get; init; }

    [Required, StringLength(80)]
    public required string ContentType { get; init; }

    [Required]
    public required string Base64Content { get; init; }
}

/// <summary>Changes the state of a booking request.</summary>
public sealed record SetBookingStatusRequest
{
    [Required, StringLength(20)]
    public required string Status { get; init; }
}

/// <summary>Email content sent by the administrator to a customer.</summary>
public sealed record SendCustomerEmailRequest
{
    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }

    [Required, StringLength(180)]
    public required string Subject { get; init; }

    [Required, StringLength(5000)]
    public required string Message { get; init; }
}

/// <summary>Service information saved in the content studio.</summary>
public sealed record SaveBeautyServiceRequest
{
    [Required, StringLength(40)]
    public required string Id { get; init; }

    [Required, StringLength(80)]
    public required string Name { get; init; }

    [Required, StringLength(40)]
    public required string Category { get; init; }

    [Required, StringLength(500)]
    public required string Description { get; init; }

    [StringLength(20)]
    public string Icon { get; init; } = "✿";

    [Range(0, 1000)]
    public int DisplayOrder { get; init; }

    [Range(typeof(decimal), "0", "9999999")]
    public decimal? Price { get; init; }

    [StringLength(40)]
    public string ImageKey { get; init; } = "";

    public bool IsActive { get; init; }
}

/// <summary>Business contact information saved in the content studio.</summary>
public sealed record SaveBusinessProfileRequest
{
    [Required, StringLength(120)]
    public required string BusinessName { get; init; }

    [StringLength(40)]
    public string Phone { get; init; } = "";

    [EmailAddress, StringLength(254)]
    public string Email { get; init; } = "";

    [StringLength(250)]
    public string Address { get; init; } = "";

    [StringLength(80)]
    public string City { get; init; } = "";

    [StringLength(80)]
    public string State { get; init; } = "";

    [StringLength(40)]
    public string WhatsApp { get; init; } = "";

    [StringLength(250)]
    public string Instagram { get; init; } = "";

    [StringLength(200)]
    public string WorkingHours { get; init; } = "";

    [StringLength(40)]
    public string LogoImageKey { get; init; } = "";

    public IReadOnlyList<SaveParlourPageContentRequest> PageContents { get; init; } = [];
}

/// <summary>Page copy and banner settings saved in the content studio.</summary>
public sealed record SaveParlourPageContentRequest
{
    [Required, StringLength(40)]
    public required string PageKey { get; init; }

    [StringLength(100)]
    public string Eyebrow { get; init; } = "";

    [Required, StringLength(160)]
    public required string Title { get; init; }

    [StringLength(160)]
    public string Accent { get; init; } = "";

    [StringLength(500)]
    public string Intro { get; init; } = "";

    [StringLength(2000)]
    public string Body { get; init; } = "";

    [StringLength(40)]
    public string BannerImageKey { get; init; } = "";

    [StringLength(1000000)]
    public string HtmlContent { get; init; } = "";
}
