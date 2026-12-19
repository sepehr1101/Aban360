-- Run in Aban360, before deploying the API. No change to dbo.Logs.
IF DB_NAME() <> N'Aban360'
    THROW 50001, 'HttpRequestMetrics must be created in Aban360.', 1;

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.HttpRequestMetrics', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.HttpRequestMetrics
    (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_HttpRequestMetrics PRIMARY KEY NONCLUSTERED,
        TimeStamp datetime2(3) NOT NULL,
        UserId uniqueidentifier NULL,
        RequestMethod nvarchar(64) NOT NULL,
        RouteTemplate nvarchar(2048) NOT NULL,
        StatusCode smallint NOT NULL,
        ElapsedMilliseconds float NOT NULL,
        TraceId nvarchar(256) NOT NULL,
        CorrelationId uniqueidentifier NOT NULL,
        CONSTRAINT CK_HttpRequestMetrics_StatusCode CHECK (StatusCode BETWEEN 100 AND 599),
        CONSTRAINT CK_HttpRequestMetrics_Elapsed CHECK (ElapsedMilliseconds >= 0)
    );
    CREATE UNIQUE CLUSTERED INDEX IX_HttpRequestMetrics_TimeStamp_Id
        ON dbo.HttpRequestMetrics (TimeStamp, Id);
END;

COMMIT TRANSACTION;
