using Microsoft.Data.SqlClient;
using HomeEase.Models;
using Microsoft.AspNetCore.DataProtection;

namespace HomeEase.Data;

public partial class DatabaseHelper
{
    private readonly string _connectionString;
    private readonly IDataProtector _workerCnicProtector;

    public DatabaseHelper(IConfiguration configuration, IDataProtectionProvider dataProtectionProvider)
    {
        _connectionString = configuration.GetConnectionString("HomeEaseDb")
            ?? throw new InvalidOperationException("HomeEaseDb connection string is not configured.");
        _workerCnicProtector = dataProtectionProvider.CreateProtector("HomeEase.Worker.CNIC.v1");
    }

    public async Task<int?> FindUserIdByEmailAsync(string email)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "SELECT UserID FROM Users WHERE Email = @Email;",
            connection);
        command.Parameters.AddWithValue("@Email", email.Trim().ToLowerInvariant());

        var result = await command.ExecuteScalarAsync();
        return result == null ? null : Convert.ToInt32(result);
    }

    public async Task<(string Name, string Email)?> GetUserPasswordIdentityAsync(int userId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "SELECT Name, Email FROM Users WHERE UserID = @UserID;",
            connection);
        command.Parameters.AddWithValue("@UserID", userId);

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync()
            ? (reader.GetString(0), reader.GetString(1))
            : null;
    }

    public async Task<bool> EmailExistsAsync(string email)
    {
        return await FindUserIdByEmailAsync(email) != null;
    }

    public async Task<int> CreateCustomerAsync(
        string name,
        string email,
        string passwordHash,
        string phone,
        string city,
        string street)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = connection.BeginTransaction();

        await using var command = new SqlCommand("""
            INSERT INTO Users (Name, Email, PasswordHash, Phone, Role)
            OUTPUT INSERTED.UserID
            VALUES (@Name, @Email, @PasswordHash, @Phone, N'Customer');
            """, connection, transaction);
        command.Parameters.AddWithValue("@Name", name.Trim());
        command.Parameters.AddWithValue("@Email", email.Trim().ToLowerInvariant());
        command.Parameters.AddWithValue("@PasswordHash", passwordHash);
        command.Parameters.AddWithValue("@Phone", phone.Trim());
        var userId = Convert.ToInt32(await command.ExecuteScalarAsync());

        await using (var profileCommand = new SqlCommand("""
            INSERT INTO CustomerProfiles (UserID, City, Street)
            VALUES (@UserID, @City, @Street);
            """, connection, transaction))
        {
            profileCommand.Parameters.AddWithValue("@UserID", userId);
            profileCommand.Parameters.AddWithValue("@City", city.Trim());
            profileCommand.Parameters.AddWithValue("@Street", street.Trim());
            await profileCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return userId;
    }

    public async Task<int> CreateWorkerAsync(
        string name,
        string email,
        string passwordHash,
        string phone,
        string cnic,
        string city,
        string street,
        string providerType,
        string? shopName,
        int experienceYears,
        string availability,
        string bio,
        IReadOnlyCollection<string> categories,
        decimal startingCharge,
        string chargeUnit)
    {
        if (cnic.Length != 13 || !cnic.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("Worker CNIC must contain exactly 13 digits.", nameof(cnic));
        }

        var protectedCnic = _workerCnicProtector.Protect(cnic);
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = connection.BeginTransaction();

        await using var userCommand = new SqlCommand("""
            INSERT INTO Users (Name, Email, PasswordHash, Phone, Role)
            OUTPUT INSERTED.UserID
            VALUES (@Name, @Email, @PasswordHash, @Phone, N'Worker');
            """, connection, transaction);
        userCommand.Parameters.AddWithValue("@Name", name.Trim());
        userCommand.Parameters.AddWithValue("@Email", email.Trim().ToLowerInvariant());
        userCommand.Parameters.AddWithValue("@PasswordHash", passwordHash);
        userCommand.Parameters.AddWithValue("@Phone", phone.Trim());
        var workerUserId = Convert.ToInt32(await userCommand.ExecuteScalarAsync());

        await using (var profileCommand = new SqlCommand("""
            INSERT INTO WorkerProfiles (UserID, ExperienceYears, Bio, City, Street, ProviderType, ShopName, Availability, CnicProtected)
            VALUES (@UserID, @ExperienceYears, @Bio, @City, @Street, @ProviderType, @ShopName, @Availability, @CnicProtected);
            """, connection, transaction))
        {
            profileCommand.Parameters.AddWithValue("@UserID", workerUserId);
            profileCommand.Parameters.AddWithValue("@ExperienceYears", experienceYears);
            profileCommand.Parameters.AddWithValue("@Bio", bio.Trim());
            profileCommand.Parameters.AddWithValue("@City", city.Trim());
            profileCommand.Parameters.AddWithValue("@Street", street.Trim());
            profileCommand.Parameters.AddWithValue("@ProviderType", providerType);
            profileCommand.Parameters.Add("@ShopName", System.Data.SqlDbType.NVarChar, 150).Value =
                (object?)shopName?.Trim() ?? DBNull.Value;
            profileCommand.Parameters.AddWithValue("@Availability", availability.Trim());
            profileCommand.Parameters.Add("@CnicProtected", System.Data.SqlDbType.NVarChar, 1000).Value = protectedCnic;
            await profileCommand.ExecuteNonQueryAsync();
        }

        foreach (var category in categories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await using var serviceCommand = new SqlCommand("""
                INSERT INTO WorkerServices (WorkerUserID, Category, StartingCharge, ChargeUnit)
                VALUES (@WorkerUserID, @Category, @StartingCharge, @ChargeUnit);
                """, connection, transaction);
            serviceCommand.Parameters.AddWithValue("@WorkerUserID", workerUserId);
            serviceCommand.Parameters.AddWithValue("@Category", category);
            var chargeParameter = serviceCommand.Parameters.Add("@StartingCharge", System.Data.SqlDbType.Decimal);
            chargeParameter.Precision = 10;
            chargeParameter.Scale = 2;
            chargeParameter.Value = startingCharge;
            serviceCommand.Parameters.AddWithValue("@ChargeUnit", chargeUnit);
            await serviceCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return workerUserId;
    }

    public async Task<IReadOnlyList<WorkerServiceListing>> GetWorkerServicesAsync(
        string? category = null,
        int? workerUserId = null,
        string? city = null,
        decimal? minPrice = null,
        decimal? maxPrice = null)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT ws.WorkerServiceID, u.UserID, u.Name, ws.Category,
                   wp.ExperienceYears, wp.Bio, wp.City, wp.ProviderType, wp.ShopName, wp.Availability,
                   ws.StartingCharge, ws.ChargeUnit,
                   COALESCE(reviewSummary.AverageRating, CONVERT(decimal(5,2), 0)), reviewSummary.ReviewCount,
                   COALESCE(workerReviewSummary.AverageRating, CONVERT(decimal(5,2), 0)),
                   workerReviewSummary.ReviewCount, completedJobSummary.CompletedJobCount,
                   responseSummary.AverageResponseSeconds, wp.ProfilePhotoFileName,
                   wp.IsIdentityVerified, wp.IdentityVerifiedAt
            FROM WorkerServices AS ws
            INNER JOIN WorkerProfiles AS wp ON wp.UserID = ws.WorkerUserID
            INNER JOIN Users AS u ON u.UserID = ws.WorkerUserID
            OUTER APPLY
            (
                SELECT AVG(CONVERT(decimal(5,2), review.Rating)) AS AverageRating, COUNT(*) AS ReviewCount
                FROM BookingReviews AS review
                INNER JOIN BookingRequests AS booking ON booking.BookingRequestID = review.BookingRequestID
                WHERE booking.WorkerServiceID = ws.WorkerServiceID
            ) AS reviewSummary
            OUTER APPLY
            (
                SELECT AVG(CONVERT(decimal(5,2), review.Rating)) AS AverageRating, COUNT(*) AS ReviewCount
                FROM BookingReviews AS review
                INNER JOIN BookingRequests AS booking ON booking.BookingRequestID = review.BookingRequestID
                INNER JOIN WorkerServices AS reviewedService ON reviewedService.WorkerServiceID = booking.WorkerServiceID
                WHERE reviewedService.WorkerUserID = u.UserID
            ) AS workerReviewSummary
            OUTER APPLY
            (
                SELECT COUNT(*) AS CompletedJobCount
                FROM BookingRequests AS booking
                INNER JOIN WorkerServices AS completedService ON completedService.WorkerServiceID = booking.WorkerServiceID
                WHERE completedService.WorkerUserID = u.UserID
                  AND booking.Status = N'Completed'
            ) AS completedJobSummary
            OUTER APPLY
            (
                SELECT AVG(CONVERT(float, DATEDIFF_BIG(SECOND, booking.CreatedAt, booking.WorkerRespondedAt)))
                    AS AverageResponseSeconds
                FROM BookingRequests AS booking
                INNER JOIN WorkerServices AS responseService ON responseService.WorkerServiceID = booking.WorkerServiceID
                WHERE responseService.WorkerUserID = u.UserID
                  AND booking.CreatedAt >= DATEADD(DAY, -30, SYSUTCDATETIME())
                  AND booking.WorkerRespondedAt >= booking.CreatedAt
                  AND booking.WorkerRespondedAt <= SYSUTCDATETIME()
            ) AS responseSummary
            WHERE u.IsActive = 1 AND ws.IsActive = 1
              AND EXISTS (SELECT 1 FROM ServiceCategories AS category
                          WHERE category.ServiceName = ws.Category AND category.IsActive = 1)
              AND (@Category IS NULL OR ws.Category = @Category)
              AND (@WorkerUserID IS NULL OR u.UserID = @WorkerUserID)
              AND (@City IS NULL OR wp.City LIKE @City)
              AND (@MinimumPrice IS NULL OR ws.StartingCharge >= @MinimumPrice)
              AND (@MaximumPrice IS NULL OR ws.StartingCharge <= @MaximumPrice)
            ORDER BY u.Name, ws.Category;
            """, connection);
        command.Parameters.Add("@Category", System.Data.SqlDbType.NVarChar, 50).Value =
            (object?)category ?? DBNull.Value;
        command.Parameters.Add("@WorkerUserID", System.Data.SqlDbType.Int).Value =
            (object?)workerUserId ?? DBNull.Value;
        command.Parameters.Add("@City", System.Data.SqlDbType.NVarChar, 202).Value =
            string.IsNullOrWhiteSpace(city) ? DBNull.Value : $"%{city.Trim()}%";
        var minimumPriceParameter = command.Parameters.Add("@MinimumPrice", System.Data.SqlDbType.Decimal);
        minimumPriceParameter.Precision = 10;
        minimumPriceParameter.Scale = 2;
        minimumPriceParameter.Value = (object?)minPrice ?? DBNull.Value;
        var maximumPriceParameter = command.Parameters.Add("@MaximumPrice", System.Data.SqlDbType.Decimal);
        maximumPriceParameter.Precision = 10;
        maximumPriceParameter.Scale = 2;
        maximumPriceParameter.Value = (object?)maxPrice ?? DBNull.Value;

        var listings = new List<WorkerServiceListing>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            listings.Add(new WorkerServiceListing
            {
                ServiceId = reader.GetInt32(0),
                WorkerUserId = reader.GetInt32(1),
                WorkerName = reader.GetString(2),
                Category = reader.GetString(3),
                ExperienceYears = reader.GetInt32(4),
                Bio = reader.GetString(5),
                City = reader.GetString(6),
                ProviderType = reader.GetString(7),
                ShopName = reader.IsDBNull(8) ? null : reader.GetString(8),
                Availability = reader.GetString(9),
                ProfilePhotoFileName = reader.IsDBNull(18) ? null : reader.GetString(18),
                IsIdentityVerified = reader.GetBoolean(19),
                IdentityVerifiedAt = reader.IsDBNull(20)
                    ? null
                    : DateTime.SpecifyKind(reader.GetDateTime(20), DateTimeKind.Utc),
                StartingCharge = reader.GetDecimal(10),
                ChargeUnit = reader.GetString(11),
                AverageRating = reader.GetDecimal(12),
                ReviewCount = reader.GetInt32(13),
                Trust = new WorkerTrustMetrics
                {
                    AverageRating = reader.GetDecimal(14),
                    ReviewCount = reader.GetInt32(15),
                    CompletedJobCount = reader.GetInt32(16),
                    AverageResponseTime = reader.IsDBNull(17)
                        ? null
                        : TimeSpan.FromSeconds(reader.GetDouble(17))
                }
            });
        }

        return listings;
    }

    public async Task<WorkerServiceListing?> GetWorkerServiceByIdAsync(int serviceId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT ws.WorkerServiceID, u.UserID, u.Name, ws.Category,
                   wp.ExperienceYears, wp.Bio, wp.City, wp.ProviderType, wp.ShopName, wp.Availability,
                   ws.StartingCharge, ws.ChargeUnit
            FROM WorkerServices AS ws
            INNER JOIN WorkerProfiles AS wp ON wp.UserID = ws.WorkerUserID
            INNER JOIN Users AS u ON u.UserID = ws.WorkerUserID
            WHERE ws.WorkerServiceID = @ServiceID AND u.IsActive = 1 AND ws.IsActive = 1
              AND EXISTS (SELECT 1 FROM ServiceCategories AS category
                          WHERE category.ServiceName = ws.Category AND category.IsActive = 1);
            """, connection);
        command.Parameters.AddWithValue("@ServiceID", serviceId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new WorkerServiceListing
        {
            ServiceId = reader.GetInt32(0),
            WorkerUserId = reader.GetInt32(1),
            WorkerName = reader.GetString(2),
            Category = reader.GetString(3),
            ExperienceYears = reader.GetInt32(4),
            Bio = reader.GetString(5),
            City = reader.GetString(6),
            ProviderType = reader.GetString(7),
            ShopName = reader.IsDBNull(8) ? null : reader.GetString(8),
            Availability = reader.GetString(9),
            StartingCharge = reader.GetDecimal(10),
            ChargeUnit = reader.GetString(11)
        };
    }

    public async Task<bool> CreateBookingRequestAsync(
        int customerUserId,
        int serviceId,
        DateTime requestedFor,
        string address,
        string? notes)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            INSERT INTO BookingRequests (CustomerUserID, WorkerServiceID, RequestedFor, Address, Notes)
            SELECT @CustomerUserID, ws.WorkerServiceID, @RequestedFor, @Address, @Notes
            FROM WorkerServices AS ws
            WHERE ws.WorkerServiceID = @ServiceID
              AND ws.IsActive = 1
              AND EXISTS (SELECT 1 FROM ServiceCategories AS category
                          WHERE category.ServiceName = ws.Category AND category.IsActive = 1)
              AND ws.WorkerUserID <> @CustomerUserID;
            """, connection);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        command.Parameters.AddWithValue("@ServiceID", serviceId);
        command.Parameters.AddWithValue("@RequestedFor", requestedFor);
        command.Parameters.AddWithValue("@Address", address.Trim());
        command.Parameters.AddWithValue("@Notes", (object?)notes?.Trim() ?? DBNull.Value);

        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<IReadOnlyList<BookingRequestListItem>> GetBookingRequestsAsync(int userId, bool forWorker, bool all = false)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT br.BookingRequestID, customer.Name, worker.Name, ws.Category,
                   br.RequestedFor, br.Address, br.Notes, br.Status,
                   ws.StartingCharge, ws.ChargeUnit, payment.PaymentID,
                   review.Rating, review.ReviewText
            FROM BookingRequests AS br
            INNER JOIN Users AS customer ON customer.UserID = br.CustomerUserID
            INNER JOIN WorkerServices AS ws ON ws.WorkerServiceID = br.WorkerServiceID
            INNER JOIN Users AS worker ON worker.UserID = ws.WorkerUserID
            LEFT JOIN Payments AS payment ON payment.BookingRequestID = br.BookingRequestID
            LEFT JOIN BookingReviews AS review ON review.BookingRequestID = br.BookingRequestID
            WHERE @All = 1
               OR (@ForWorker = 1 AND ws.WorkerUserID = @UserID)
               OR (@ForWorker = 0 AND br.CustomerUserID = @UserID)
            ORDER BY br.CreatedAt DESC;
            """, connection);
        command.Parameters.AddWithValue("@ForWorker", forWorker);
        command.Parameters.AddWithValue("@All", all);
        command.Parameters.AddWithValue("@UserID", userId);

        var requests = new List<BookingRequestListItem>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            requests.Add(new BookingRequestListItem
            {
                BookingRequestId = reader.GetInt32(0),
                CustomerName = reader.GetString(1),
                WorkerName = reader.GetString(2),
                Category = reader.GetString(3),
                RequestedFor = reader.GetDateTime(4),
                Address = reader.GetString(5),
                Notes = reader.IsDBNull(6) ? null : reader.GetString(6),
                Status = reader.GetString(7),
                StartingCharge = reader.GetDecimal(8),
                ChargeUnit = reader.GetString(9),
                PaymentId = reader.IsDBNull(10) ? null : reader.GetInt32(10),
                Rating = reader.IsDBNull(11) ? null : reader.GetByte(11),
                ReviewText = reader.IsDBNull(12) ? null : reader.GetString(12)
            });
        }

        return requests;
    }

    public async Task<IReadOnlyList<BookingStatusNotification>> GetBookingStatusNotificationsAsync(int customerUserId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT notification.NotificationID, notification.BookingRequestID,
                   worker.Name, service.Category, notification.Status,
                   notification.CreatedAt, notification.ReadAt
            FROM BookingNotifications AS notification
            INNER JOIN BookingRequests AS booking ON booking.BookingRequestID = notification.BookingRequestID
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            INNER JOIN Users AS worker ON worker.UserID = service.WorkerUserID
            WHERE notification.CustomerUserID = @CustomerUserID
            ORDER BY notification.CreatedAt DESC, notification.NotificationID DESC;
            """, connection);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);

        var notifications = new List<BookingStatusNotification>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            notifications.Add(new BookingStatusNotification
            {
                NotificationId = reader.GetInt32(0),
                BookingRequestId = reader.GetInt32(1),
                WorkerName = reader.GetString(2),
                Category = reader.GetString(3),
                Status = reader.GetString(4),
                CreatedAt = DateTime.SpecifyKind(reader.GetDateTime(5), DateTimeKind.Utc),
                ReadAt = reader.IsDBNull(6)
                    ? null
                    : DateTime.SpecifyKind(reader.GetDateTime(6), DateTimeKind.Utc)
            });
        }

        return notifications;
    }

    public async Task<bool> MarkBookingStatusNotificationReadAsync(int notificationId, int customerUserId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            UPDATE BookingNotifications
            SET ReadAt = COALESCE(ReadAt, SYSUTCDATETIME())
            WHERE NotificationID = @NotificationID
              AND CustomerUserID = @CustomerUserID;
            """, connection);
        command.Parameters.AddWithValue("@NotificationID", notificationId);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<bool> SaveBookingReviewAsync(
        int bookingRequestId,
        int customerUserId,
        int rating,
        string? reviewText)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            INSERT INTO BookingReviews (BookingRequestID, Rating, ReviewText)
            SELECT booking.BookingRequestID, @Rating, @ReviewText
            FROM BookingRequests AS booking WITH (UPDLOCK, HOLDLOCK)
            WHERE booking.BookingRequestID = @BookingRequestID
              AND booking.CustomerUserID = @CustomerUserID
              AND booking.Status = N'Completed'
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM BookingReviews AS existingReview
                  WHERE existingReview.BookingRequestID = booking.BookingRequestID
              );
            """, connection);
        command.Parameters.AddWithValue("@BookingRequestID", bookingRequestId);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        command.Parameters.AddWithValue("@Rating", rating);
        command.Parameters.Add("@ReviewText", System.Data.SqlDbType.NVarChar, 1000).Value =
            string.IsNullOrWhiteSpace(reviewText) ? DBNull.Value : reviewText.Trim();

        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<IReadOnlyList<WorkerReview>> GetWorkerReviewsAsync(int workerUserId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand("""
            SELECT service.Category, review.Rating, review.ReviewText, review.CreatedAt
            FROM BookingReviews AS review
            INNER JOIN BookingRequests AS booking ON booking.BookingRequestID = review.BookingRequestID
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            WHERE service.WorkerUserID = @WorkerUserID
            ORDER BY review.CreatedAt DESC;
            """, connection);
        command.Parameters.AddWithValue("@WorkerUserID", workerUserId);

        var reviews = new List<WorkerReview>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            reviews.Add(new WorkerReview
            {
                Category = reader.GetString(0),
                Rating = reader.GetByte(1),
                ReviewText = reader.IsDBNull(2) ? null : reader.GetString(2),
                CreatedAt = reader.GetDateTime(3)
            });
        }

        return reviews;
    }

    public async Task<(string Name, string PasswordHash, string Role)?> GetLoginUserAsync(string email)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "SELECT Name, PasswordHash, Role FROM Users WHERE Email = @Email;",
            connection);
        command.Parameters.AddWithValue("@Email", email.Trim().ToLowerInvariant());

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return (
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2));
    }

    public async Task UpdatePasswordAsync(int userId, string passwordHash)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "UPDATE Users SET PasswordHash = @PasswordHash WHERE UserID = @UserID;",
            connection);
        command.Parameters.AddWithValue("@PasswordHash", passwordHash);
        command.Parameters.AddWithValue("@UserID", userId);
        await command.ExecuteNonQueryAsync();
    }
}