-- فقط خواندنی. در بانک DefaultConnection اجرا کنید. شناسه قبض را وارد کنید.
DECLARE @BillId nvarchar(32) = N'';
DECLARE @Hours int = 48;
IF NULLIF(TRIM(@BillId), N'') IS NULL THROW 50001, N'شناسه قبض را وارد کنید.', 1;

-- زمان ثبت لاگ به وقت محلی برنامه است. بخش قبل از | ممکن است شماره موبایل داشته باشد.
SELECT TOP (100) o.Id, o.RegisterDateTime,
       CASE WHEN o.Description LIKE N'%با خطا%' THEN N'خطای صدور'
            WHEN o.Description LIKE N'%با موفقیت%' THEN N'صدور موفق' ELSE N'درخواست' END AS Operation,
       CASE WHEN CHARINDEX(N'|',o.Description)>0
            THEN SUBSTRING(o.Description, CHARINDEX(N'|',o.Description)+1, 1000)
            ELSE N'جزئیات پیامک ثبت نشده' END AS SmsInfo
FROM CustomerWarehouse.dbo.OpLog o
WHERE o.RegisterDateTime >= DATEADD(hour,-@Hours,GETDATE())
  AND o.Description LIKE N'%صدور قبض (از طریق سایر درگاه‌ها)%'
  AND CHARINDEX(N'شناسه قبض:' + @BillId + N' ', o.Description)>0
ORDER BY o.RegisterDateTime DESC, o.Id DESC;

-- زمان Hangfire بر اساس UTC است. نبودن ردیف در صورت پاکسازی سوابق، عدم ارسال را اثبات نمی‌کند.
SELECT TOP (100) j.Id JobId, j.CreatedAt CreatedAtUtc, j.StateName,
       CASE WHEN ISJSON(s.Data)=1 THEN JSON_VALUE(s.Data,'$.ExceptionType') END ExceptionType,
       CASE WHEN ISJSON(j.Arguments)=1 THEN JSON_VALUE(j.Arguments,'$[2]') END TrackingId
FROM HangFire.Job j
LEFT JOIN HangFire.State s ON s.Id=j.StateId
WHERE j.CreatedAt >= DATEADD(hour,-@Hours,GETUTCDATE())
  AND j.InvocationData LIKE '%SendNew%'
  AND CHARINDEX(@BillId,j.Arguments)>0
ORDER BY j.Id DESC;
