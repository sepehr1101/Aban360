use Atlas;

SET XACT_ABORT ON;
IF DB_NAME() <> N'Atlas' THROW 51010, N'Atlas required.', 1;

BEGIN TRANSACTION;
UPDATE PaymentPool.Bank
SET _3Char = CASE CentralBankCode WHEN N'61' THEN N'CTY' WHEN N'66' THEN N'DAY' END
WHERE CentralBankCode IN (N'61', N'66')
  AND NULLIF(LTRIM(RTRIM(_3Char)), N'') IS NULL;
COMMIT TRANSACTION;

SELECT CentralBankCode, BankName, _3Char
FROM PaymentPool.Bank
WHERE CentralBankCode IN (N'61', N'66');
