namespace HomeEase.Models;

public static class ManagementStatusTransitions
{
    public static IReadOnlyList<string> GetAllowedNextStatuses(string recordType, string currentStatus) =>
        recordType switch
        {
            "Booking" => currentStatus switch
            {
                "Pending" => ["Accepted", "Rejected", "Cancelled"],
                "Accepted" => ["Completed", "Cancelled"],
                _ => []
            },
            "Payment" => currentStatus switch
            {
                "Recorded" => ["Confirmed", "Rejected"],
                "Confirmed" => ["Rejected"],
                _ => []
            },
            "Complaint" or "Issue" => currentStatus switch
            {
                "Open" => ["In Review", "Resolved", "Rejected"],
                "In Review" => ["Resolved", "Rejected"],
                _ => []
            },
            "Refund" => currentStatus switch
            {
                "Open" => ["In Review", "Approved", "Rejected"],
                "In Review" => ["Approved", "Rejected"],
                "Approved" => ["Refunded"],
                _ => []
            },
            _ => []
        };

    public static bool IsKnownStatus(string recordType, string status)
    {
        var statuses = recordType switch
        {
            "Booking" => new[] { "Pending", "Accepted", "Rejected", "Completed", "Cancelled" },
            "Payment" => new[] { "Recorded", "Confirmed", "Rejected", "Refunded" },
            "Complaint" or "Issue" => new[] { "Open", "In Review", "Resolved", "Rejected" },
            "Refund" => new[] { "Open", "In Review", "Approved", "Rejected", "Refunded" },
            _ => Array.Empty<string>()
        };
        return statuses.Contains(status, StringComparer.Ordinal);
    }

    public static bool CanTransition(string recordType, string currentStatus, string nextStatus) =>
        GetAllowedNextStatuses(recordType, currentStatus).Contains(nextStatus, StringComparer.Ordinal);
}
