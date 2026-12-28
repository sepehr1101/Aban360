-- فقط خواندنی. شناسه قبض را جایگزین کنید و کل فایل را در یک پنجره اجرا کنید.
DECLARE @billId nvarchar(50) = N'5562853516313';
DECLARE @zoneId int, @customerNumber int;
SELECT @zoneId = ZoneId, @customerNumber = CustomerNumber
FROM CustomerWarehouse.dbo.Clients
WHERE BillId = @billId AND ToDayJalali IS NULL;
IF @@ROWCOUNT <> 1
    THROW 50001, N'پرونده جاری یکتا پیدا نشد.', 1;

-- 1. آخرین برگشتی ناحیه
DECLARE @db sysname = CASE WHEN @zoneId > 140000 THEN N'Abfar' ELSE CONVERT(nvarchar(12), @zoneId) END;
DECLARE @sql nvarchar(max) = N'
;WITH Regional AS (
SELECT TOP (1) id, town, radif, date_bed, pri_date, today_date, pri_no, today_no, baha, elat,
       COUNT(*) OVER (PARTITION BY date_bed, pri_date, today_date, pri_no, today_no, baha, elat) AS MatchCount
FROM ' + QUOTENAME(@db) + N'.dbo.REPAIR
WHERE town = @zoneId AND radif = @customerNumber AND [type] IN (''3'',''5'')
ORDER BY date_bed DESC, id DESC
)
SELECT r.id RegionalId, r.town ZoneId, r.radif CustomerNumber,
       (SELECT TOP (1) TRIM(m.bill_id) FROM ' + QUOTENAME(@db) + N'.dbo.members m
        WHERE m.town=r.town AND m.radif=r.radif AND TRIM(m.bill_id)=@billId) BillId,
       r.elat ReturnCauseId, c.Title ReturnCauseTitle, r.date_bed RegisterDay,
       r.pri_date PreviousDay, r.today_date NextDay, r.pri_no PreviousNumber,
       r.today_no NextNumber, -r.baha SumItems, r.MatchCount, r.baha RegionalBaha
FROM Regional r LEFT JOIN Db70.dbo.BillReturnCause c ON c.Id=r.elat;';
EXEC sys.sp_executesql @sql, N'@zoneId int,@customerNumber int,@billId nvarchar(50)',
     @zoneId, @customerNumber, @billId;

-- 2. آخرین برگشتی رایاب
;WITH Warehouse AS (
SELECT TOP (1) Id, ZoneId, CustomerNumber, BillId, RegisterDay, PreviousDay, NextDay, PreviousNumber, NextNumber,
       SumItems, ReturnCauseId, ReturnCauseTitle,
       COUNT(*) OVER (PARTITION BY RegisterDay, PreviousDay, NextDay, PreviousNumber, NextNumber,
                                   SumItems, ReturnCauseId) AS MatchCount
FROM CustomerWarehouse.dbo.Bills
WHERE ZoneId = @zoneId AND CustomerNumber = @customerNumber AND TypeCode = 5
ORDER BY RegisterDay DESC, Id DESC
)
SELECT w.Id WarehouseId, w.ZoneId, w.CustomerNumber, w.BillId, w.ReturnCauseId,
       w.ReturnCauseTitle, w.RegisterDay, w.PreviousDay, w.NextDay, w.PreviousNumber,
       w.NextNumber, w.SumItems, w.MatchCount,
       (SELECT TOP (1) Id FROM CustomerWarehouse.dbo.Bills
        WHERE BillId=@billId AND TypeCode=5 ORDER BY RegisterDay DESC, Id DESC) LatestIdByBillId
FROM Warehouse w;
-- MatchCount در هر دو خروجی باید ۱ باشد. WarehouseId باید با LatestIdByBillId برابر باشد.
-- شناسه‌های داخلی دو بانک مستقل‌اند. SumItems در خروجی اول معادل منفی مبلغ ناحیه است.
