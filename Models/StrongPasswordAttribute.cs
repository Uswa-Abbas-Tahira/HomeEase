using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace HomeEase.Models;

[AttributeUsage(AttributeTargets.Property)]
public sealed class StrongPasswordAttribute : ValidationAttribute
{
    public StrongPasswordAttribute()
    {
        ErrorMessage = "Use at least 12 characters with a letter, a number, and a symbol. Avoid common passwords and personal information.";
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not string password)
        {
            return ValidationResult.Success;
        }

        var personalInfo = validationContext.ObjectInstance as IPasswordPersonalInfo;
        var name = personalInfo?.PasswordPersonalName;
        var email = personalInfo?.PasswordPersonalEmail;

        return PasswordRules.IsValid(password, name, email, out var error)
            ? ValidationResult.Success
            : new ValidationResult(error, [validationContext.MemberName!]);
    }
}

public interface IPasswordPersonalInfo
{
    string PasswordPersonalName { get; }
    string PasswordPersonalEmail { get; }
}

public static class PasswordRules
{
    private static readonly string[] CommonPasswords =
    [
        "password", "passw0rd", "qwerty", "letmein", "welcome", "admin",
        "iloveyou", "monkey", "dragon", "football", "baseball", "master",
        "sunshine", "princess", "login", "secret", "default", "changeme",
        "abc123", "123456", "111111", "000000"
    ];

    private static readonly string[] Sequences =
    [
        "0123456789",
        "abcdefghijklmnopqrstuvwxyz",
        "qwertyuiop",
        "asdfghjkl",
        "zxcvbnm"
    ];

    public static bool IsValid(
        string password,
        string? personalName,
        string? email,
        out string error)
    {
        if (password.Length < 12)
        {
            error = "Password must be at least 12 characters long.";
            return false;
        }

        if (!password.Any(char.IsLetter))
        {
            error = "Password must include at least one letter.";
            return false;
        }

        if (!password.Any(char.IsDigit))
        {
            error = "Password must include at least one number.";
            return false;
        }

        if (!password.Any(character => char.IsPunctuation(character) || char.IsSymbol(character)))
        {
            error = "Password must include at least one symbol, such as !, @, or #.";
            return false;
        }

        var normalizedPassword = Normalize(password);
        if (ContainsCommonPassword(normalizedPassword)
            || ContainsEasySequence(NormalizeAlphanumeric(password)))
        {
            error = "Avoid common passwords and easy-to-guess sequences.";
            return false;
        }

        if (ContainsPersonalInformation(normalizedPassword, personalName, email))
        {
            error = "Do not include your name or email address in your password.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool ContainsCommonPassword(string normalizedPassword) =>
        CommonPasswords.Any(commonPassword =>
            normalizedPassword.Contains(Normalize(commonPassword), StringComparison.Ordinal));

    private static bool ContainsEasySequence(string normalizedPassword)
    {
        foreach (var sequence in Sequences)
        {
            for (var index = 0; index <= sequence.Length - 4; index++)
            {
                var ascending = sequence.Substring(index, 4);
                var descending = new string(ascending.Reverse().ToArray());
                if (normalizedPassword.Contains(ascending, StringComparison.Ordinal)
                    || normalizedPassword.Contains(descending, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ContainsPersonalInformation(
        string normalizedPassword,
        string? personalName,
        string? email)
    {
        var emailName = email?.Split('@', 2)[0];
        return ContainsPersonalToken(normalizedPassword, personalName)
            || ContainsPersonalToken(normalizedPassword, emailName);
    }

    private static bool ContainsPersonalToken(string normalizedPassword, string? personalInformation)
    {
        if (string.IsNullOrWhiteSpace(personalInformation))
        {
            return false;
        }

        return Regex.Split(personalInformation, @"[^\p{L}\p{N}]+")
            .Select(Normalize)
            .Where(token => token.Length >= 4)
            .Any(token => normalizedPassword.Contains(token, StringComparison.Ordinal));
    }

    private static string Normalize(string value)
    {
        var normalized = value.ToLowerInvariant()
            .Replace('0', 'o')
            .Replace('1', 'i')
            .Replace('3', 'e')
            .Replace('4', 'a')
            .Replace('5', 's')
            .Replace('7', 't')
            .Replace('@', 'a')
            .Replace('$', 's')
            .Replace('!', 'i');

        return new string(normalized.Where(char.IsLetterOrDigit).ToArray());
    }

    private static string NormalizeAlphanumeric(string value) =>
        new(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
