using System.Security.Claims;
using HomeEase.Data;
using HomeEase.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeEase.Controllers;

[Authorize(Roles = "Customer,Worker")]
public class BookingController : Controller
{
    private readonly DatabaseHelper _database;

    public BookingController(DatabaseHelper database)
    {
        _database = database;
    }

    [HttpGet]
    [Authorize(Roles = "Customer")]
    [ActionName("Request")]
    public async Task<IActionResult> RequestBooking(int serviceId)
    {
        var service = await _database.GetWorkerServiceByIdAsync(serviceId);
        if (service == null)
        {
            return NotFound();
        }

        return View(CreateRequestViewModel(service));
    }

    [HttpPost]
    [Authorize(Roles = "Customer")]
    [ValidateAntiForgeryToken]
    [ActionName("Request")]
    public async Task<IActionResult> SubmitRequest(BookingRequestViewModel model)
    {
        var service = await _database.GetWorkerServiceByIdAsync(model.ServiceId);
        if (service == null)
        {
            return NotFound();
        }

        model.WorkerName = service.WorkerName;
        model.Category = service.Category;
        model.StartingCharge = service.StartingCharge;
        model.ChargeUnit = service.ChargeUnit;

        if (model.RequestedFor <= DateTime.Now)
        {
            ModelState.AddModelError(nameof(model.RequestedFor), "Choose a future date and time.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = User.FindFirstValue(ClaimTypes.Email);
        var customerUserId = email == null ? null : await _database.FindUserIdByEmailAsync(email);
        if (customerUserId == null)
        {
            return Forbid();
        }

        var created = await _database.CreateBookingRequestAsync(
            customerUserId.Value,
            service.ServiceId,
            model.RequestedFor,
            model.Address,
            model.Notes);

        if (!created)
        {
            ModelState.AddModelError(string.Empty, "This service is no longer available. Please choose another worker.");
            return View(model);
        }

        TempData["Message"] = "Your booking request has been sent to the worker.";
        return RedirectToAction(nameof(Mine));
    }

    [HttpGet]
    public async Task<IActionResult> Mine()
    {
        var forWorker = User.IsInRole("Worker");
        var email = User.FindFirstValue(ClaimTypes.Email);
        var userId = email == null ? null : await _database.FindUserIdByEmailAsync(email);
        if (userId == null)
        {
            return Forbid();
        }

        ViewData["ForWorker"] = forWorker;
        ViewData["Title"] = forWorker ? "Incoming requests" : "My booking requests";
        if (!forWorker)
        {
            ViewData["Notifications"] = await _database.GetBookingStatusNotificationsAsync(userId.Value);
        }

        var requests = await _database.GetBookingRequestsAsync(userId.Value, forWorker);
        return View(requests);
    }

    [HttpPost]
    [Authorize(Roles = "Customer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkNotificationRead(int notificationId)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var customerUserId = email == null ? null : await _database.FindUserIdByEmailAsync(email);
        if (customerUserId == null)
        {
            return Forbid();
        }

        if (!await _database.MarkBookingStatusNotificationReadAsync(notificationId, customerUserId.Value))
        {
            TempData["Error"] = "That notification could not be found.";
        }

        return RedirectToAction(nameof(Mine));
    }

    [HttpPost]
    [Authorize(Roles = "Customer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int bookingRequestId)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var customerUserId = email == null ? null : await _database.FindUserIdByEmailAsync(email);
        if (customerUserId == null)
        {
            return Forbid();
        }

        if (await _database.CancelCustomerBookingAsync(bookingRequestId, customerUserId.Value))
        {
            TempData["Message"] = "Booking request cancelled.";
        }
        else
        {
            TempData["Error"] = "The booking could not be cancelled, or it is no longer cancellable.";
        }

        return RedirectToAction(nameof(Mine));
    }

    [HttpPost]
    [Authorize(Roles = "Customer")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(BookingReviewFormViewModel model)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var customerUserId = email == null ? null : await _database.FindUserIdByEmailAsync(email);
        if (customerUserId == null)
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Choose a rating from 1 to 5 and keep your review under 1,000 characters.";
            return RedirectToAction(nameof(Mine));
        }

        var saved = await _database.SaveBookingReviewAsync(
            model.BookingRequestId,
            customerUserId.Value,
            model.Rating,
            model.ReviewText);
        TempData[saved ? "Message" : "Error"] = saved
            ? "Thanks for sharing your review."
            : "Only completed bookings that you have not reviewed can be reviewed.";

        return RedirectToAction(nameof(Mine));
    }

    private static BookingRequestViewModel CreateRequestViewModel(WorkerServiceListing service) =>
        new()
        {
            ServiceId = service.ServiceId,
            WorkerName = service.WorkerName,
            Category = service.Category,
            StartingCharge = service.StartingCharge,
            ChargeUnit = service.ChargeUnit
        };
}
