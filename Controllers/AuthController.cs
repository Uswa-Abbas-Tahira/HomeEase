using System.Globalization;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging;
using HomeEase.Data;
using HomeEase.Models;
using HomeEase.Services;

namespace HomeEase.Controllers;

public class AuthController : Controller
{
    private readonly DatabaseHelper _database;
    private readonly IOtpService _otpService;
    private readonly IEmailService _emailService;
    private readonly ILogger<AuthController> _logger;
    private readonly IDataProtector _pendingSignupCnicProtector;

    private const string PendingSignupSessionKey = "PendingSignup";
    private const string SignupOtpHashKey = "SignupOtpHash";
    private const string SignupOtpExpiryKey = "SignupOtpExpiry";
    private const string ResetUserIdKey = "ResetUserId";
    private const string ResetOtpHashKey = "ResetOtpHash";
    private const string ResetOtpExpiryKey = "ResetOtpExpiry";
    private const string ResetOtpVerifiedKey = "ResetOtpVerified";
    private const int MaximumOtpAttempts = 5;
    private const int OtpResendCooldownSeconds = 60;

    public AuthController(
        DatabaseHelper database,
        IOtpService otpService,
        IEmailService emailService,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<AuthController> logger)
    {
        _database = database;
        _otpService = otpService;
        _emailService = emailService;
        _logger = logger;
        _pendingSignupCnicProtector = dataProtectionProvider.CreateProtector("HomeEase.PendingWorkerCnic.v1");
    }

    [HttpGet]
    public async Task<IActionResult> Register()
    {
        await PopulateRegistrationCategoriesAsync();
        return View(new RegisterViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-register")]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        await ValidateWorkerRegistrationAsync(model);
        if (!ModelState.IsValid)
        {
            await PopulateRegistrationCategoriesAsync();
            return View(model);
        }

        if (await _database.EmailExistsAsync(model.Email))
        {
            ModelState.AddModelError(nameof(model.Email), "This email is already registered.");
            await PopulateRegistrationCategoriesAsync();
            return View(model);
        }

        var passwordHash = HashPassword(model.Password);
        var pendingSignup = new PendingSignup(
            model.Name,
            model.Email.Trim().ToLowerInvariant(),
            model.Phone,
            model.City,
            model.Street,
            model.Role,
            passwordHash,
            model.ExperienceYears,
            model.Availability,
            model.Bio,
            model.Categories.ToArray(),
            model.StartingCharge,
            model.ChargeUnit,
            model.ProviderType,
            model.ShopName,
            model.Role == "Worker" && model.Cnic != null
                ? _pendingSignupCnicProtector.Protect(model.Cnic)
                : null);
        try
        {
            if (!await TrySendOtpAsync(model.Email, "Signup", SignupOtpHashKey, SignupOtpExpiryKey))
            {
                ModelState.AddModelError(nameof(model.Email), "Please wait before requesting another verification code.");
                await PopulateRegistrationCategoriesAsync();
                return View(model);
            }
        }
        catch (SmtpException exception)
        {
            _logger.LogError(exception, "Could not send signup OTP.");
            ModelState.AddModelError(string.Empty, "We could not send a verification email right now. Please try again later.");
            await PopulateRegistrationCategoriesAsync();
            return View(model);
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError(exception, "Signup OTP email service is not configured.");
            ModelState.AddModelError(string.Empty, "Email verification is temporarily unavailable. Please try again later.");
            await PopulateRegistrationCategoriesAsync();
            return View(model);
        }
        catch (FormatException exception)
        {
            _logger.LogError(exception, "Signup OTP email configuration contains an invalid address or setting.");
            ModelState.AddModelError(string.Empty, "Email verification is temporarily unavailable. Please try again later.");
            await PopulateRegistrationCategoriesAsync();
            return View(model);
        }

        HttpContext.Session.SetString(PendingSignupSessionKey, JsonSerializer.Serialize(pendingSignup));

        TempData["Message"] = "A 6-digit OTP has been sent to your email.";
        return RedirectToAction(nameof(VerifySignupOtp));
    }

    [HttpGet]
    public IActionResult VerifySignupOtp()
    {
        if (string.IsNullOrEmpty(HttpContext.Session.GetString(PendingSignupSessionKey)))
        {
            return RedirectToAction(nameof(Register));
        }

        return View(new VerifyOtpViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-otp")]
    public async Task<IActionResult> VerifySignupOtp(VerifyOtpViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (!ValidateOtp(model.Otp, SignupOtpHashKey, SignupOtpExpiryKey, out var attemptsExceeded))
        {
            if (attemptsExceeded)
            {
                ClearSignupSession();
                ModelState.AddModelError(nameof(model.Otp), "Too many incorrect codes. Please register again.");
            }
            else
            {
                ModelState.AddModelError(nameof(model.Otp), "OTP is invalid or has expired.");
            }
            return View(model);
        }

        PendingSignup? pending;
        try
        {
            var pendingSignupJson = HttpContext.Session.GetString(PendingSignupSessionKey);
            pending = pendingSignupJson == null ? null : JsonSerializer.Deserialize<PendingSignup>(pendingSignupJson);
        }
        catch (JsonException)
        {
            pending = null;
        }

        if (pending == null)
        {
            ModelState.AddModelError(string.Empty, "Signup session expired. Please register again.");
            return View(model);
        }

        string? pendingCnic;
        try
        {
            pendingCnic = pending.ProtectedCnic == null
                ? null
                : _pendingSignupCnicProtector.Unprotect(pending.ProtectedCnic);
        }
        catch (CryptographicException exception)
        {
            _logger.LogError(exception, "Could not decrypt the pending worker CNIC during signup.");
            ClearSignupSession();
            ModelState.AddModelError(string.Empty, "Signup session expired. Please register again.");
            return View(model);
        }

        if (await _database.EmailExistsAsync(pending.Email))
        {
            ModelState.AddModelError(string.Empty, "This email is already registered.");
            return View(model);
        }

        if (pending.Role is not ("Worker" or "Customer")
            || string.IsNullOrWhiteSpace(pending.City)
            || string.IsNullOrWhiteSpace(pending.Street))
        {
            ModelState.AddModelError(string.Empty, "Signup details are invalid. Please register again.");
            return View(model);
        }

        try
        {
            if (pending.Role == "Worker")
            {
                if (pending.ExperienceYears == null || pending.StartingCharge == null
                    || string.IsNullOrWhiteSpace(pending.Bio)
                    || string.IsNullOrWhiteSpace(pending.Availability)
                    || !WorkerAvailabilityMatcher.ValidateDescription(pending.Availability, out _)
                    || !IsValidWorkerCnic(pendingCnic)
                    || pending.Categories is not { Length: > 0 }
                    || pending.ChargeUnit is not ("hour" or "job")
                    || pending.ProviderType is not ("Shop" or "Freelancer")
                    || (pending.ProviderType == "Shop" && string.IsNullOrWhiteSpace(pending.ShopName)))
                {
                    ModelState.AddModelError(string.Empty, "Worker profile details are invalid. Please register again.");
                    return View(model);
                }

                foreach (var category in pending.Categories)
                {
                    if (!await _database.IsActiveServiceCategoryAsync(category))
                    {
                        ModelState.AddModelError(string.Empty, "A selected service category is no longer available. Please register again.");
                        return View(model);
                    }
                }

                await _database.CreateWorkerAsync(
                    pending.Name,
                    pending.Email,
                    pending.PasswordHash,
                    pending.Phone,
                    pendingCnic!,
                    pending.City,
                    pending.Street,
                    pending.ProviderType,
                    pending.ProviderType == "Shop" ? pending.ShopName : null,
                    pending.ExperienceYears.Value,
                    pending.Availability,
                    pending.Bio,
                    pending.Categories,
                    pending.StartingCharge.Value,
                    pending.ChargeUnit);
            }
            else
            {
                await _database.CreateCustomerAsync(
                    pending.Name,
                    pending.Email,
                    pending.PasswordHash,
                    pending.Phone,
                    pending.City,
                    pending.Street);
            }
        }
        catch (SqlException exception) when (exception.Number is 2601 or 2627)
        {
            _logger.LogInformation(exception, "Signup creation hit a unique database constraint.");
            ClearSignupSession();
            ModelState.AddModelError(
                string.Empty,
                "An account with these details already exists. Please log in or start registration again.");
            return View(model);
        }

        ClearSignupSession();

        TempData["Message"] = "Account created successfully. Please log in.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-login")]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _database.GetLoginUserAsync(model.Email);
        if (user == null || !VerifyPassword(model.Password, user.Value.PasswordHash))
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, user.Value.Name),
            new(ClaimTypes.Email, model.Email.Trim().ToLowerInvariant()),
            new(ClaimTypes.Role, user.Value.Role)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return user.Value.Role switch
        {
            "Admin" => RedirectToAction("Index", "Admin"),
            "Worker" => RedirectToAction("Dashboard", "Worker"),
            _ => RedirectToAction("Index", "Home")
        };
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult ForgotPassword()
    {
        return View(new ForgotPasswordViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-email")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var userId = await _database.FindUserIdByEmailAsync(model.Email);
        if (userId == null)
        {
            ClearResetSession();
            HttpContext.Session.SetInt32(ResetUserIdKey, -1);
        }
        else
        {
            var existingUserId = HttpContext.Session.GetInt32(ResetUserIdKey);
            if (GetOtpResendWaitSeconds(ResetOtpHashKey) == 0)
            {
                try
                {
                    if (await TrySendOtpAsync(model.Email, "Password Reset", ResetOtpHashKey, ResetOtpExpiryKey))
                    {
                        HttpContext.Session.SetInt32(ResetUserIdKey, userId.Value);
                        HttpContext.Session.Remove(ResetOtpVerifiedKey);
                    }
                    else
                    {
                        ClearResetSession();
                        HttpContext.Session.SetInt32(ResetUserIdKey, -1);
                    }
                }
                catch (SmtpException exception)
                {
                    _logger.LogError(exception, "Could not send password reset OTP.");
                    ClearResetSession();
                    HttpContext.Session.SetInt32(ResetUserIdKey, -1);
                }
                catch (InvalidOperationException exception)
                {
                    _logger.LogError(exception, "Password reset OTP email service is not configured.");
                    ClearResetSession();
                    HttpContext.Session.SetInt32(ResetUserIdKey, -1);
                }
                catch (FormatException exception)
                {
                    _logger.LogError(exception, "Password reset OTP email configuration contains an invalid address or setting.");
                    ClearResetSession();
                    HttpContext.Session.SetInt32(ResetUserIdKey, -1);
                }
            }
            else if (existingUserId != userId.Value)
            {
                ClearResetOtpState();
                HttpContext.Session.SetInt32(ResetUserIdKey, -1);
            }
        }

        TempData["Message"] = "If an account matches that email, check your inbox for a password-reset code.";
        return RedirectToAction(nameof(VerifyResetOtp));
    }

    [HttpGet]
    public IActionResult VerifyResetOtp()
    {
        if (HttpContext.Session.GetInt32(ResetUserIdKey) == null)
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        return View(new VerifyOtpViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-otp")]
    public IActionResult VerifyResetOtp(VerifyOtpViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (!ValidateOtp(model.Otp, ResetOtpHashKey, ResetOtpExpiryKey, out var attemptsExceeded))
        {
            if (attemptsExceeded)
            {
                ClearResetSession();
                ModelState.AddModelError(nameof(model.Otp), "Too many incorrect codes. Please request a new reset code.");
            }
            else
            {
                ModelState.AddModelError(nameof(model.Otp), "OTP is invalid or has expired.");
            }
            return View(model);
        }

        HttpContext.Session.SetString(ResetOtpVerifiedKey, "true");
        ClearOtpCode(ResetOtpHashKey, ResetOtpExpiryKey);
        return RedirectToAction(nameof(ResetPassword));
    }

    [HttpGet]
    public IActionResult ResetPassword()
    {
        if (!IsResetOtpVerified())
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        return View(new ResetPasswordViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth-otp")]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        var userId = HttpContext.Session.GetInt32(ResetUserIdKey);
        if (!IsResetOtpVerified() || userId is null or <= 0)
        {
            return RedirectToAction(nameof(ForgotPassword));
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var passwordIdentity = await _database.GetUserPasswordIdentityAsync(userId.Value);
        if (passwordIdentity == null)
        {
            ClearResetSession();
            TempData["Error"] = "The account could not be found. Please request a new password reset.";
            return RedirectToAction(nameof(ForgotPassword));
        }

        if (!PasswordRules.IsValid(
                model.Password,
                passwordIdentity.Value.Name,
                passwordIdentity.Value.Email,
                out var passwordError))
        {
            ModelState.AddModelError(nameof(model.Password), passwordError);
            return View(model);
        }

        await _database.UpdatePasswordAsync(userId.Value, HashPassword(model.Password));
        ClearResetSession();

        TempData["Message"] = "Password reset successfully.";
        return RedirectToAction(nameof(Login));
    }

    private static bool IsValidWorkerCnic(string? cnic) =>
        cnic is { Length: 13 } && cnic.All(char.IsAsciiDigit);

    private async Task<bool> TrySendOtpAsync(string email, string purpose, string hashKey, string expiryKey)
    {
        if (GetOtpResendWaitSeconds(hashKey) > 0)
        {
            return false;
        }

        var otp = _otpService.Generate();
        await _emailService.SendOtpAsync(email, otp, purpose);
        var now = DateTimeOffset.UtcNow;
        HttpContext.Session.SetString(hashKey, _otpService.Hash(otp));
        HttpContext.Session.SetString(
            expiryKey,
            now.AddMinutes(10).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        HttpContext.Session.SetInt32(GetOtpAttemptsKey(hashKey), 0);
        HttpContext.Session.SetString(
            GetOtpSentAtKey(hashKey),
            now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        return true;
    }

    private bool ValidateOtp(
        string suppliedOtp,
        string hashKey,
        string expiryKey,
        out bool attemptsExceeded)
    {
        attemptsExceeded = false;
        var attemptsKey = GetOtpAttemptsKey(hashKey);
        var attempts = HttpContext.Session.GetInt32(attemptsKey) ?? 0;
        if (attempts >= MaximumOtpAttempts)
        {
            ClearOtpCode(hashKey, expiryKey);
            attemptsExceeded = true;
            return false;
        }

        var otpHash = HttpContext.Session.GetString(hashKey);
        var expiryText = HttpContext.Session.GetString(expiryKey);

        if (string.IsNullOrEmpty(otpHash) || !long.TryParse(expiryText, out var expiry)
            || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expiry)
        {
            ClearOtpCode(hashKey, expiryKey);
            return false;
        }

        var suppliedHash = _otpService.Hash(suppliedOtp);
        if (_otpService.FixedTimeEquals(otpHash, suppliedHash))
        {
            return true;
        }

        attempts++;
        HttpContext.Session.SetInt32(attemptsKey, attempts);
        if (attempts >= MaximumOtpAttempts)
        {
            ClearOtpCode(hashKey, expiryKey);
            attemptsExceeded = true;
        }

        return false;
    }

    private void ClearSignupSession()
    {
        HttpContext.Session.Remove(PendingSignupSessionKey);
        ClearOtpCode(SignupOtpHashKey, SignupOtpExpiryKey);
        HttpContext.Session.Remove(GetOtpSentAtKey(SignupOtpHashKey));
    }

    private bool IsResetOtpVerified() =>
        HttpContext.Session.GetInt32(ResetUserIdKey) is > 0
        && HttpContext.Session.GetString(ResetOtpVerifiedKey) == "true";

    private int GetOtpResendWaitSeconds(string hashKey)
    {
        var sentAtText = HttpContext.Session.GetString(GetOtpSentAtKey(hashKey));
        if (!long.TryParse(sentAtText, NumberStyles.None, CultureInfo.InvariantCulture, out var sentAt))
        {
            return 0;
        }

        var remaining = sentAt + OtpResendCooldownSeconds - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return remaining > 0 ? (int)remaining : 0;
    }

    private static string GetOtpAttemptsKey(string hashKey) => $"{hashKey}:attempts";

    private static string GetOtpSentAtKey(string hashKey) => $"{hashKey}:sentAt";

    private void ClearOtpCode(string hashKey, string expiryKey)
    {
        HttpContext.Session.Remove(hashKey);
        HttpContext.Session.Remove(expiryKey);
        HttpContext.Session.Remove(GetOtpAttemptsKey(hashKey));
    }

    private void ClearResetOtpState()
    {
        ClearOtpCode(ResetOtpHashKey, ResetOtpExpiryKey);
        HttpContext.Session.Remove(ResetOtpVerifiedKey);
    }

    private void ClearResetSession()
    {
        HttpContext.Session.Remove(ResetUserIdKey);
        ClearResetOtpState();
        HttpContext.Session.Remove(GetOtpSentAtKey(ResetOtpHashKey));
    }

    private async Task ValidateWorkerRegistrationAsync(RegisterViewModel model)
    {
        if (model.Role != "Worker")
        {
            return;
        }

        var activeCategories = (await _database.GetServiceCategoriesAsync(activeOnly: true))
            .Select(category => category.ServiceName)
            .ToList();
        if (model.ProviderType is not ("Shop" or "Freelancer"))
        {
            ModelState.AddModelError(nameof(model.ProviderType), "Choose shop or freelancer.");
        }

        if (model.ProviderType == "Shop" && string.IsNullOrWhiteSpace(model.ShopName))
        {
            ModelState.AddModelError(nameof(model.ShopName), "Enter your shop or business name.");
        }

        if (model.ProviderType != "Shop")
        {
            model.ShopName = null;
        }

        model.Categories = model.Categories
            .Where(category => activeCategories.Contains(category, StringComparer.OrdinalIgnoreCase))
            .Select(category => activeCategories.First(
                canonical => string.Equals(canonical, category, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (model.Categories.Count == 0)
        {
            ModelState.AddModelError(nameof(model.Categories), "Choose at least one service category.");
        }

        if (string.IsNullOrWhiteSpace(model.Bio))
        {
            ModelState.AddModelError(nameof(model.Bio), "Tell customers a little about your work.");
        }

        if (!WorkerAvailabilityMatcher.ValidateDescription(model.Availability, out var availabilityError))
        {
            ModelState.AddModelError(nameof(model.Availability), availabilityError);
        }

        if (model.ExperienceYears == null)
        {
            ModelState.AddModelError(nameof(model.ExperienceYears), "Enter your years of experience.");
        }

        if (model.StartingCharge == null)
        {
            ModelState.AddModelError(nameof(model.StartingCharge), "Enter your starting charge.");
        }

        if (model.ChargeUnit is not ("hour" or "job"))
        {
            ModelState.AddModelError(nameof(model.ChargeUnit), "Choose whether your charge is per hour or per job.");
        }
    }

    private async Task PopulateRegistrationCategoriesAsync()
    {
        ViewData["ServiceCategories"] = (await _database.GetServiceCategoriesAsync(activeOnly: true))
            .Select(category => category.ServiceName)
            .ToList();
    }

    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"V1${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    private static bool VerifyPassword(string password, string storedHash)
    {
        var parts = storedHash.Split('$');
        if (parts.Length != 3 || parts[0] != "V1")
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[1]);
            var expectedHash = Convert.FromBase64String(parts[2]);
            var actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, expectedHash.Length);
            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
