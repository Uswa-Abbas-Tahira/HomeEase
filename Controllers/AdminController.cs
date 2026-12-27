using System.Security.Claims;
using HomeEase.Data;
using HomeEase.Models;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace HomeEase.Controllers;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly DatabaseHelper _database;
    private readonly ILogger<AdminController> _logger;

    public AdminController(DatabaseHelper database, ILogger<AdminController> logger)
    {
        _database = database;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        return View(await _database.GetAdminDashboardAsync());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(string recordType, int recordId, string status)
    {
        if (recordId <= 0 || !ManagementStatusTransitions.IsKnownStatus(recordType, status))
        {
            TempData["Error"] = "Choose a valid record and status.";
            return RedirectToAction(nameof(Index));
        }

        if (!await _database.UpdateManagementStatusAsync(recordType, recordId, status))
        {
            TempData["Error"] = "The record no longer exists or that status change is not allowed.";
        }
        else
        {
            TempData["Message"] = $"{recordType} status updated.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCategory(ServiceCategoryFormViewModel model)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Enter a category name and description within the allowed lengths.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            if (await _database.AddServiceCategoryAsync(model.ServiceName, model.Description))
            {
                TempData["Message"] = "Service category created.";
            }
            else
            {
                TempData["Error"] = "A service category with that name already exists.";
            }
        }
        catch (SqlException exception) when (exception.Number is 2601 or 2627)
        {
            _logger.LogInformation(exception, "Category creation conflicted with an existing category.");
            TempData["Error"] = "A service category with that name already exists.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetCategoryActive(int categoryId, bool isActive)
    {
        if (categoryId <= 0 || !await _database.SetServiceCategoryActiveAsync(categoryId, isActive))
        {
            TempData["Error"] = "The selected service category no longer exists.";
        }
        else
        {
            TempData["Message"] = "Service category updated.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetWorkerVerification(int workerUserId, bool isVerified)
    {
        if (workerUserId <= 0)
        {
            TempData["Error"] = "Choose a valid worker account.";
            return RedirectToAction(nameof(Index));
        }

        var email = User.FindFirstValue(ClaimTypes.Email);
        var adminUserId = email == null ? null : await _database.FindUserIdByEmailAsync(email);
        if (adminUserId == null)
        {
            return Forbid();
        }

        if (!await _database.SetWorkerIdentityVerificationAsync(workerUserId, adminUserId.Value, isVerified))
        {
            TempData["Error"] = "The worker identity status could not be updated.";
        }
        else
        {
            TempData["Message"] = isVerified
                ? "Worker marked identity verified."
                : "Worker identity verification removed.";
        }

        return RedirectToAction(nameof(Index));
    }
}
