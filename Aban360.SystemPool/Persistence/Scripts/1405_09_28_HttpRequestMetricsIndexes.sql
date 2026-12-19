-- Run after 1405_09_27_HttpRequestMetrics.sql in Aban360.
-- Independent, repeatable upgrade for installations that already have the table.
IF DB_NAME() <> N'Aban360'
    THROW 50001, 'HttpRequestMetrics indexes must be created in Aban360.', 1;

IF OBJECT_ID(N'dbo.HttpRequestMetrics', N'U') IS NULL
    THROW 50002, 'Create dbo.HttpRequestMetrics before adding its indexes.', 1;

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- Narrow covering index for summary and user rankings over a time interval;
-- avoids reading wide route and trace strings from the clustered index.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.HttpRequestMetrics')
               AND name = N'IX_HttpRequestMetrics_TimeStamp_Stats')
    CREATE NONCLUSTERED INDEX IX_HttpRequestMetrics_TimeStamp_Stats
        ON dbo.HttpRequestMetrics (TimeStamp)
        INCLUDE (UserId, StatusCode, ElapsedMilliseconds);

-- Equality on user followed by the time-range seek, with the stats covered.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.HttpRequestMetrics')
               AND name = N'IX_HttpRequestMetrics_UserId_TimeStamp')
    CREATE NONCLUSTERED INDEX IX_HttpRequestMetrics_UserId_TimeStamp
        ON dbo.HttpRequestMetrics (UserId, TimeStamp)
        INCLUDE (StatusCode, ElapsedMilliseconds);

COMMIT TRANSACTION;
