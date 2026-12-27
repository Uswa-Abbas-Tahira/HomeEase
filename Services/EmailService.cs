using System.Net;
using System.Net.Mail;
using HomeEase.Models;

namespace HomeEase.Services;

public interface IEmailService
{
    Task SendOtpAsync(string recipient, string otp, string purpose);
    Task SendBookingStatusUpdateAsync(BookingStatusEmailDetails details);
}

public class EmailService(IConfiguration configuration) : IEmailService
{
    public async Task SendOtpAsync(string recipient, string otp, string purpose)
    {
        using var client = CreateSmtpClient(out var from);

        using var message = new MailMessage(from, recipient)
        {
            Subject = $"HomeEase - {purpose} OTP",
            Body = $"Your HomeEase OTP is: {otp}\n\nThis code expires in 10 minutes.",
            IsBodyHtml = false
        };

        await client.SendMailAsync(message);
    }

    public async Task SendBookingStatusUpdateAsync(BookingStatusEmailDetails details)
    {
        var (subject, update) = details.Status switch
        {
            "Accepted" => ("Booking accepted", "accepted your booking request"),
            "Rejected" => ("Booking request update", "declined your booking request"),
            "Completed" => ("Booking completed", "marked your booking as completed"),
            _ => throw new ArgumentOutOfRangeException(nameof(details.Status), "Unsupported booking status notification.")
        };
        using var client = CreateSmtpClient(out var from);

        using var message = new MailMessage(from, details.CustomerEmail)
        {
            Subject = $"HomeEase - {subject}",
            Body = $"""
                Hello {details.CustomerName},

                {details.WorkerName} {update} for {details.Category}.
                Preferred date and time: {details.RequestedFor:f}

                Sign in to HomeEase to see the latest booking status.
                """,
            IsBodyHtml = false
        };

        await client.SendMailAsync(message);
    }

    private SmtpClient CreateSmtpClient(out string from)
    {
        var host = configuration["Smtp:Host"];
        var portText = configuration["Smtp:Port"];
        var username = configuration["Smtp:Username"];
        var password = configuration["Smtp:Password"];
        from = configuration["Smtp:From"] ?? username ?? string.Empty;

        if (string.IsNullOrWhiteSpace(host) || !int.TryParse(portText, out var port)
            || port is < 1 or > 65535
            || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)
            || string.IsNullOrWhiteSpace(from))
        {
            throw new InvalidOperationException("SMTP settings are missing. Configure Smtp in appsettings.");
        }

        return new SmtpClient(host, port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(username, password)
        };
    }
}
