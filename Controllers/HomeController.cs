using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using HomeEase.Data;
using HomeEase.Models;

namespace HomeEase.Controllers;

public class HomeController : Controller
{
    private readonly DatabaseHelper _database;

    public HomeController(DatabaseHelper database)
    {
        _database = database;
    }

    public async Task<IActionResult> Index(
        string? category = null,
        string? city = null,
        decimal? minPrice = null,
        decimal? maxPrice = null,
        string[]? days = null,
        string? time = null,
        string? featuredCity = null)
    {
        if (User.IsInRole("Worker"))
        {
            return RedirectToAction("Dashboard", "Worker");
        }
        if (User.IsInRole("Admin"))
        {
            return RedirectToAction("Index", "Admin");
        }

        var categories = await _database.GetServiceCategoriesAsync(activeOnly: true);
        var selectedCategory = categories.FirstOrDefault(item =>
            string.Equals(item.ServiceName, category, StringComparison.OrdinalIgnoreCase))?.ServiceName;
        var selectedFeaturedCity = HomeEaseCities.All[0];
        if (!string.IsNullOrWhiteSpace(featuredCity))
        {
            var canonicalFeaturedCity = HomeEaseCities.All.FirstOrDefault(item =>
                string.Equals(item, featuredCity.Trim(), StringComparison.OrdinalIgnoreCase));
            if (canonicalFeaturedCity == null)
            {
                ModelState.AddModelError(nameof(featuredCity), "Choose one of the available cities.");
            }
            else
            {
                selectedFeaturedCity = canonicalFeaturedCity;
            }
        }

        minPrice ??= HomeServicePricing.MinimumFilterPrice;
        if (minPrice.Value < HomeServicePricing.MinimumFilterPrice)
        {
            ModelState.AddModelError(
                nameof(minPrice),
                $"Minimum price must be at least PKR {HomeServicePricing.MinimumFilterPrice:N0}.");
        }
        else if (minPrice.Value > 99_999_999.99m)
        {
            ModelState.AddModelError(nameof(minPrice), "Minimum price cannot exceed PKR 99,999,999.99.");
        }
        if (maxPrice.HasValue
            && maxPrice.Value < HomeServicePricing.MinimumFilterPrice)
        {
            ModelState.AddModelError(
                nameof(maxPrice),
                $"Maximum price must be at least PKR {HomeServicePricing.MinimumFilterPrice:N0}.");
        }
        else if (maxPrice.HasValue && maxPrice.Value > 99_999_999.99m)
        {
            ModelState.AddModelError(nameof(maxPrice), "Maximum price cannot exceed PKR 99,999,999.99.");
        }
        if (minPrice.HasValue && maxPrice.HasValue && minPrice.Value > maxPrice.Value)
        {
            ModelState.AddModelError(nameof(minPrice), "Minimum price must not exceed maximum price.");
        }

        city = string.IsNullOrWhiteSpace(city) ? null : city.Trim();
        if (city != null)
        {
            var canonicalCity = HomeEaseCities.All.FirstOrDefault(item =>
                string.Equals(item, city, StringComparison.OrdinalIgnoreCase));
            if (canonicalCity == null)
            {
                ModelState.AddModelError(nameof(city), "Choose one of the available cities.");
            }
            else
            {
                city = canonicalCity;
            }
        }

        var selectedDays = new List<string>();
        foreach (var day in days ?? [])
        {
            var canonicalDay = HomeServiceDays.All.FirstOrDefault(item =>
                string.Equals(item, day, StringComparison.OrdinalIgnoreCase));
            if (canonicalDay == null)
            {
                ModelState.AddModelError(nameof(days), "Choose valid days of the week.");
                continue;
            }
            if (!selectedDays.Contains(canonicalDay, StringComparer.OrdinalIgnoreCase))
            {
                selectedDays.Add(canonicalDay);
            }
        }

        time = string.IsNullOrWhiteSpace(time) ? null : time.Trim();
        TimeOnly? selectedTime = null;
        if (time != null)
        {
            if (TimeOnly.TryParseExact(time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTime))
            {
                selectedTime = parsedTime;
            }
            else
            {
                ModelState.AddModelError(nameof(time), "Choose a valid time.");
            }
        }

        var listings = selectedCategory == null || !ModelState.IsValid
            ? Array.Empty<WorkerServiceListing>()
            : (await _database.GetWorkerServicesAsync(
                    selectedCategory,
                    city: city,
                    minPrice: minPrice,
                    maxPrice: maxPrice))
                .Where(listing => WorkerAvailabilityMatcher.Matches(
                    listing.Availability,
                    selectedDays,
                    selectedTime))
                .ToArray();
        var featuredWorkers = selectedCategory != null || !ModelState.IsValid
            ? Array.Empty<WorkerServiceListing>()
            : (await _database.GetWorkerServicesAsync(city: selectedFeaturedCity))
                .Where(listing => listing.Trust.IsTopRated)
                .GroupBy(listing => listing.WorkerUserId)
                .Select(group => group
                    .OrderByDescending(listing => listing.ReviewCount)
                    .ThenBy(listing => listing.Category, StringComparer.Ordinal)
                    .First())
                .OrderByDescending(listing => listing.Trust.AverageRating)
                .ThenByDescending(listing => listing.Trust.ReviewCount)
                .Take(6)
                .ToArray();

        return View(new HomeIndexViewModel
        {
            Categories = categories.Select(item => item.ServiceName).ToList(),
            FeaturedWorkers = featuredWorkers,
            FeaturedCity = selectedFeaturedCity,
            HasPopularServices = categories.Any(item => item.BookingCount > 0),
            SelectedCategory = selectedCategory,
            City = city,
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            SelectedDays = selectedDays,
            Time = time,
            Listings = listings
        });
    }

    public async Task<IActionResult> WorkerProfile(int id)
    {
        var services = await _database.GetWorkerServicesAsync(workerUserId: id);
        if (services.Count == 0)
        {
            return NotFound();
        }

        var profile = services[0];
        return View(new WorkerProfileViewModel
        {
            WorkerUserId = profile.WorkerUserId,
            WorkerName = profile.WorkerName,
            ExperienceYears = profile.ExperienceYears,
            Bio = profile.Bio,
            City = profile.City,
            ProviderType = profile.ProviderType,
            ShopName = profile.ShopName,
            Availability = profile.Availability,
            ProfilePhotoFileName = profile.ProfilePhotoFileName,
            IsIdentityVerified = profile.IsIdentityVerified,
            IdentityVerifiedAt = profile.IdentityVerifiedAt,
            Services = services,
            Reviews = await _database.GetWorkerReviewsAsync(id),
            Trust = profile.Trust
        });
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
