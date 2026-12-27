-- Create the account through the website first, then run this script using an
-- authorized database login. The password is managed through the normal account flow.
-- Public sign-up intentionally does not allow users to choose the Admin role.
USE HomeEaseDB;
GO

DECLARE @AdminEmail NVARCHAR(256) = N'admin@example.com';

IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE Email = @AdminEmail)
BEGIN
    THROW 50001, N'No account exists with the configured admin email.', 1;
END;

UPDATE dbo.Users
SET Role = N'Admin'
WHERE Email = @AdminEmail;
GO
