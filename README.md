# HomeEase

HomeEase is an ASP.NET Core MVC marketplace for finding and booking local home-service workers. Customers can browse service listings, send dated booking requests, follow responses, record payment details, leave reviews, and contact support. Workers manage their profiles and services and respond to requests. Administrators manage accounts, categories, verification, and support records.

## Technology

- ASP.NET Core MVC on .NET 10
- SQL Server, accessed with `Microsoft.Data.SqlClient`
- Razor views, Bootstrap, and application CSS/JavaScript
- Cookie authentication, role-based authorization, session-backed OTP workflows, and request rate limiting

## Prerequisites

- Windows with the .NET 10 SDK
- SQL Server running locally or reachable from the machine
- SQL Server Management Studio (SSMS) or `sqlcmd` for database setup
- An SMTP account for signup/password-recovery OTP email and booking status emails

The default development connection uses Windows authentication and expects a local SQL Server instance named `localhost`. Adjust it if your instance uses a different name or authentication method.

## Database setup

From the repository root, run the idempotent schema/seed script with `sqlcmd`:

```powershell
sqlcmd -S localhost -E -i .\Database\CreateDatabase.sql
```

Alternatively, open `Database\CreateDatabase.sql` in SSMS, connect to the target SQL Server, and execute the full script. It creates `HomeEaseDB`, the application tables, and the initial service categories.

If `sqlcmd` cannot connect, confirm the SQL Server service is running and update the `-S` server name for your SQL Server instance.

## Configuration

The checked-in `appsettings.json` has a local Windows-authenticated SQL Server connection string. Override it for your environment using .NET user secrets rather than committing credentials:

```powershell
dotnet user-secrets set "ConnectionStrings:HomeEaseDb" "Server=localhost;Database=HomeEaseDB;Trusted_Connection=True;TrustServerCertificate=True"
```

Email-based signup verification and password recovery require valid SMTP settings. Booking status emails use the same configuration. Provide values locally; do not commit SMTP credentials:

```powershell
dotnet user-secrets set "Smtp:Host" "smtp.example.com"
dotnet user-secrets set "Smtp:Port" "587"
dotnet user-secrets set "Smtp:Username" "your-smtp-username"
dotnet user-secrets set "Smtp:Password" "your-smtp-password"
dotnet user-secrets set "Smtp:From" "noreply@example.com"
```

SMTP uses SSL. Without working SMTP configuration, account signup OTP and password recovery cannot complete. Booking status changes are still recorded in the application, but email notifications will not be delivered.

### Create an administrator account

1. Register a normal account through the application and verify its email.
2. Open `Database\PromoteUserToAdmin.sql` and change `@AdminEmail` to the exact email address used for that account.
3. Run the script in SSMS or from the repository root:

   ```powershell
   sqlcmd -S localhost -E -i .\Database\PromoteUserToAdmin.sql
   ```

The public signup form intentionally does not offer the Admin role. Use an authorized database login to run the promotion script.

## Build and run

From the repository root:

```powershell
dotnet restore
dotnet build
dotnet run --launch-profile https
```

Open <https://localhost:7047>. If the development HTTPS certificate is not trusted, run `dotnet dev-certs https --trust` and accept the Windows prompt, or launch the HTTP profile with `dotnet run --launch-profile http` and open <http://localhost:5127>.

## Main workflows

- **Customers:** browse by category and city; filter listings by starting price and worker availability; view worker ratings, reviews, completed-job counts, response times, photos, and verification status; request a service for a future date/time; track or cancel eligible requests; review completed bookings; record payment details; submit complaints and refund requests; report a system issue.
- **Workers:** register as a freelancer or shop, maintain a public profile and service prices, describe availability, upload an optional JPG/PNG/WebP profile photo (maximum 5 MB), and accept, reject, or complete booking requests.
- **Administrators:** manage users, service categories, worker identity-verification status, booking/payment/support records, and their statuses.
- **Trust and safety:** the site explains that payment records are self-reported and HomeEase does not process or transfer payments. A verification badge represents a manual check recorded by an administrator; the application stores verification status, not a copy of an identity document.

The initial service categories are Home Cooking, Cleaning, Laundry, Plumbing, and Electrical Repairs. City filters currently include Karachi, Lahore, Islamabad, Okara, and Narowal.

## Testing

There is no automated test project in this repository. Use a successful `dotnet build` as the compile check, then follow the database, configuration, and manual acceptance-test procedures in [HomeEase_Run_and_Test_Guide.pdf](./HomeEase_Run_and_Test_Guide.pdf). The guide includes customer, worker, administrator, booking, support, and email checks.

## Known scope and operational notes

- Payment methods (Cash, Easypaisa, JazzCash, and Raast) are stored as records only. No payment gateway, escrow, or automatic transfer/refund is integrated.
- Availability filters currently show listings that match the selected day/time; they do not rank nearby time slots as fallback results.
- Signup and password-recovery OTPs require a reachable SMTP server.
- The application does not automatically create the database at startup. Run the SQL setup script first.

## Project files

- `Controllers\` — MVC request handlers
- `Models\` — view models, availability matching, and status rules
- `Data\` — SQL Server access
- `Services\` — email and OTP services
- `Views\` — Razor UI
- `Database\CreateDatabase.sql` — schema and initial category setup
- `Database\PromoteUserToAdmin.sql` — promote an existing account to Admin
- `HomeEase_Project_Report.docx` — project report
- `HomeEase_Project_Presentation.pptx` — presentation slides
- `HomeEase_Run_and_Test_Guide.pdf` — setup and manual testing procedures
