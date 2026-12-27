using HomeEase.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;

namespace HomeEase.Data;

public partial class DatabaseHelper
{
    public async Task<IReadOnlyList<ServiceCategoryRecord>> GetServiceCategoriesAsync(bool activeOnly = false)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT category.ServiceCategoryID, category.ServiceName, category.Description,
                   category.IsActive, COUNT(booking.BookingRequestID) AS BookingCount
            FROM ServiceCategories AS category
            LEFT JOIN WorkerServices AS service ON service.Category = category.ServiceName
            LEFT JOIN BookingRequests AS booking ON booking.WorkerServiceID = service.WorkerServiceID
            WHERE @ActiveOnly = 0 OR category.IsActive = 1
            GROUP BY category.ServiceCategoryID, category.ServiceName, category.Description, category.IsActive
            ORDER BY BookingCount DESC, category.ServiceName;
            """, connection);
        command.Parameters.AddWithValue("@ActiveOnly", activeOnly);

        var categories = new List<ServiceCategoryRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            categories.Add(new ServiceCategoryRecord
            {
                ServiceCategoryId = reader.GetInt32(0),
                ServiceName = reader.GetString(1),
                Description = reader.GetString(2),
                IsActive = reader.GetBoolean(3),
                BookingCount = reader.GetInt32(4)
            });
        }

        return categories;
    }

    public async Task<bool> IsActiveServiceCategoryAsync(string category)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(1) FROM ServiceCategories WHERE ServiceName = @Name AND IsActive = 1;",
            connection);
        command.Parameters.AddWithValue("@Name", category);
        return Convert.ToInt32(await command.ExecuteScalarAsync()) == 1;
    }

    public async Task<bool> AddServiceCategoryAsync(string name, string description)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            IF EXISTS (SELECT 1 FROM ServiceCategories WHERE ServiceName = @Name)
            BEGIN
                SELECT CAST(0 AS bit);
            END
            ELSE
            BEGIN
                INSERT INTO ServiceCategories (ServiceName, Description)
                VALUES (@Name, @Description);
                SELECT CAST(1 AS bit);
            END;
            """, connection);
        command.Parameters.AddWithValue("@Name", name.Trim());
        command.Parameters.AddWithValue("@Description", description.Trim());
        return Convert.ToBoolean(await command.ExecuteScalarAsync());
    }

    public async Task<bool> SetServiceCategoryActiveAsync(int categoryId, bool isActive)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "UPDATE ServiceCategories SET IsActive = @IsActive WHERE ServiceCategoryID = @CategoryID;",
            connection);
        command.Parameters.AddWithValue("@CategoryID", categoryId);
        command.Parameters.AddWithValue("@IsActive", isActive);
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<bool> SetWorkerIdentityVerificationAsync(
        int workerUserId,
        int adminUserId,
        bool isVerified)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            UPDATE WorkerProfiles
            SET IsIdentityVerified = @IsVerified,
                IdentityVerifiedAt = CASE
                    WHEN @IsVerified = 1 THEN COALESCE(IdentityVerifiedAt, SYSUTCDATETIME())
                    ELSE NULL
                END,
                IdentityVerifiedByUserID = CASE
                    WHEN @IsVerified = 1 THEN COALESCE(IdentityVerifiedByUserID, @AdminUserID)
                    ELSE NULL
                END
            WHERE UserID = @WorkerUserID
              AND EXISTS
              (
                  SELECT 1 FROM Users AS admin
                  WHERE admin.UserID = @AdminUserID AND admin.Role = N'Admin'
              )
              AND EXISTS
              (
                  SELECT 1 FROM Users AS worker
                  WHERE worker.UserID = WorkerProfiles.UserID AND worker.Role = N'Worker'
              )
              AND (@IsVerified = 0 OR WorkerProfiles.CnicProtected IS NOT NULL);
            """, connection);
        command.Parameters.AddWithValue("@WorkerUserID", workerUserId);
        command.Parameters.AddWithValue("@AdminUserID", adminUserId);
        command.Parameters.AddWithValue("@IsVerified", isVerified);
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<WorkerProfileRecord?> GetWorkerProfileForEditAsync(int userId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT u.Name, wp.City, wp.Street, wp.ExperienceYears, wp.Bio,
                   wp.Availability, wp.ProviderType, wp.ShopName, wp.ProfilePhotoFileName
            FROM Users AS u
            INNER JOIN WorkerProfiles AS wp ON wp.UserID = u.UserID
            WHERE u.UserID = @UserID AND u.Role = N'Worker';
            """, connection);
        command.Parameters.AddWithValue("@UserID", userId);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new WorkerProfileRecord
        {
            UserId = userId,
            Name = reader.GetString(0),
            City = reader.GetString(1),
            Street = reader.GetString(2),
            ExperienceYears = reader.GetInt32(3),
            Bio = reader.GetString(4),
            Availability = reader.GetString(5),
            ProviderType = reader.GetString(6),
            ShopName = reader.IsDBNull(7) ? null : reader.GetString(7),
            ProfilePhotoFileName = reader.IsDBNull(8) ? null : reader.GetString(8)
        };
    }

    public async Task<IReadOnlyList<WorkerServiceEditItem>> GetWorkerServiceEditItemsAsync(int userId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT category.ServiceName, COALESCE(workerService.IsActive, 0),
                   COALESCE(workerService.StartingCharge, 1000), COALESCE(workerService.ChargeUnit, N'hour')
            FROM ServiceCategories AS category
            LEFT JOIN WorkerServices AS workerService
              ON workerService.Category = category.ServiceName AND workerService.WorkerUserID = @UserID
            WHERE category.IsActive = 1
            ORDER BY category.ServiceName;
            """, connection);
        command.Parameters.AddWithValue("@UserID", userId);

        var services = new List<WorkerServiceEditItem>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            services.Add(new WorkerServiceEditItem
            {
                Category = reader.GetString(0),
                IsOffered = reader.GetBoolean(1),
                StartingCharge = reader.GetDecimal(2),
                ChargeUnit = reader.GetString(3)
            });
        }

        return services;
    }

    public async Task UpdateWorkerProfileAsync(int userId, WorkerProfileEditViewModel profile)
    {
        var protectedCnic = string.IsNullOrWhiteSpace(profile.Cnic)
            ? null
            : _workerCnicProtector.Protect(profile.Cnic);
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = connection.BeginTransaction();

        await using (var userCommand = new SqlCommand(
            "UPDATE Users SET Name = @Name WHERE UserID = @UserID AND Role = N'Worker';",
            connection,
            transaction))
        {
            userCommand.Parameters.AddWithValue("@Name", profile.Name.Trim());
            userCommand.Parameters.AddWithValue("@UserID", userId);
            if (await userCommand.ExecuteNonQueryAsync() != 1)
            {
                throw new InvalidOperationException("The worker account could not be found.");
            }
        }

        await using (var profileCommand = new SqlCommand("""
            UPDATE WorkerProfiles
            SET City = @City, Street = @Street, ExperienceYears = @ExperienceYears,
                Bio = @Bio, Availability = @Availability, ProviderType = @ProviderType, ShopName = @ShopName,
                ProfilePhotoFileName = @ProfilePhotoFileName,
                CnicProtected = COALESCE(@CnicProtected, CnicProtected),
                IsIdentityVerified = CASE WHEN @CnicProtected IS NOT NULL THEN 0 ELSE IsIdentityVerified END,
                IdentityVerifiedAt = CASE WHEN @CnicProtected IS NOT NULL THEN NULL ELSE IdentityVerifiedAt END,
                IdentityVerifiedByUserID = CASE WHEN @CnicProtected IS NOT NULL THEN NULL ELSE IdentityVerifiedByUserID END
            WHERE UserID = @UserID;
            """, connection, transaction))
        {
            profileCommand.Parameters.AddWithValue("@UserID", userId);
            profileCommand.Parameters.AddWithValue("@City", profile.City.Trim());
            profileCommand.Parameters.AddWithValue("@Street", profile.Street.Trim());
            profileCommand.Parameters.AddWithValue("@ExperienceYears", profile.ExperienceYears);
            profileCommand.Parameters.AddWithValue("@Bio", profile.Bio.Trim());
            profileCommand.Parameters.AddWithValue("@Availability", profile.Availability.Trim());
            profileCommand.Parameters.AddWithValue("@ProviderType", profile.ProviderType);
            profileCommand.Parameters.Add("@ShopName", System.Data.SqlDbType.NVarChar, 150).Value =
                profile.ProviderType == "Shop" ? (object?)profile.ShopName?.Trim() ?? DBNull.Value : DBNull.Value;
            profileCommand.Parameters.Add("@ProfilePhotoFileName", System.Data.SqlDbType.NVarChar, 100).Value =
                (object?)profile.ProfilePhotoFileName ?? DBNull.Value;
            profileCommand.Parameters.Add("@CnicProtected", System.Data.SqlDbType.NVarChar, 1000).Value =
                (object?)protectedCnic ?? DBNull.Value;
            await profileCommand.ExecuteNonQueryAsync();
        }

        await using (var deactivateCommand = new SqlCommand(
            "UPDATE WorkerServices SET IsActive = 0 WHERE WorkerUserID = @UserID;",
            connection,
            transaction))
        {
            deactivateCommand.Parameters.AddWithValue("@UserID", userId);
            await deactivateCommand.ExecuteNonQueryAsync();
        }

        foreach (var service in profile.Services)
        {
            await using var serviceCommand = new SqlCommand("""
                UPDATE WorkerServices
                SET IsActive = @IsActive, StartingCharge = @StartingCharge, ChargeUnit = @ChargeUnit
                WHERE WorkerUserID = @UserID AND Category = @Category;
                IF @@ROWCOUNT = 0 AND @IsActive = 1
                BEGIN
                    INSERT INTO WorkerServices (WorkerUserID, Category, StartingCharge, ChargeUnit)
                    SELECT @UserID, ServiceName, @StartingCharge, @ChargeUnit
                    FROM ServiceCategories
                    WHERE ServiceName = @Category AND IsActive = 1;
                END;
                """, connection, transaction);
            serviceCommand.Parameters.AddWithValue("@UserID", userId);
            serviceCommand.Parameters.AddWithValue("@Category", service.Category);
            serviceCommand.Parameters.AddWithValue("@IsActive", service.IsOffered);
            var chargeParameter = serviceCommand.Parameters.Add("@StartingCharge", System.Data.SqlDbType.Decimal);
            chargeParameter.Precision = 10;
            chargeParameter.Scale = 2;
            chargeParameter.Value = service.StartingCharge;
            serviceCommand.Parameters.AddWithValue("@ChargeUnit", service.ChargeUnit);
            await serviceCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }

    public async Task<BookingStatusEmailDetails?> UpdateBookingRequestStatusAsync(
        int bookingRequestId,
        int workerUserId,
        string status)
    {
        if (status is not ("Accepted" or "Rejected" or "Completed"))
        {
            return null;
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand("""
            UPDATE BookingRequests
            SET Status = @Status,
                WorkerRespondedAt = CASE
                    WHEN @Status IN (N'Accepted', N'Rejected')
                    THEN COALESCE(WorkerRespondedAt, SYSUTCDATETIME())
                    ELSE WorkerRespondedAt
                END
            OUTPUT inserted.BookingRequestID, inserted.CustomerUserID
            WHERE BookingRequestID = @BookingRequestID
              AND Status = CASE WHEN @Status IN (N'Accepted', N'Rejected') THEN N'Pending' ELSE N'Accepted' END
              AND EXISTS
              (
                  SELECT 1
                  FROM WorkerServices AS service
                  WHERE service.WorkerServiceID = BookingRequests.WorkerServiceID
                    AND service.WorkerUserID = @WorkerUserID
              );
            """, connection, transaction);
        command.Parameters.AddWithValue("@BookingRequestID", bookingRequestId);
        command.Parameters.AddWithValue("@WorkerUserID", workerUserId);
        command.Parameters.AddWithValue("@Status", status);

        int customerUserId;
        await using (var reader = await command.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync())
            {
                await transaction.RollbackAsync();
                return null;
            }

            customerUserId = reader.GetInt32(1);
        }

        await using var notificationCommand = new SqlCommand("""
            INSERT INTO BookingNotifications (BookingRequestID, CustomerUserID, Status)
            VALUES (@BookingRequestID, @CustomerUserID, @Status);
            """, connection, transaction);
        notificationCommand.Parameters.AddWithValue("@BookingRequestID", bookingRequestId);
        notificationCommand.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        notificationCommand.Parameters.AddWithValue("@Status", status);
        await notificationCommand.ExecuteNonQueryAsync();

        await using var detailsCommand = new SqlCommand("""
            SELECT customer.Email, customer.Name, worker.Name, service.Category, booking.RequestedFor
            FROM BookingRequests AS booking
            INNER JOIN Users AS customer ON customer.UserID = booking.CustomerUserID
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            INNER JOIN Users AS worker ON worker.UserID = service.WorkerUserID
            WHERE booking.BookingRequestID = @BookingRequestID;
            """, connection, transaction);
        detailsCommand.Parameters.AddWithValue("@BookingRequestID", bookingRequestId);
        BookingStatusEmailDetails details;
        await using (var reader = await detailsCommand.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync())
            {
                throw new InvalidOperationException("Booking details were not found after updating its status.");
            }

            details = new BookingStatusEmailDetails
            {
                CustomerEmail = reader.GetString(0),
                CustomerName = reader.GetString(1),
                WorkerName = reader.GetString(2),
                Category = reader.GetString(3),
                RequestedFor = reader.GetDateTime(4),
                Status = status
            };
        }

        await transaction.CommitAsync();
        return details;
    }

    public async Task<bool> CancelCustomerBookingAsync(int bookingRequestId, int customerUserId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            UPDATE BookingRequests
            SET Status = N'Cancelled'
            WHERE BookingRequestID = @BookingRequestID
              AND CustomerUserID = @CustomerUserID
              AND Status IN (N'Pending', N'Accepted');
            """, connection);
        command.Parameters.AddWithValue("@BookingRequestID", bookingRequestId);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<IReadOnlyList<BookingPaymentViewModel>> GetPayableBookingsAsync(int customerUserId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT booking.BookingRequestID, worker.Name, service.Category, service.StartingCharge
            FROM BookingRequests AS booking
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            INNER JOIN Users AS worker ON worker.UserID = service.WorkerUserID
            WHERE booking.CustomerUserID = @CustomerUserID
              AND booking.Status IN (N'Accepted', N'Completed')
              AND NOT EXISTS
                  (SELECT 1 FROM Payments AS payment WHERE payment.BookingRequestID = booking.BookingRequestID)
            ORDER BY booking.RequestedFor DESC;
            """, connection);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);

        var bookings = new List<BookingPaymentViewModel>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            bookings.Add(new BookingPaymentViewModel
            {
                BookingRequestId = reader.GetInt32(0),
                WorkerName = reader.GetString(1),
                Category = reader.GetString(2),
                Amount = reader.GetDecimal(3)
            });
        }

        return bookings;
    }

    public async Task<BookingPaymentViewModel?> GetPayableBookingAsync(int customerUserId, int bookingRequestId)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT booking.BookingRequestID, worker.Name, service.Category, service.StartingCharge
            FROM BookingRequests AS booking
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            INNER JOIN Users AS worker ON worker.UserID = service.WorkerUserID
            WHERE booking.CustomerUserID = @CustomerUserID
              AND booking.BookingRequestID = @BookingRequestID
              AND booking.Status IN (N'Accepted', N'Completed')
              AND NOT EXISTS
                  (SELECT 1 FROM Payments AS payment WHERE payment.BookingRequestID = booking.BookingRequestID);
            """, connection);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        command.Parameters.AddWithValue("@BookingRequestID", bookingRequestId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new BookingPaymentViewModel
        {
            BookingRequestId = reader.GetInt32(0),
            WorkerName = reader.GetString(1),
            Category = reader.GetString(2),
            Amount = reader.GetDecimal(3)
        };
    }

    public async Task<bool> CreatePaymentRecordAsync(
        int customerUserId,
        int bookingRequestId,
        string paymentMethod,
        string? transferReference)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            INSERT INTO Payments (BookingRequestID, Amount, PaymentMethod, PaymentStatus, TransferReference)
            SELECT booking.BookingRequestID, service.StartingCharge, @PaymentMethod, N'Recorded', @TransferReference
            FROM BookingRequests AS booking
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            WHERE booking.BookingRequestID = @BookingRequestID
              AND booking.CustomerUserID = @CustomerUserID
              AND booking.Status IN (N'Accepted', N'Completed')
              AND NOT EXISTS
                  (SELECT 1 FROM Payments AS payment WHERE payment.BookingRequestID = booking.BookingRequestID);
            """, connection);
        command.Parameters.AddWithValue("@PaymentMethod", paymentMethod);
        command.Parameters.Add("@TransferReference", System.Data.SqlDbType.NVarChar, 100).Value =
            (object?)transferReference?.Trim() ?? DBNull.Value;
        command.Parameters.AddWithValue("@BookingRequestID", bookingRequestId);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<IReadOnlyList<PaymentRecord>> GetPaymentRecordsAsync(
        int? customerUserId = null,
        int? workerUserId = null)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT payment.PaymentID, payment.BookingRequestID, customer.Name, worker.Name,
                   service.Category, payment.Amount, payment.PaymentMethod, payment.PaymentStatus,
                   payment.TransferReference, payment.PaymentDate
            FROM Payments AS payment
            INNER JOIN BookingRequests AS booking ON booking.BookingRequestID = payment.BookingRequestID
            INNER JOIN Users AS customer ON customer.UserID = booking.CustomerUserID
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            INNER JOIN Users AS worker ON worker.UserID = service.WorkerUserID
            WHERE (@CustomerUserID IS NULL OR booking.CustomerUserID = @CustomerUserID)
              AND (@WorkerUserID IS NULL OR service.WorkerUserID = @WorkerUserID)
            ORDER BY payment.PaymentDate DESC;
            """, connection);
        command.Parameters.Add("@CustomerUserID", System.Data.SqlDbType.Int).Value =
            (object?)customerUserId ?? DBNull.Value;
        command.Parameters.Add("@WorkerUserID", System.Data.SqlDbType.Int).Value =
            (object?)workerUserId ?? DBNull.Value;

        var payments = new List<PaymentRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            payments.Add(new PaymentRecord
            {
                PaymentId = reader.GetInt32(0),
                BookingRequestId = reader.GetInt32(1),
                CustomerName = reader.GetString(2),
                WorkerName = reader.GetString(3),
                Category = reader.GetString(4),
                Amount = reader.GetDecimal(5),
                PaymentMethod = reader.GetString(6),
                PaymentStatus = reader.GetString(7),
                TransferReference = reader.IsDBNull(8) ? null : reader.GetString(8),
                PaymentDate = reader.GetDateTime(9)
            });
        }

        return payments;
    }

    public async Task<bool> UpdateManagementStatusAsync(string recordType, int recordId, string status)
    {
        if (recordId <= 0 || !ManagementStatusTransitions.IsKnownStatus(recordType, status))
        {
            return false;
        }

        (string TableName, string IdColumn, string StatusColumn)? target = recordType switch
        {
            "Booking" => ("BookingRequests", "BookingRequestID", "Status"),
            "Payment" => ("Payments", "PaymentID", "PaymentStatus"),
            "Complaint" => ("Complaints", "ComplaintID", "Status"),
            "Refund" => ("RefundRequests", "RefundRequestID", "Status"),
            "Issue" => ("SystemIssues", "IssueID", "Status"),
            _ => null
        };
        if (target is null)
        {
            return false;
        }
        var (tableName, idColumn, statusColumn) = target.Value;

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        if (recordType == "Refund" && status == "Refunded")
        {
            await using var refundDetailsCommand = new SqlCommand("""
                SELECT refund.Status, payment.PaymentStatus, payment.PaymentID
                FROM RefundRequests AS refund WITH (UPDLOCK, ROWLOCK)
                INNER JOIN Payments AS payment WITH (UPDLOCK, ROWLOCK)
                    ON payment.PaymentID = refund.PaymentID
                WHERE refund.RefundRequestID = @ID;
                """, connection, transaction);
            refundDetailsCommand.Parameters.AddWithValue("@ID", recordId);
            string refundStatus;
            string paymentStatus;
            int paymentId;
            await using (var reader = await refundDetailsCommand.ExecuteReaderAsync())
            {
                if (!await reader.ReadAsync())
                {
                    await transaction.RollbackAsync();
                    return false;
                }

                refundStatus = reader.GetString(0);
                paymentStatus = reader.GetString(1);
                paymentId = reader.GetInt32(2);
            }

            if (!ManagementStatusTransitions.CanTransition(recordType, refundStatus, status)
                || paymentStatus is not ("Recorded" or "Confirmed"))
            {
                await transaction.RollbackAsync();
                return false;
            }

            await using var refundUpdateCommand = new SqlCommand("""
                UPDATE RefundRequests
                SET Status = @Status
                WHERE RefundRequestID = @ID AND Status = @CurrentStatus;
                """, connection, transaction);
            refundUpdateCommand.Parameters.AddWithValue("@Status", status);
            refundUpdateCommand.Parameters.AddWithValue("@ID", recordId);
            refundUpdateCommand.Parameters.AddWithValue("@CurrentStatus", refundStatus);
            if (await refundUpdateCommand.ExecuteNonQueryAsync() != 1)
            {
                await transaction.RollbackAsync();
                return false;
            }

            await using var paymentUpdateCommand = new SqlCommand("""
                UPDATE Payments
                SET PaymentStatus = N'Refunded'
                WHERE PaymentID = @PaymentID AND PaymentStatus = @CurrentPaymentStatus;
                """, connection, transaction);
            paymentUpdateCommand.Parameters.AddWithValue("@PaymentID", paymentId);
            paymentUpdateCommand.Parameters.AddWithValue("@CurrentPaymentStatus", paymentStatus);
            if (await paymentUpdateCommand.ExecuteNonQueryAsync() != 1)
            {
                await transaction.RollbackAsync();
                return false;
            }

            await transaction.CommitAsync();
            return true;
        }

        var selectSql = $"SELECT {statusColumn} FROM {tableName} WITH (UPDLOCK, ROWLOCK) WHERE {idColumn} = @ID;";
        await using var currentStatusCommand = new SqlCommand(selectSql, connection, transaction);
        currentStatusCommand.Parameters.AddWithValue("@ID", recordId);
        var currentStatus = (string?)await currentStatusCommand.ExecuteScalarAsync();
        if (currentStatus == null || !ManagementStatusTransitions.CanTransition(recordType, currentStatus, status))
        {
            await transaction.RollbackAsync();
            return false;
        }

        var updateSql = $"""
            UPDATE {tableName}
            SET {statusColumn} = @Status
            WHERE {idColumn} = @ID AND {statusColumn} = @CurrentStatus;
            """;
        await using var updateCommand = new SqlCommand(updateSql, connection, transaction);
        updateCommand.Parameters.AddWithValue("@ID", recordId);
        updateCommand.Parameters.AddWithValue("@Status", status);
        updateCommand.Parameters.AddWithValue("@CurrentStatus", currentStatus);
        if (await updateCommand.ExecuteNonQueryAsync() != 1)
        {
            await transaction.RollbackAsync();
            return false;
        }

        await transaction.CommitAsync();
        return true;
    }

    public async Task<bool> CreateComplaintAsync(int customerUserId, int? bookingRequestId, string description)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            INSERT INTO Complaints (CustomerUserID, BookingRequestID, Description)
            SELECT @CustomerUserID, @BookingRequestID, @Description
            WHERE @BookingRequestID IS NULL
               OR EXISTS
                  (SELECT 1 FROM BookingRequests
                   WHERE BookingRequestID = @BookingRequestID AND CustomerUserID = @CustomerUserID);
            """, connection);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        command.Parameters.Add("@BookingRequestID", System.Data.SqlDbType.Int).Value =
            (object?)bookingRequestId ?? DBNull.Value;
        command.Parameters.AddWithValue("@Description", description.Trim());
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<IReadOnlyList<ComplaintRecord>> GetComplaintsAsync(int? customerUserId = null)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT complaint.ComplaintID, customer.Name, worker.Name, complaint.BookingRequestID,
                   complaint.Description, complaint.Status, complaint.CreatedAt
            FROM Complaints AS complaint
            INNER JOIN Users AS customer ON customer.UserID = complaint.CustomerUserID
            LEFT JOIN BookingRequests AS booking ON booking.BookingRequestID = complaint.BookingRequestID
            LEFT JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            LEFT JOIN Users AS worker ON worker.UserID = service.WorkerUserID
            WHERE @CustomerUserID IS NULL OR complaint.CustomerUserID = @CustomerUserID
            ORDER BY complaint.CreatedAt DESC;
            """, connection);
        command.Parameters.Add("@CustomerUserID", System.Data.SqlDbType.Int).Value =
            (object?)customerUserId ?? DBNull.Value;

        var complaints = new List<ComplaintRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            complaints.Add(new ComplaintRecord
            {
                ComplaintId = reader.GetInt32(0),
                CustomerName = reader.GetString(1),
                WorkerName = reader.IsDBNull(2) ? null : reader.GetString(2),
                BookingRequestId = reader.IsDBNull(3) ? null : reader.GetInt32(3),
                Description = reader.GetString(4),
                Status = reader.GetString(5),
                CreatedAt = reader.GetDateTime(6)
            });
        }

        return complaints;
    }

    public async Task<bool> CreateRefundRequestAsync(int customerUserId, int paymentId, string reason)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            INSERT INTO RefundRequests (PaymentID, CustomerUserID, Reason)
            SELECT payment.PaymentID, @CustomerUserID, @Reason
            FROM Payments AS payment
            INNER JOIN BookingRequests AS booking ON booking.BookingRequestID = payment.BookingRequestID
            WHERE payment.PaymentID = @PaymentID
              AND booking.CustomerUserID = @CustomerUserID
              AND payment.PaymentStatus IN (N'Recorded', N'Confirmed')
              AND NOT EXISTS
                  (SELECT 1 FROM RefundRequests AS existing
                   WHERE existing.PaymentID = payment.PaymentID
                     AND existing.Status NOT IN (N'Rejected'));
            """, connection);
        command.Parameters.AddWithValue("@CustomerUserID", customerUserId);
        command.Parameters.AddWithValue("@Reason", reason.Trim());
        command.Parameters.AddWithValue("@PaymentID", paymentId);
        return await command.ExecuteNonQueryAsync() == 1;
    }

    public async Task<IReadOnlyList<RefundRecord>> GetRefundRequestsAsync(int? customerUserId = null)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT refund.RefundRequestID, payment.PaymentID, customer.Name, worker.Name,
                   payment.Amount, refund.Reason, refund.Status, refund.CreatedAt
            FROM RefundRequests AS refund
            INNER JOIN Payments AS payment ON payment.PaymentID = refund.PaymentID
            INNER JOIN BookingRequests AS booking ON booking.BookingRequestID = payment.BookingRequestID
            INNER JOIN Users AS customer ON customer.UserID = refund.CustomerUserID
            INNER JOIN WorkerServices AS service ON service.WorkerServiceID = booking.WorkerServiceID
            INNER JOIN Users AS worker ON worker.UserID = service.WorkerUserID
            WHERE @CustomerUserID IS NULL OR refund.CustomerUserID = @CustomerUserID
            ORDER BY refund.CreatedAt DESC;
            """, connection);
        command.Parameters.Add("@CustomerUserID", System.Data.SqlDbType.Int).Value =
            (object?)customerUserId ?? DBNull.Value;

        var refunds = new List<RefundRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            refunds.Add(new RefundRecord
            {
                RefundRequestId = reader.GetInt32(0),
                PaymentId = reader.GetInt32(1),
                CustomerName = reader.GetString(2),
                WorkerName = reader.GetString(3),
                Amount = reader.GetDecimal(4),
                Reason = reader.GetString(5),
                Status = reader.GetString(6),
                CreatedAt = reader.GetDateTime(7)
            });
        }

        return refunds;
    }

    public async Task CreateSystemIssueAsync(int reportedByUserId, string description)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            INSERT INTO SystemIssues (ReportedByUserID, Description)
            VALUES (@ReportedByUserID, @Description);
            """, connection);
        command.Parameters.AddWithValue("@ReportedByUserID", reportedByUserId);
        command.Parameters.AddWithValue("@Description", description.Trim());
        await command.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<SystemIssueRecord>> GetSystemIssuesAsync()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT issue.IssueID, [user].Name, issue.Description, issue.Status, issue.ReportDate
            FROM SystemIssues AS issue
            INNER JOIN Users AS [user] ON [user].UserID = issue.ReportedByUserID
            ORDER BY issue.ReportDate DESC;
            """, connection);

        var issues = new List<SystemIssueRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            issues.Add(new SystemIssueRecord
            {
                IssueId = reader.GetInt32(0),
                ReportedBy = reader.GetString(1),
                Description = reader.GetString(2),
                Status = reader.GetString(3),
                ReportDate = reader.GetDateTime(4)
            });
        }

        return issues;
    }

    public async Task<AdminDashboardViewModel> GetAdminDashboardAsync()
    {
        var users = await GetAdminUsersAsync();
        var bookings = await GetBookingRequestsAsync(0, forWorker: true, all: true);
        var payments = await GetPaymentRecordsAsync();
        var complaints = await GetComplaintsAsync();
        var refunds = await GetRefundRequestsAsync();
        var issues = await GetSystemIssuesAsync();
        var categories = await GetServiceCategoriesAsync();
        var statusCounts = await GetManagementStatusCountsAsync();
        return new AdminDashboardViewModel
        {
            Users = users,
            Bookings = bookings,
            Payments = payments,
            Complaints = complaints,
            Refunds = refunds,
            Issues = issues,
            Categories = categories,
            StatusCounts = statusCounts
        };
    }

    private async Task<IReadOnlyList<AdminUserRecord>> GetAdminUsersAsync()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT u.UserID, u.Name, u.Email, u.Phone, u.Role, u.IsActive, u.CreatedAt,
                   COALESCE(customer.City, worker.City), COALESCE(customer.Street, worker.Street),
                   worker.ProviderType, worker.ShopName, worker.ExperienceYears, worker.Availability,
                   worker.IsIdentityVerified, worker.IdentityVerifiedAt, verifier.Name, worker.CnicProtected
            FROM Users AS u
            LEFT JOIN CustomerProfiles AS customer ON customer.UserID = u.UserID
            LEFT JOIN WorkerProfiles AS worker ON worker.UserID = u.UserID
            LEFT JOIN Users AS verifier ON verifier.UserID = worker.IdentityVerifiedByUserID
            ORDER BY u.CreatedAt DESC, u.UserID DESC;
            """, connection);

        var users = new List<AdminUserRecord>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            users.Add(new AdminUserRecord
            {
                UserId = reader.GetInt32(0),
                Name = reader.GetString(1),
                Email = reader.GetString(2),
                Phone = reader.GetString(3),
                Role = reader.GetString(4),
                IsActive = reader.GetBoolean(5),
                CreatedAt = reader.GetDateTime(6),
                City = reader.IsDBNull(7) ? null : reader.GetString(7),
                Street = reader.IsDBNull(8) ? null : reader.GetString(8),
                ProviderType = reader.IsDBNull(9) ? null : reader.GetString(9),
                ShopName = reader.IsDBNull(10) ? null : reader.GetString(10),
                ExperienceYears = reader.IsDBNull(11) ? null : reader.GetInt32(11),
                Availability = reader.IsDBNull(12) ? null : reader.GetString(12),
                IsIdentityVerified = !reader.IsDBNull(13) && reader.GetBoolean(13),
                IdentityVerifiedAt = reader.IsDBNull(14)
                    ? null
                    : DateTime.SpecifyKind(reader.GetDateTime(14), DateTimeKind.Utc),
                IdentityVerifiedBy = reader.IsDBNull(15) ? null : reader.GetString(15),
                Cnic = reader.IsDBNull(16) ? null : _workerCnicProtector.Unprotect(reader.GetString(16))
            });
        }

        return users;
    }

    private async Task<IReadOnlyList<ManagementStatusCount>> GetManagementStatusCountsAsync()
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT N'Booking' AS RecordType, Status, COUNT(*) AS RecordCount
            FROM BookingRequests
            GROUP BY Status
            UNION ALL
            SELECT N'Payment', PaymentStatus, COUNT(*)
            FROM Payments
            GROUP BY PaymentStatus
            ORDER BY RecordType, Status;
            """, connection);

        var counts = new List<ManagementStatusCount>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            counts.Add(new ManagementStatusCount
            {
                RecordType = reader.GetString(0),
                Status = reader.GetString(1),
                Count = reader.GetInt32(2)
            });
        }

        return counts;
    }
}
