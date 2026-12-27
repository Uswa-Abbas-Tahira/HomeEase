namespace HomeEase.Models;

public static class HomeServiceCategories
{
    public static IReadOnlyList<string> All { get; } =
    [
        "Home Cooking",
        "Cleaning",
        "Laundry",
        "Plumbing",
        "Electrical Repairs"
    ];

    public static bool Contains(string? category) =>
        category != null && All.Contains(category, StringComparer.OrdinalIgnoreCase);
}

public static class HomeEaseCities
{
    public static IReadOnlyList<string> All { get; } =
    [
        "Karachi",
        "Lahore",
        "Islamabad",
        "Okara",
        "Narowal"
    ];
}

public static class HomeServiceDays
{
    public static IReadOnlyList<string> All { get; } =
    [
        "Monday",
        "Tuesday",
        "Wednesday",
        "Thursday",
        "Friday",
        "Saturday",
        "Sunday"
    ];
}

public static class HomeServicePricing
{
    public const decimal MinimumFilterPrice = 500m;
}

public sealed class WorkerServiceListing
{
    public int ServiceId { get; init; }
    public int WorkerUserId { get; init; }
    public string WorkerName { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public int ExperienceYears { get; init; }
    public string Bio { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string ProviderType { get; init; } = string.Empty;
    public string? ShopName { get; init; }
    public string Availability { get; init; } = string.Empty;
    public string? ProfilePhotoFileName { get; init; }
    public bool IsIdentityVerified { get; init; }
    public DateTime? IdentityVerifiedAt { get; init; }
    public decimal StartingCharge { get; init; }
    public string ChargeUnit { get; init; } = string.Empty;
    public decimal AverageRating { get; init; }
    public int ReviewCount { get; init; }
    public WorkerTrustMetrics Trust { get; init; } = new();
}

public sealed class WorkerTrustMetrics
{
    public decimal AverageRating { get; init; }
    public int ReviewCount { get; init; }
    public int CompletedJobCount { get; init; }
    public TimeSpan? AverageResponseTime { get; init; }

    public bool IsTopRated => ReviewCount >= 5 && AverageRating >= 4.5m;

    public string AverageResponseTimeLabel
    {
        get
        {
            if (AverageResponseTime is not TimeSpan average)
            {
                return "No response data yet";
            }

            if (average < TimeSpan.FromMinutes(1))
            {
                return "<1 min";
            }

            if (average < TimeSpan.FromHours(1))
            {
                return $"{Math.Ceiling(average.TotalMinutes):0} min";
            }

            if (average < TimeSpan.FromDays(1))
            {
                return $"{(int)average.TotalHours}h {average.Minutes:00}m";
            }

            return $"{(int)average.TotalDays}d {average.Hours:00}h";
        }
    }
}

public sealed class HomeIndexViewModel
{
    public IReadOnlyList<string> Categories { get; init; } = HomeServiceCategories.All;
    public IReadOnlyList<WorkerServiceListing> FeaturedWorkers { get; init; } = [];
    public string FeaturedCity { get; init; } = HomeEaseCities.All[0];
    public bool HasPopularServices { get; init; }
    public string? SelectedCategory { get; init; }
    public string? City { get; init; }
    public decimal? MinPrice { get; init; }
    public decimal? MaxPrice { get; init; }
    public IReadOnlyList<string> SelectedDays { get; init; } = [];
    public string? Time { get; init; }
    public IReadOnlyList<WorkerServiceListing> Listings { get; init; } = [];
}

public sealed class WorkerProfileViewModel
{
    public int WorkerUserId { get; init; }
    public string WorkerName { get; init; } = string.Empty;
    public int ExperienceYears { get; init; }
    public string Bio { get; init; } = string.Empty;
    public string City { get; init; } = string.Empty;
    public string ProviderType { get; init; } = string.Empty;
    public string? ShopName { get; init; }
    public string Availability { get; init; } = string.Empty;
    public string? ProfilePhotoFileName { get; init; }
    public bool IsIdentityVerified { get; init; }
    public DateTime? IdentityVerifiedAt { get; init; }
    public IReadOnlyList<WorkerServiceListing> Services { get; init; } = [];
    public IReadOnlyList<WorkerReview> Reviews { get; init; } = [];
    public WorkerTrustMetrics Trust { get; init; } = new();
}

public sealed class WorkerReview
{
    public string Category { get; init; } = string.Empty;
    public int Rating { get; init; }
    public string? ReviewText { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed class BookingReviewFormViewModel
{
    [System.ComponentModel.DataAnnotations.Range(1, 5)]
    public int Rating { get; set; }

    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    public int BookingRequestId { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(1000)]
    public string? ReviewText { get; set; }
}

public class WorkerProfileEditViewModel
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(100)]
    [System.ComponentModel.DataAnnotations.Display(Name = "Name")]
    public string Name { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(100)]
    public string City { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(200)]
    public string Street { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.RegularExpression(@"^[0-9]{13}$", ErrorMessage = "CNIC must contain exactly 13 digits with no spaces or dashes.")]
    [System.ComponentModel.DataAnnotations.Display(Name = "Worker CNIC")]
    public string? Cnic { get; set; }

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.Range(0, 70)]
    public int ExperienceYears { get; set; }

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(1000)]
    public string Bio { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(500)]
    public string Availability { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required]
    public string ProviderType { get; set; } = "Freelancer";

    [System.ComponentModel.DataAnnotations.StringLength(150)]
    public string? ShopName { get; set; }

    public Microsoft.AspNetCore.Http.IFormFile? ProfilePhoto { get; set; }
    public string? ProfilePhotoFileName { get; set; }
    public bool RemoveProfilePhoto { get; set; }

    public List<WorkerServiceEditItem> Services { get; set; } = [];
}

public sealed class WorkerServiceEditItem
{
    public string Category { get; set; } = string.Empty;
    public bool IsOffered { get; set; }

    [System.ComponentModel.DataAnnotations.Range(typeof(decimal), "0.01", "99999999")]
    public decimal StartingCharge { get; set; }

    public string ChargeUnit { get; set; } = "hour";
}

public sealed class WorkerProfileRecord : WorkerProfileEditViewModel
{
    public int UserId { get; init; }
}

public sealed class WorkerDashboardViewModel
{
    public string WorkerName { get; init; } = string.Empty;
    public int PendingRequests { get; init; }
    public int ActiveRequests { get; init; }
    public int PaymentRecords { get; init; }
    public IReadOnlyList<BookingRequestListItem> RecentRequests { get; init; } = [];
}

public sealed class BookingRequestViewModel
{
    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    public int ServiceId { get; set; }
    public string WorkerName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal StartingCharge { get; set; }
    public string ChargeUnit { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.Display(Name = "Preferred date and time")]
    public DateTime RequestedFor { get; set; }

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(250)]
    [System.ComponentModel.DataAnnotations.Display(Name = "Service address")]
    public string Address { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.StringLength(1000)]
    [System.ComponentModel.DataAnnotations.Display(Name = "Additional details")]
    public string? Notes { get; set; }
}

public sealed class BookingRequestListItem
{
    public int BookingRequestId { get; init; }
    public int? PaymentId { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string WorkerName { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public DateTime RequestedFor { get; init; }
    public string Address { get; init; } = string.Empty;
    public string? Notes { get; init; }
    public string Status { get; init; } = string.Empty;
    public decimal StartingCharge { get; init; }
    public string ChargeUnit { get; init; } = string.Empty;
    public int? Rating { get; init; }
    public string? ReviewText { get; init; }
}

public sealed class BookingStatusNotification
{
    public int NotificationId { get; init; }
    public int BookingRequestId { get; init; }
    public string WorkerName { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime? ReadAt { get; init; }
}

public sealed class BookingStatusEmailDetails
{
    public string CustomerEmail { get; init; } = string.Empty;
    public string CustomerName { get; init; } = string.Empty;
    public string WorkerName { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime RequestedFor { get; init; }
}

public sealed class BookingPaymentViewModel
{
    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    public int BookingRequestId { get; set; }
    public string WorkerName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Amount { get; set; }

    [System.ComponentModel.DataAnnotations.Required]
    public string PaymentMethod { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.StringLength(100)]
    public string? TransferReference { get; set; }
}

public sealed class PaymentRecord
{
    public int PaymentId { get; init; }
    public int BookingRequestId { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string WorkerName { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public string PaymentMethod { get; init; } = string.Empty;
    public string PaymentStatus { get; init; } = string.Empty;
    public string? TransferReference { get; init; }
    public DateTime PaymentDate { get; init; }
}

public sealed class CustomerPaymentsViewModel
{
    public IReadOnlyList<BookingPaymentViewModel> PayableBookings { get; init; } = [];
    public IReadOnlyList<PaymentRecord> Records { get; init; } = [];
    public bool IsWorker { get; init; }
}

public sealed class ComplaintFormViewModel
{
    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    public int? BookingRequestId { get; set; }

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(1500, MinimumLength = 10)]
    public string Description { get; set; } = string.Empty;
}

public sealed class ComplaintRecord
{
    public int ComplaintId { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string? WorkerName { get; init; }
    public int? BookingRequestId { get; init; }
    public string Description { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

public sealed class RefundFormViewModel
{
    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    public int PaymentId { get; set; }
    public string WorkerName { get; set; } = string.Empty;
    public decimal Amount { get; set; }

    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(1000, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}

public sealed class RefundRecord
{
    public int RefundRequestId { get; init; }
    public int PaymentId { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string WorkerName { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

public sealed class SystemIssueFormViewModel
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(1500, MinimumLength = 10)]
    public string Description { get; set; } = string.Empty;
}

public sealed class SystemIssueRecord
{
    public int IssueId { get; init; }
    public string ReportedBy { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime ReportDate { get; init; }
}

public sealed class ServiceCategoryRecord
{
    public int ServiceCategoryId { get; init; }
    public string ServiceName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public int BookingCount { get; init; }
}

public sealed class ServiceCategoryFormViewModel
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(50, MinimumLength = 2)]
    public string ServiceName { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.StringLength(300)]
    public string Description { get; set; } = string.Empty;
}

public sealed class AdminDashboardViewModel
{
    public IReadOnlyList<AdminUserRecord> Users { get; init; } = [];
    public IReadOnlyList<BookingRequestListItem> Bookings { get; init; } = [];
    public IReadOnlyList<PaymentRecord> Payments { get; init; } = [];
    public IReadOnlyList<ComplaintRecord> Complaints { get; init; } = [];
    public IReadOnlyList<RefundRecord> Refunds { get; init; } = [];
    public IReadOnlyList<SystemIssueRecord> Issues { get; init; } = [];
    public IReadOnlyList<ServiceCategoryRecord> Categories { get; init; } = [];
    public IReadOnlyList<ManagementStatusCount> StatusCounts { get; init; } = [];
}

public sealed class AdminUserRecord
{
    public int UserId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
    public string? City { get; init; }
    public string? Street { get; init; }
    public string? ProviderType { get; init; }
    public string? ShopName { get; init; }
    public int? ExperienceYears { get; init; }
    public string? Availability { get; init; }
    public bool IsIdentityVerified { get; init; }
    public DateTime? IdentityVerifiedAt { get; init; }
    public string? IdentityVerifiedBy { get; init; }
    public string? Cnic { get; init; }
}

public sealed class ManagementStatusCount
{
    public string RecordType { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public int Count { get; init; }
}
