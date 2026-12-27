IF DB_ID(N'HomeEaseDB') IS NULL
BEGIN
    CREATE DATABASE HomeEaseDB;
END;
GO

USE HomeEaseDB;
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users
    (
        UserID INT IDENTITY(1,1) NOT NULL,
        Name NVARCHAR(100) NOT NULL,
        Email NVARCHAR(256) NOT NULL,
        PasswordHash NVARCHAR(500) NOT NULL,
        Phone NVARCHAR(30) NOT NULL,
        Role NVARCHAR(20) NOT NULL,
        IsActive BIT NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_Users PRIMARY KEY (UserID),
        CONSTRAINT UQ_Users_Email UNIQUE (Email),
        CONSTRAINT CK_Users_Role CHECK (Role IN ('Customer', 'Worker', 'Admin'))
    );
END;
GO

IF OBJECT_ID(N'dbo.CustomerProfiles', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerProfiles
    (
        UserID INT NOT NULL,
        City NVARCHAR(100) NOT NULL,
        Street NVARCHAR(200) NOT NULL,
        CONSTRAINT PK_CustomerProfiles PRIMARY KEY (UserID),
        CONSTRAINT FK_CustomerProfiles_Users FOREIGN KEY (UserID) REFERENCES dbo.Users(UserID)
    );
END;
GO

IF OBJECT_ID(N'dbo.ServiceCategories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ServiceCategories
    (
        ServiceCategoryID INT IDENTITY(1,1) NOT NULL,
        ServiceName NVARCHAR(50) NOT NULL,
        Description NVARCHAR(300) NOT NULL CONSTRAINT DF_ServiceCategories_Description DEFAULT (N''),
        IsActive BIT NOT NULL CONSTRAINT DF_ServiceCategories_IsActive DEFAULT (1),
        CONSTRAINT PK_ServiceCategories PRIMARY KEY (ServiceCategoryID),
        CONSTRAINT UQ_ServiceCategories_ServiceName UNIQUE (ServiceName)
    );
END;
GO

INSERT INTO dbo.ServiceCategories (ServiceName, Description)
SELECT categories.ServiceName, categories.Description
FROM (VALUES
    (N'Home Cooking', N'Home meal preparation and cooking.'),
    (N'Cleaning', N'House cleaning and tidying services.'),
    (N'Laundry', N'Washing, drying and ironing services.'),
    (N'Plumbing', N'Household plumbing repairs and maintenance.'),
    (N'Electrical Repairs', N'Household electrical repairs and maintenance.')
) AS categories(ServiceName, Description)
WHERE NOT EXISTS
(
    SELECT 1 FROM dbo.ServiceCategories existing
    WHERE existing.ServiceName = categories.ServiceName
);
GO

IF OBJECT_ID(N'dbo.WorkerProfiles', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WorkerProfiles
    (
        UserID INT NOT NULL,
        ExperienceYears INT NOT NULL,
        Bio NVARCHAR(1000) NOT NULL,
        City NVARCHAR(100) NOT NULL,
        Street NVARCHAR(200) NOT NULL,
        ProviderType NVARCHAR(20) NOT NULL,
        ShopName NVARCHAR(150) NULL,
        ProfilePhotoFileName NVARCHAR(100) NULL,
        IsIdentityVerified BIT NOT NULL CONSTRAINT DF_WorkerProfiles_IsIdentityVerified DEFAULT (0),
        IdentityVerifiedAt DATETIME2 NULL,
        IdentityVerifiedByUserID INT NULL,
        CnicProtected NVARCHAR(1000) NULL,
        Availability NVARCHAR(500) NOT NULL CONSTRAINT DF_WorkerProfiles_Availability DEFAULT (N'Contact worker for availability.'),
        CONSTRAINT PK_WorkerProfiles PRIMARY KEY (UserID),
        CONSTRAINT FK_WorkerProfiles_Users FOREIGN KEY (UserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT FK_WorkerProfiles_IdentityVerifiedBy FOREIGN KEY (IdentityVerifiedByUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_WorkerProfiles_ExperienceYears CHECK (ExperienceYears BETWEEN 0 AND 70)
    );
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'Availability') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD Availability NVARCHAR(500) NOT NULL
        CONSTRAINT DF_WorkerProfiles_Availability DEFAULT (N'Contact worker for availability.');
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'CnicProtected') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD CnicProtected NVARCHAR(1000) NULL;
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'City') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD City NVARCHAR(100) NOT NULL CONSTRAINT DF_WorkerProfiles_City DEFAULT (N'');
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'Street') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD Street NVARCHAR(200) NOT NULL CONSTRAINT DF_WorkerProfiles_Street DEFAULT (N'');
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'ProviderType') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD ProviderType NVARCHAR(20) NOT NULL CONSTRAINT DF_WorkerProfiles_ProviderType DEFAULT (N'Freelancer');
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'ShopName') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD ShopName NVARCHAR(150) NULL;
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'ProfilePhotoFileName') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD ProfilePhotoFileName NVARCHAR(100) NULL;
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'IsIdentityVerified') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD IsIdentityVerified BIT NOT NULL
        CONSTRAINT DF_WorkerProfiles_IsIdentityVerified DEFAULT (0);
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'IdentityVerifiedAt') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD IdentityVerifiedAt DATETIME2 NULL;
END;
GO

IF COL_LENGTH(N'dbo.WorkerProfiles', N'IdentityVerifiedByUserID') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD IdentityVerifiedByUserID INT NULL;
END;
GO

IF OBJECT_ID(N'dbo.FK_WorkerProfiles_IdentityVerifiedBy', N'F') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD CONSTRAINT FK_WorkerProfiles_IdentityVerifiedBy
        FOREIGN KEY (IdentityVerifiedByUserID) REFERENCES dbo.Users(UserID);
END;
GO

IF OBJECT_ID(N'dbo.CK_WorkerProfiles_IdentityVerification', N'C') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD CONSTRAINT CK_WorkerProfiles_IdentityVerification
        CHECK (
            (IsIdentityVerified = 0 AND IdentityVerifiedAt IS NULL AND IdentityVerifiedByUserID IS NULL)
            OR (IsIdentityVerified = 1 AND IdentityVerifiedAt IS NOT NULL AND IdentityVerifiedByUserID IS NOT NULL)
        );
END;
GO

IF OBJECT_ID(N'dbo.CK_WorkerProfiles_ProviderType', N'C') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD CONSTRAINT CK_WorkerProfiles_ProviderType CHECK (ProviderType IN (N'Shop', N'Freelancer'));
END;
GO

IF OBJECT_ID(N'dbo.CK_WorkerProfiles_ShopName', N'C') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerProfiles
    ADD CONSTRAINT CK_WorkerProfiles_ShopName
        CHECK (ProviderType <> N'Shop' OR NULLIF(LTRIM(RTRIM(ShopName)), N'') IS NOT NULL);
END;
GO

IF OBJECT_ID(N'dbo.WorkerServices', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.WorkerServices
    (
        WorkerServiceID INT IDENTITY(1,1) NOT NULL,
        WorkerUserID INT NOT NULL,
        Category NVARCHAR(50) NOT NULL,
        StartingCharge DECIMAL(10,2) NOT NULL,
        ChargeUnit NVARCHAR(10) NOT NULL,
        IsActive BIT NOT NULL CONSTRAINT DF_WorkerServices_IsActive DEFAULT (1),
        CONSTRAINT PK_WorkerServices PRIMARY KEY (WorkerServiceID),
        CONSTRAINT FK_WorkerServices_WorkerProfiles FOREIGN KEY (WorkerUserID) REFERENCES dbo.WorkerProfiles(UserID),
        CONSTRAINT UQ_WorkerServices_Worker_Category UNIQUE (WorkerUserID, Category),
        CONSTRAINT CK_WorkerServices_StartingCharge CHECK (StartingCharge > 0),
        CONSTRAINT CK_WorkerServices_ChargeUnit CHECK (ChargeUnit IN (N'hour', N'job'))
    );
END;
GO

IF COL_LENGTH(N'dbo.WorkerServices', N'IsActive') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerServices
    ADD IsActive BIT NOT NULL CONSTRAINT DF_WorkerServices_IsActive DEFAULT (1);
END;
GO

IF OBJECT_ID(N'dbo.CK_WorkerServices_Category', N'C') IS NOT NULL
BEGIN
    ALTER TABLE dbo.WorkerServices DROP CONSTRAINT CK_WorkerServices_Category;
END;
GO

IF OBJECT_ID(N'dbo.FK_WorkerServices_ServiceCategories', N'F') IS NULL
BEGIN
    ALTER TABLE dbo.WorkerServices
    ADD CONSTRAINT FK_WorkerServices_ServiceCategories
        FOREIGN KEY (Category) REFERENCES dbo.ServiceCategories(ServiceName);
END;
GO

IF OBJECT_ID(N'dbo.BookingRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BookingRequests
    (
        BookingRequestID INT IDENTITY(1,1) NOT NULL,
        CustomerUserID INT NOT NULL,
        WorkerServiceID INT NOT NULL,
        RequestedFor DATETIME2 NOT NULL,
        Address NVARCHAR(250) NOT NULL,
        Notes NVARCHAR(1000) NULL,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_BookingRequests_Status DEFAULT (N'Pending'),
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_BookingRequests_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_BookingRequests PRIMARY KEY (BookingRequestID),
        CONSTRAINT FK_BookingRequests_Customers FOREIGN KEY (CustomerUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT FK_BookingRequests_WorkerServices FOREIGN KEY (WorkerServiceID) REFERENCES dbo.WorkerServices(WorkerServiceID)
    );
END;
GO

IF OBJECT_ID(N'dbo.CK_BookingRequests_Status', N'C') IS NULL
BEGIN
    ALTER TABLE dbo.BookingRequests
    ADD CONSTRAINT CK_BookingRequests_Status
        CHECK (Status IN (N'Pending', N'Accepted', N'Rejected', N'Completed', N'Cancelled'));
END;
GO

IF COL_LENGTH(N'dbo.BookingRequests', N'WorkerRespondedAt') IS NULL
BEGIN
    ALTER TABLE dbo.BookingRequests
    ADD WorkerRespondedAt DATETIME2 NULL;
END;
GO

IF OBJECT_ID(N'dbo.BookingReviews', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BookingReviews
    (
        BookingRequestID INT NOT NULL,
        Rating TINYINT NOT NULL,
        ReviewText NVARCHAR(1000) NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_BookingReviews_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_BookingReviews PRIMARY KEY (BookingRequestID),
        CONSTRAINT FK_BookingReviews_BookingRequests FOREIGN KEY (BookingRequestID)
            REFERENCES dbo.BookingRequests(BookingRequestID),
        CONSTRAINT CK_BookingReviews_Rating CHECK (Rating BETWEEN 1 AND 5)
    );
END;
GO

IF OBJECT_ID(N'dbo.BookingNotifications', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.BookingNotifications
    (
        NotificationID INT IDENTITY(1,1) NOT NULL,
        BookingRequestID INT NOT NULL,
        CustomerUserID INT NOT NULL,
        Status NVARCHAR(20) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_BookingNotifications_CreatedAt DEFAULT (SYSUTCDATETIME()),
        ReadAt DATETIME2 NULL,
        CONSTRAINT PK_BookingNotifications PRIMARY KEY (NotificationID),
        CONSTRAINT FK_BookingNotifications_BookingRequests FOREIGN KEY (BookingRequestID)
            REFERENCES dbo.BookingRequests(BookingRequestID),
        CONSTRAINT FK_BookingNotifications_Customers FOREIGN KEY (CustomerUserID)
            REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_BookingNotifications_Status CHECK (Status IN (N'Accepted', N'Rejected', N'Completed'))
    );
END;
GO

IF NOT EXISTS
(
    SELECT 1 FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.BookingNotifications')
      AND name = N'IX_BookingNotifications_Customer_Created'
)
BEGIN
    CREATE INDEX IX_BookingNotifications_Customer_Created
        ON dbo.BookingNotifications(CustomerUserID, CreatedAt DESC);
END;
GO

IF OBJECT_ID(N'dbo.Payments', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Payments
    (
        PaymentID INT IDENTITY(1,1) NOT NULL,
        BookingRequestID INT NOT NULL,
        Amount DECIMAL(10,2) NOT NULL,
        PaymentMethod NVARCHAR(20) NOT NULL,
        PaymentStatus NVARCHAR(20) NOT NULL CONSTRAINT DF_Payments_PaymentStatus DEFAULT (N'Recorded'),
        TransferReference NVARCHAR(100) NULL,
        PaymentDate DATETIME2 NOT NULL CONSTRAINT DF_Payments_PaymentDate DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_Payments PRIMARY KEY (PaymentID),
        CONSTRAINT UQ_Payments_BookingRequest UNIQUE (BookingRequestID),
        CONSTRAINT FK_Payments_BookingRequests FOREIGN KEY (BookingRequestID) REFERENCES dbo.BookingRequests(BookingRequestID),
        CONSTRAINT CK_Payments_Amount CHECK (Amount >= 0),
        CONSTRAINT CK_Payments_Method CHECK (PaymentMethod IN (N'Cash', N'Easypaisa', N'JazzCash', N'Raast')),
        CONSTRAINT CK_Payments_Status CHECK (PaymentStatus IN (N'Recorded', N'Confirmed', N'Rejected', N'Refunded'))
    );
END;
GO

IF OBJECT_ID(N'dbo.Complaints', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Complaints
    (
        ComplaintID INT IDENTITY(1,1) NOT NULL,
        CustomerUserID INT NOT NULL,
        BookingRequestID INT NULL,
        Description NVARCHAR(1500) NOT NULL,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_Complaints_Status DEFAULT (N'Open'),
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_Complaints_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_Complaints PRIMARY KEY (ComplaintID),
        CONSTRAINT FK_Complaints_Customers FOREIGN KEY (CustomerUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT FK_Complaints_BookingRequests FOREIGN KEY (BookingRequestID) REFERENCES dbo.BookingRequests(BookingRequestID),
        CONSTRAINT CK_Complaints_Status CHECK (Status IN (N'Open', N'In Review', N'Resolved', N'Rejected'))
    );
END;
GO

IF OBJECT_ID(N'dbo.RefundRequests', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.RefundRequests
    (
        RefundRequestID INT IDENTITY(1,1) NOT NULL,
        PaymentID INT NOT NULL,
        CustomerUserID INT NOT NULL,
        Reason NVARCHAR(1000) NOT NULL,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_RefundRequests_Status DEFAULT (N'Open'),
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_RefundRequests_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_RefundRequests PRIMARY KEY (RefundRequestID),
        CONSTRAINT FK_RefundRequests_Payments FOREIGN KEY (PaymentID) REFERENCES dbo.Payments(PaymentID),
        CONSTRAINT FK_RefundRequests_Customers FOREIGN KEY (CustomerUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_RefundRequests_Status CHECK (Status IN (N'Open', N'In Review', N'Approved', N'Rejected', N'Refunded'))
    );
END;
GO

IF OBJECT_ID(N'dbo.SystemIssues', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SystemIssues
    (
        IssueID INT IDENTITY(1,1) NOT NULL,
        ReportedByUserID INT NOT NULL,
        Description NVARCHAR(1500) NOT NULL,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_SystemIssues_Status DEFAULT (N'Open'),
        ReportDate DATETIME2 NOT NULL CONSTRAINT DF_SystemIssues_ReportDate DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_SystemIssues PRIMARY KEY (IssueID),
        CONSTRAINT FK_SystemIssues_Users FOREIGN KEY (ReportedByUserID) REFERENCES dbo.Users(UserID),
        CONSTRAINT CK_SystemIssues_Status CHECK (Status IN (N'Open', N'In Review', N'Resolved', N'Rejected'))
    );
END;
GO

IF COL_LENGTH(N'dbo.CustomerProfiles', N'City') IS NULL
   OR COL_LENGTH(N'dbo.CustomerProfiles', N'Street') IS NULL
   OR COL_LENGTH(N'dbo.WorkerProfiles', N'City') IS NULL
   OR COL_LENGTH(N'dbo.WorkerProfiles', N'Street') IS NULL
   OR COL_LENGTH(N'dbo.WorkerProfiles', N'ProviderType') IS NULL
   OR COL_LENGTH(N'dbo.WorkerProfiles', N'ShopName') IS NULL
   OR COL_LENGTH(N'dbo.WorkerProfiles', N'Availability') IS NULL
   OR COL_LENGTH(N'dbo.WorkerProfiles', N'CnicProtected') IS NULL
   OR OBJECT_ID(N'dbo.ServiceCategories', N'U') IS NULL
   OR OBJECT_ID(N'dbo.Payments', N'U') IS NULL
   OR OBJECT_ID(N'dbo.Complaints', N'U') IS NULL
   OR OBJECT_ID(N'dbo.RefundRequests', N'U') IS NULL
   OR OBJECT_ID(N'dbo.SystemIssues', N'U') IS NULL
BEGIN
    THROW 50000, N'HomeEase marketplace or support schema is incomplete.', 1;
END;
GO

PRINT N'HomeEase marketplace and support schema verified.';
GO
