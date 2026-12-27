using System.Security.Claims;
using HomeEase.Data;
using HomeEase.Models;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace HomeEase.Controllers;

[Authorize(Roles = "Customer,Worker")]
public class SupportController : Controller
{
    private readonly DatabaseHelper _database;
    private readonly ILogger<SupportController> _logger;

    public SupportController(DatabaseHelper database, ILogger<SupportController> logger)
    {
        _database = database;
        _logger = logger;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult TrustAndSafety()
    {
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Payments()
    {
        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        var isWorker = User.IsInRole("Worker");
        return View(new CustomerPaymentsViewModel
        {
            PayableBookings = isWorker ? [] : await _database.GetPayableBookingsAsync(userId.Value),
            Records = isWorker
                ? await _database.GetPaymentRecordsAsync(workerUserId: userId.Value)
                : await _database.GetPaymentRecordsAsync(customerUserId: userId.Value),
            IsWorker = isWorker
        });
    }

    [HttpGet]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> RecordPayment(int bookingRequestId)
    {
        var userId = await GetCurrentUserIdAsync();
        var booking = userId == null ? null : await _database.GetPayableBookingAsync(userId.Value, bookingRequestId);
        return booking == null ? NotFound() : View(booking);
    }

    [HttpPost]
    [Authorize(Roles = "Customer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment(BookingPaymentViewModel model)
    {
        var userId = await GetCurrentUserIdAsync();
        var booking = userId == null ? null : await _database.GetPayableBookingAsync(userId.Value, model.BookingRequestId);
        if (booking == null)
        {
            return NotFound();
        }

        model.WorkerName = booking.WorkerName;
        model.Category = booking.Category;
        model.Amount = booking.Amount;
        if (model.PaymentMethod is not ("Cash" or "Easypaisa" or "JazzCash" or "Raast"))
        {
            ModelState.AddModelError(nameof(model.PaymentMethod), "Choose a listed payment method.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var created = await _database.CreatePaymentRecordAsync(
            userId!.Value,
            model.BookingRequestId,
            model.PaymentMethod,
            model.TransferReference);
        if (!created)
        {
            ModelState.AddModelError(string.Empty, "A payment record could not be created for this booking.");
            return View(model);
        }

        TempData["Message"] = "Payment details recorded. This records the transfer only; it does not process a payment.";
        return RedirectToAction(nameof(Payments));
    }

    [HttpGet]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Complaints(int? bookingRequestId = null)
    {
        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        ViewData["Complaints"] = await _database.GetComplaintsAsync(userId.Value);
        return View(new ComplaintFormViewModel { BookingRequestId = bookingRequestId });
    }

    [HttpPost]
    [Authorize(Roles = "Customer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Complaints(ComplaintFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            var userId = await GetCurrentUserIdAsync();
            if (userId == null)
            {
                return Forbid();
            }

            ViewData["Complaints"] = await _database.GetComplaintsAsync(userId.Value);
            return View(model);
        }

        var customerId = await GetCurrentUserIdAsync();
        if (customerId == null)
        {
            return Forbid();
        }

        var created = await _database.CreateComplaintAsync(customerId.Value, model.BookingRequestId, model.Description);
        if (!created)
        {
            ModelState.AddModelError(nameof(model.BookingRequestId), "Select one of your own bookings.");
            ViewData["Complaints"] = await _database.GetComplaintsAsync(customerId.Value);
            return View(model);
        }

        TempData["Message"] = "Your complaint was sent to HomeEase support.";
        return RedirectToAction(nameof(Complaints));
    }

    [HttpGet]
    public IActionResult ReportIssue()
    {
        return View(new SystemIssueFormViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportIssue(SystemIssueFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        try
        {
            await _database.CreateSystemIssueAsync(userId.Value, model.Description);
        }
        catch (SqlException exception)
        {
            _logger.LogError(exception, "Could not save a system issue report for user {UserId}.", userId.Value);
            ModelState.AddModelError(string.Empty, "We could not save your report right now. Please try again later.");
            return View(model);
        }

        TempData["Message"] = "Your issue was reported to HomeEase support.";
        return RedirectToAction(nameof(ReportIssue));
    }

    [HttpGet]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> RequestRefund(int paymentId)
    {
        var customerId = await GetCurrentUserIdAsync();
        var payment = customerId == null
            ? null
            : (await _database.GetPaymentRecordsAsync(customerUserId: customerId.Value))
                .FirstOrDefault(record => record.PaymentId == paymentId);
        return payment == null
            ? NotFound()
            : View(new RefundFormViewModel
            {
                PaymentId = payment.PaymentId,
                WorkerName = payment.WorkerName,
                Amount = payment.Amount
            });
    }

    [HttpPost]
    [Authorize(Roles = "Customer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestRefund(RefundFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            var customerId = await GetCurrentUserIdAsync();
            var payment = customerId == null
                ? null
                : (await _database.GetPaymentRecordsAsync(customerUserId: customerId.Value))
                    .FirstOrDefault(record => record.PaymentId == model.PaymentId);
            if (payment == null)
            {
                return NotFound();
            }

            model.WorkerName = payment.WorkerName;
            model.Amount = payment.Amount;
            return View(model);
        }

        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        if (!await _database.CreateRefundRequestAsync(userId.Value, model.PaymentId, model.Reason))
        {
            ModelState.AddModelError(string.Empty, "A refund request could not be created for this payment.");
            return View(model);
        }

        TempData["Message"] = "Your refund request was sent to HomeEase support.";
        return RedirectToAction(nameof(Payments));
    }

    private async Task<int?> GetCurrentUserIdAsync()
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        return email == null ? null : await _database.FindUserIdByEmailAsync(email);
    }
}
