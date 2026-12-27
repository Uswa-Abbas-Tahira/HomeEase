using System.IO;
using System.Net.Mail;
using System.Security.Claims;
using HomeEase.Data;
using HomeEase.Models;
using HomeEase.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace HomeEase.Controllers;

[Authorize(Roles = "Worker")]
public class WorkerController : Controller
{
    private const long MaximumProfilePhotoBytes = 5 * 1024 * 1024;
    private readonly DatabaseHelper _database;
    private readonly IWebHostEnvironment _environment;
    private readonly IEmailService _emailService;
    private readonly ILogger<WorkerController> _logger;

    public WorkerController(
        DatabaseHelper database,
        IWebHostEnvironment environment,
        IEmailService emailService,
        ILogger<WorkerController> logger)
    {
        _database = database;
        _environment = environment;
        _emailService = emailService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Dashboard()
    {
        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        var profile = await _database.GetWorkerProfileForEditAsync(userId.Value);
        if (profile == null)
        {
            return NotFound();
        }

        var requests = await _database.GetBookingRequestsAsync(userId.Value, forWorker: true);
        var payments = await _database.GetPaymentRecordsAsync(workerUserId: userId.Value);
        return View(new WorkerDashboardViewModel
        {
            WorkerName = profile.Name,
            PendingRequests = requests.Count(request => request.Status == "Pending"),
            ActiveRequests = requests.Count(request => request.Status == "Accepted"),
            PaymentRecords = payments.Count,
            RecentRequests = requests.Take(5).ToList()
        });
    }

    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        var profile = await _database.GetWorkerProfileForEditAsync(userId.Value);
        if (profile == null)
        {
            return NotFound();
        }

        profile.Services = (await _database.GetWorkerServiceEditItemsAsync(userId.Value)).ToList();
        return View(profile);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestFormLimits(MultipartBodyLengthLimit = 5_500_000)]
    public async Task<IActionResult> Profile(WorkerProfileEditViewModel model)
    {
        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        var currentProfile = await _database.GetWorkerProfileForEditAsync(userId.Value);
        if (currentProfile == null)
        {
            return NotFound();
        }

        model.ProfilePhotoFileName = currentProfile.ProfilePhotoFileName;
        string? profilePhotoExtension = null;
        if (model.ProfilePhoto is { Length: > 0 } photo)
        {
            if (photo.Length > MaximumProfilePhotoBytes)
            {
                ModelState.AddModelError(nameof(model.ProfilePhoto), "Choose an image smaller than 5 MB.");
            }
            else
            {
                profilePhotoExtension = await GetProfilePhotoExtensionAsync(photo);
                if (profilePhotoExtension == null)
                {
                    ModelState.AddModelError(nameof(model.ProfilePhoto), "Choose a valid JPG, PNG, or WebP image.");
                }
            }
        }

        if (model.ProviderType is not ("Shop" or "Freelancer"))
        {
            ModelState.AddModelError(nameof(model.ProviderType), "Choose shop or freelancer.");
        }

        if (!string.IsNullOrWhiteSpace(model.Availability)
            && !WorkerAvailabilityMatcher.ValidateDescription(model.Availability, out var availabilityError))
        {
            ModelState.AddModelError(nameof(model.Availability), availabilityError);
        }

        if (model.ProviderType == "Shop" && string.IsNullOrWhiteSpace(model.ShopName))
        {
            ModelState.AddModelError(nameof(model.ShopName), "Enter your shop or business name.");
        }

        if (model.ProviderType != "Shop")
        {
            model.ShopName = null;
        }

        var categories = await _database.GetServiceCategoriesAsync(activeOnly: true);
        var activeNames = categories.Select(category => category.ServiceName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        model.Services ??= [];
        model.Services = model.Services
            .Where(service => activeNames.Contains(service.Category))
            .GroupBy(service => service.Category, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        if (!model.Services.Any(service => service.IsOffered))
        {
            ModelState.AddModelError(nameof(model.Services), "Choose at least one service you offer.");
        }

        foreach (var service in model.Services)
        {
            if (service.ChargeUnit is not ("hour" or "job"))
            {
                ModelState.AddModelError(nameof(model.Services), $"Choose a charge unit for {service.Category}.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var previousPhotoFileName = currentProfile.ProfilePhotoFileName;
        model.ProfilePhotoFileName = model.RemoveProfilePhoto ? null : previousPhotoFileName;
        if (model.ProfilePhoto is { Length: > 0 } uploadedPhoto && profilePhotoExtension != null)
        {
            try
            {
                model.ProfilePhotoFileName = await SaveProfilePhotoAsync(uploadedPhoto, profilePhotoExtension);
            }
            catch (IOException exception)
            {
                _logger.LogError(exception, "Could not save a profile photo for worker {WorkerUserId}.", userId.Value);
                ModelState.AddModelError(nameof(model.ProfilePhoto), "The photo could not be saved. Please try again.");
                model.ProfilePhotoFileName = previousPhotoFileName;
                return View(model);
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.LogError(exception, "Could not save a profile photo for worker {WorkerUserId}.", userId.Value);
                ModelState.AddModelError(nameof(model.ProfilePhoto), "The photo could not be saved. Please contact support.");
                model.ProfilePhotoFileName = previousPhotoFileName;
                return View(model);
            }
        }

        try
        {
            await _database.UpdateWorkerProfileAsync(userId.Value, model);
        }
        catch (SqlException exception)
        {
            _logger.LogError(exception, "Could not update profile for worker {WorkerUserId}.", userId.Value);
            if (!string.Equals(previousPhotoFileName, model.ProfilePhotoFileName, StringComparison.Ordinal))
            {
                DeleteProfilePhoto(model.ProfilePhotoFileName, userId.Value);
            }

            model.ProfilePhotoFileName = previousPhotoFileName;
            ModelState.AddModelError(string.Empty, "Your profile could not be saved. Please try again later.");
            return View(model);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError(exception, "Could not update profile for worker {WorkerUserId}.", userId.Value);
            if (!string.Equals(previousPhotoFileName, model.ProfilePhotoFileName, StringComparison.Ordinal))
            {
                DeleteProfilePhoto(model.ProfilePhotoFileName, userId.Value);
            }

            model.ProfilePhotoFileName = previousPhotoFileName;
            ModelState.AddModelError(string.Empty, "Your worker profile could not be found. Please reload the page.");
            return View(model);
        }

        if (!string.Equals(previousPhotoFileName, model.ProfilePhotoFileName, StringComparison.Ordinal))
        {
            DeleteProfilePhoto(previousPhotoFileName, userId.Value);
        }

        TempData["Message"] = "Your worker profile and service listings were updated.";
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet]
    public async Task<IActionResult> Requests()
    {
        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        var requests = await _database.GetBookingRequestsAsync(userId.Value, forWorker: true);
        ViewData["ForWorker"] = true;
        return View("~/Views/Booking/Mine.cshtml", requests);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateBookingStatus(int bookingRequestId, string status)
    {
        if (bookingRequestId <= 0 || status is not ("Accepted" or "Rejected" or "Completed"))
        {
            return BadRequest();
        }

        var userId = await GetCurrentUserIdAsync();
        if (userId == null)
        {
            return Forbid();
        }

        var emailDetails = await _database.UpdateBookingRequestStatusAsync(bookingRequestId, userId.Value, status);
        if (emailDetails == null)
        {
            TempData["Error"] = "That request cannot be updated. It may no longer be pending or assigned to you.";
        }
        else
        {
            TempData["Message"] = $"Booking request marked {status.ToLowerInvariant()}.";
            try
            {
                await _emailService.SendBookingStatusUpdateAsync(emailDetails);
            }
            catch (SmtpException exception)
            {
                _logger.LogError(exception, "Could not email customer about booking request {BookingRequestId} status {Status}.",
                    bookingRequestId, status);
                TempData["Error"] = "The booking status was updated and an in-app notification was saved, but the email could not be sent.";
            }
            catch (InvalidOperationException exception)
            {
                _logger.LogError(exception, "Could not email customer about booking request {BookingRequestId} status {Status}.",
                    bookingRequestId, status);
                TempData["Error"] = "The booking status was updated and an in-app notification was saved, but email is not configured correctly.";
            }
            catch (FormatException exception)
            {
                _logger.LogError(exception, "Could not email customer about booking request {BookingRequestId} status {Status}.",
                    bookingRequestId, status);
                TempData["Error"] = "The booking status was updated and an in-app notification was saved, but email settings need attention.";
            }
        }

        return RedirectToAction(nameof(Requests));
    }

    private async Task<int?> GetCurrentUserIdAsync()
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        return email == null ? null : await _database.FindUserIdByEmailAsync(email);
    }

    private static async Task<string?> GetProfilePhotoExtensionAsync(IFormFile photo)
    {
        await using var stream = photo.OpenReadStream();
        var header = new byte[12];
        var bytesRead = await stream.ReadAsync(header.AsMemory());

        if (bytesRead >= 3 && header[0] == 0xff && header[1] == 0xd8 && header[2] == 0xff)
        {
            return ".jpg";
        }

        if (bytesRead >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4e && header[3] == 0x47
            && header[4] == 0x0d && header[5] == 0x0a && header[6] == 0x1a && header[7] == 0x0a)
        {
            return ".png";
        }

        if (bytesRead >= 12
            && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
            && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
        {
            return ".webp";
        }

        return null;
    }

    private async Task<string> SaveProfilePhotoAsync(IFormFile photo, string extension)
    {
        var directory = GetProfilePhotoDirectory();
        Directory.CreateDirectory(directory);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(directory, fileName);
        await using var destination = System.IO.File.Create(path);
        await photo.CopyToAsync(destination);
        return fileName;
    }

    private string GetProfilePhotoDirectory() =>
        Path.Combine(_environment.ContentRootPath, "App_Data", "worker-photos");

    private void DeleteProfilePhoto(string? fileName, int workerUserId)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        var path = Path.Combine(GetProfilePhotoDirectory(), Path.GetFileName(fileName));
        try
        {
            System.IO.File.Delete(path);
        }
        catch (IOException exception)
        {
            _logger.LogWarning(exception, "Could not remove the previous profile photo for worker {WorkerUserId}.", workerUserId);
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogWarning(exception, "Could not remove the previous profile photo for worker {WorkerUserId}.", workerUserId);
        }
    }
}
