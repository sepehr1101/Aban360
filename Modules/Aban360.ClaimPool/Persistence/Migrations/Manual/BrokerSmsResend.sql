-- Run on Aban360 (DefaultConnection) before enabling the endpoint.
IF OBJECT_ID(N'dbo.BrokerSmsResend', N'U') IS NULL
CREATE TABLE dbo.BrokerSmsResend
(
    ReferralDate char(10) NOT NULL,
    TrackNumber int NOT NULL,
    TrackId uniqueidentifier NOT NULL UNIQUE,
    UserId uniqueidentifier NOT NULL,
    CreatedAtUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
    Outcome varchar(32) NOT NULL,
    PRIMARY KEY (ReferralDate, TrackNumber)
);
