USE Atlas;

SET XACT_ABORT ON;
IF DB_NAME() <> N'Atlas' THROW 51010, N'Atlas required.', 1;

BEGIN TRANSACTION;
UPDATE PaymentPool.Bank
SET _3Char = N'QMB'
WHERE CentralBankCode = N'60'
  AND NULLIF(LTRIM(RTRIM(_3Char)), N'') IS NULL;
COMMIT TRANSACTION;

SELECT CentralBankCode, BankName, _3Char
FROM PaymentPool.Bank
WHERE CentralBankCode = N'60';
