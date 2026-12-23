namespace LakshmiBeautyParlour.Shared.Services;

public interface IParlourService
{
    Task<IReadOnlyList<ParlourImage>> GetImagesAsync(int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourCategory>> GetActiveGalleryCategoriesAsync(CancellationToken cancellationToken);
    Task<PagedParlourImages> GetAdminImagesPageAsync(string adminToken, int page, int pageSize, CancellationToken cancellationToken);
    Task<PagedParlourImages> GetAdminImagesPageByCategoryAsync(string adminToken, string category, int page, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourTestimonial>> GetApprovedTestimonialsAsync(int take, CancellationToken cancellationToken);
    Task<PagedTestimonials> GetApprovedTestimonialsPageAsync(int page, int pageSize, CancellationToken cancellationToken);
    Task<IReadOnlyList<BeautyService>> GetServicesAsync(CancellationToken cancellationToken);
    Task<BusinessProfile> GetBusinessProfileAsync(CancellationToken cancellationToken);
    Task<SubmissionResult> SubmitBookingAsync(BookingForm form, CancellationToken cancellationToken);
    Task<SubmissionResult> SubmitContactAsync(ContactForm form, CancellationToken cancellationToken);
    Task RequestTestimonialOtpAsync(string email, CancellationToken cancellationToken);
    Task<SubmissionResult> SubmitTestimonialAsync(TestimonialForm form, string otp, CancellationToken cancellationToken);
    Task<string> SignInAdminAsync(string email, string password, CancellationToken cancellationToken);
    Task SignOutAdminAsync(string adminToken, CancellationToken cancellationToken);
    Task<IReadOnlyList<BeautyService>> GetAllServicesAsync(string adminToken, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourCategory>> GetServiceCategoriesAsync(string adminToken, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourCategory>> GetGalleryCategoriesAsync(string adminToken, CancellationToken cancellationToken);
    Task AddCategoryAsync(string adminToken, string categoryType, string name, CancellationToken cancellationToken);
    Task SaveCategoryAsync(string adminToken, string categoryType, string key, string oldName, string name, bool isActive, CancellationToken cancellationToken);
    Task DeleteCategoryAsync(string adminToken, string categoryType, string key, CancellationToken cancellationToken);
    Task<BusinessProfile> GetAdminBusinessProfileAsync(string adminToken, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourBooking>> GetBookingsAsync(string adminToken, CancellationToken cancellationToken);
    Task AddManualBookingAsync(string adminToken, ManualBookingForm booking, CancellationToken cancellationToken);
    Task SetBookingStatusAsync(string adminToken, string id, string status, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourContactMessage>> GetContactMessagesAsync(string adminToken, CancellationToken cancellationToken);
    Task SendCustomerEmailAsync(string adminToken, string email, string subject, string message, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourTestimonial>> GetPendingTestimonialsAsync(string adminToken, CancellationToken cancellationToken);
    Task<IReadOnlyList<ParlourTestimonial>> GetPublishedTestimonialsAsync(string adminToken, CancellationToken cancellationToken);
    Task<IReadOnlyList<AdminDemoTestimonial>> GetDemoTestimonialsAsync(string adminToken, CancellationToken cancellationToken);
    Task SaveDemoTestimonialAsync(string adminToken, AdminDemoTestimonial story, CancellationToken cancellationToken);
    Task DeleteDemoTestimonialAsync(string adminToken, string id, CancellationToken cancellationToken);
    Task DeletePublishedTestimonialAsync(string adminToken, string id, CancellationToken cancellationToken);
    Task SetTestimonialApprovalAsync(string adminToken, string id, bool approved, CancellationToken cancellationToken);
    Task SaveImageAsync(
        string adminToken,
        string category,
        string altText,
        string contentType,
        ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken,
        string? title = null,
        string? description = null);
    Task DeleteImageAsync(string adminToken, string key, CancellationToken cancellationToken);
    Task SaveImageDetailsAsync(string adminToken, string key, string title, string description, bool isActive, string? replacementContentType, ReadOnlyMemory<byte>? replacementContent, CancellationToken cancellationToken);
    Task SaveServiceAsync(string adminToken, BeautyService service, CancellationToken cancellationToken);
    Task SaveBusinessProfileAsync(string adminToken, BusinessProfile profile, CancellationToken cancellationToken);
}
