using System.Data;
using System.Globalization;
using System.Text.Json;
using Aban360.CalculationPool.Domain.Features.ServiceLink;
using Aban360.CalculationPool.Persistence.Features.ServiceLink.Commands.Implementations;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations;

internal sealed class BankReceiptDistributionService(IConfiguration configuration)
    : AbstractBaseConnection(configuration), IBankReceiptDistributionService
{
    private const string ReadAtlasImportSql = """
        SELECT u.Id AS UploaderId, u.InsertRecordCount AS RecordCount, u.Amount, b.CentralBankCode
        FROM [Atlas].[PaymentPool].[BankReceiptImport] i
        INNER JOIN [Atlas].[PaymentPool].[Uploader] u
            ON u.Id = TRY_CONVERT(int, JSON_VALUE(i.Payload, '$.UploaderId'))
            AND u.UserId = i.UserId AND u.BankId = i.BankId
        INNER JOIN [Atlas].[PaymentPool].[Bank] b ON b.Id = u.BankId
        WHERE i.Id = @importId AND i.UserId = @userId AND i.Status = 3 AND i.IsDeleted = 0;
        """;

    private const string ReadAtlasPaymentsSql = """
        SELECT k.LineNumber, c.BillId, c.PaymentId, c.Amount, c.PaymentMethodId AS ChannelType,
               JSON_VALUE(c.InsertLogInfo, '$.PayDate') AS PayDate,
               JSON_VALUE(c.InsertLogInfo, '$.BranchCode') AS BranchCode
        FROM [Atlas].[PaymentPool].[BankReceiptPaymentKey] k
        INNER JOIN [Atlas].[PaymentPool].[Credit] c
            ON c.Hash = k.Hash AND c.UploaderId = @uploaderId AND c.ValidTo IS NULL
        WHERE k.ImportId = @importId;
        """;

    private const string ResolveCustomersSql = """
        SELECT DISTINCT i.LineNumber, c.ZoneId, c.CustomerNumber
        FROM OPENJSON(@rows) WITH (LineNumber int, BillId nvarchar(13)) i
        INNER JOIN [CustomerWarehouse].dbo.Clients c
            ON c.BillId COLLATE DATABASE_DEFAULT IN (i.BillId, RIGHT(REPLICATE('0', 13) + i.BillId, 13))
        WHERE c.ToDayJalali IS NULL
          AND EXISTS (
              SELECT 1 FROM [Db70].dbo.T52 z
              WHERE z.C1 = c.ZoneId AND c.CustomerNumber BETWEEN z.C9 AND z.C10
                AND TRY_CONVERT(int, z.C3) = TRY_CONVERT(int, SUBSTRING(i.BillId, LEN(i.BillId) - 4, 3))
          );
        """;

    public async Task<BankReceiptDistributionDto> DistributeAsync(
        Guid importId, Guid userId, CancellationToken cancellationToken)
    {
        await using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        try
        {
            AtlasImport? import = await connection.QuerySingleOrDefaultAsync<AtlasImport>(
                Command(ReadAtlasImportSql, new { importId, userId }, transaction, cancellationToken));
            if (import == null)
                throw new BaseException("فایل وصول تأییدشده برای توزیع یافت نشد.");

            AtlasPayment[] payments = (await connection.QueryAsync<AtlasPayment>(Command(ReadAtlasPaymentsSql,
                new { importId, uploaderId = import.UploaderId }, transaction, cancellationToken))).ToArray();
            if (payments.Length == 0 || payments.Length != import.RecordCount ||
                payments.Select(payment => payment.LineNumber).Distinct().Count() != payments.Length ||
                payments.Any(payment => payment.Amount <= 0) ||
                payments.Select(payment => (payment.BillId.TrimStart('0'), payment.PaymentId.TrimStart('0')))
                    .Distinct().Count() != payments.Length ||
                payments.Sum(payment => payment.Amount) != import.Amount)
                throw new BaseException("تعداد یا مبلغ پرداخت‌های ثبت‌شده در Atlas با فایل تأییدشده مطابقت ندارد.");
            if (!int.TryParse(import.CentralBankCode, NumberStyles.None, CultureInfo.InvariantCulture, out int centralBankCode))
                throw new BaseException("کد بانک ثبت‌شده در Atlas معتبر نیست.");

            List<BankReceiptDistributionIssue> issues = new();
            List<RoutedPayment> routed = new();
            foreach (AtlasPayment[] batch in payments.Chunk(1000))
            {
                AtlasPayment[] eligible = batch.Where(payment =>
                {
                    string? kind = GetPaymentKind(payment.PaymentId);
                    if (kind != null && TryFormatPaymentDate(payment.PayDate, out _))
                        return true;
                    issues.Add(kind == null
                        ? new(payment.LineNumber, "UnsupportedPaymentType", "نوع شناسه پرداخت برای توزیع در نواحی پشتیبانی نمی‌شود.")
                        : new(payment.LineNumber, "InvalidPaymentDate", "تاریخ پرداخت ثبت‌شده در Atlas معتبر نیست."));
                    return false;
                }).ToArray();
                if (eligible.Length == 0)
                    continue;

                IEnumerable<CustomerLocation> locations = await connection.QueryAsync<CustomerLocation>(
                    Command(ResolveCustomersSql, new { rows = JsonSerializer.Serialize(eligible) }, transaction, cancellationToken));
                ILookup<int, CustomerLocation> byLine = locations.ToLookup(location => location.LineNumber);
                foreach (AtlasPayment payment in eligible)
                {
                    CustomerLocation[] matches = byLine[payment.LineNumber].ToArray();
                    if (matches.Length != 1)
                    {
                        issues.Add(new(payment.LineNumber, "CustomerLocationMismatch", "ناحیه و ردیف مشترک به‌صورت یکتا شناسایی نشد."));
                        continue;
                    }
                    routed.Add(new RoutedPayment(payment, matches[0]));
                }
            }

            string registerDate = DateTime.Now.ToShortPersianDateString();
            List<BankReceiptDistributionZone> zones = new();
            foreach (IGrouping<int, RoutedPayment> zone in routed.GroupBy(payment => payment.ZoneId).OrderBy(group => group.Key))
            {
                string dbName = GetDbName(zone.Key);
                List<RegionalPayment> water = new();
                List<RegionalPayment> serviceLink = new();
                foreach (RoutedPayment[] batch in zone.Chunk(1000))
                {
                    IEnumerable<RegionalMember> members = await connection.QueryAsync<RegionalMember>(
                        Command(RegionalMembersSql(dbName), new { zoneId = zone.Key, rows = JsonSerializer.Serialize(batch) },
                            transaction, cancellationToken));
                    ILookup<int, RegionalMember> byLine = members.ToLookup(member => member.LineNumber);
                    foreach (RoutedPayment payment in batch)
                    {
                        RegionalMember[] matches = byLine[payment.LineNumber].ToArray();
                        if (matches.Length != 1)
                        {
                            issues.Add(new(payment.LineNumber, "RegionalMemberMismatch", "مشترک در جدول members ناحیه به‌صورت یکتا یافت نشد."));
                            continue;
                        }
                        if (matches[0].AlreadyPaid)
                        {
                            issues.Add(new(payment.LineNumber, "RegionalDuplicate", "این شناسه قبض و پرداخت قبلاً در ناحیه ثبت شده است."));
                            continue;
                        }

                        RegionalPayment regional = new(payment, matches[0]);
                        if (GetPaymentKind(payment.PaymentId) == CommonLiterals.WaterPayIdUniqueCode)
                            water.Add(regional);
                        else
                            serviceLink.Add(regional);
                    }
                }

                foreach (RegionalPayment[] batch in water.Chunk(1000))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string rows = JsonSerializer.Serialize(batch);
                    int inserted = await connection.ExecuteAsync(Command(InsertWaterSql(dbName),
                        new { zoneId = zone.Key, bankCode = import.CentralBankCode, registerDate, rows }, transaction, cancellationToken));
                    if (inserted != batch.Length)
                        throw new BaseException("تعداد وصولی‌های آب‌بهای ثبت‌شده در ناحیه صحیح نیست.");
                    int updated = await connection.ExecuteAsync(Command(UpdateWaterDebtSql(dbName),
                        new { zoneId = zone.Key, rows }, transaction, cancellationToken));
                    if (updated != batch.Select(payment => payment.CustomerNumber).Distinct().Count())
                        throw new BaseException("به‌روزرسانی بدهی آب‌بهای مشترکین ناحیه کامل نشد.");
                }

                VosolEnCommandService vosolEn = new(connection, transaction);
                foreach (RegionalPayment payment in serviceLink)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await vosolEn.Insert(CreateServiceLinkPayment(zone.Key, payment, centralBankCode, registerDate), dbName);
                }

                zones.Add(new(zone.Key, water.Count, water.Sum(payment => payment.Amount),
                    serviceLink.Count, serviceLink.Sum(payment => payment.Amount)));
            }

            // The regional distribution is deliberately a dry run. No commit is permitted here.
            await transaction.RollbackAsync(CancellationToken.None);
            return new BankReceiptDistributionDto(importId, import.UploaderId, payments.Length, true, zones, issues);
        }
        catch
        {
            if (transaction.Connection != null)
                await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    internal static string? GetPaymentKind(string? paymentId)
    {
        if (string.IsNullOrEmpty(paymentId) || paymentId.Length is < 6 or > 13 ||
            !paymentId.All(char.IsAsciiDigit))
            return null;
        string kind = paymentId[^5].ToString();
        return kind == CommonLiterals.WaterPayIdUniqueCode || kind == CommonLiterals.BranchPayIdUniqueCode ? kind : null;
    }

    internal static bool TryFormatPaymentDate(string? value, out string formatted)
    {
        formatted = string.Empty;
        if (value?.Length != 8 || !value.All(char.IsAsciiDigit))
            return false;
        try
        {
            PersianCalendar calendar = new();
            calendar.ToDateTime(int.Parse(value[..4]), int.Parse(value.Substring(4, 2)),
                int.Parse(value[6..]), 0, 0, 0, 0);
            formatted = $"{value[..4]}/{value.Substring(4, 2)}/{value[6..]}";
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static CommandDefinition Command(string sql, object parameters, SqlTransaction transaction, CancellationToken token) =>
        new(sql, parameters, transaction, commandTimeout: 120, cancellationToken: token);

    private static string RegionalMembersSql(string dbName) => $"""
        SELECT i.LineNumber, m.cod_enshab AS UsageId, m.enshab AS DiameterId,
               m.tedad_mas AS DomesticUnit, m.tedad_tej AS CommercialUnit, m.tedad_vahd AS OtherUnit,
               CAST(CASE WHEN EXISTS (
                   SELECT 1 FROM [{dbName}].dbo.vosolab v WITH (UPDLOCK, HOLDLOCK)
                   WHERE v.town = @zoneId AND v.radif = i.CustomerNumber
                     AND TRY_CONVERT(bigint, v.sh_ghabs) = TRY_CONVERT(bigint, i.BillId)
                     AND TRY_CONVERT(bigint, v.sh_pard) = TRY_CONVERT(bigint, i.PaymentId)
                   UNION ALL
                   SELECT 1 FROM [{dbName}].dbo.vosolEN v WITH (UPDLOCK, HOLDLOCK)
                   WHERE v.town = @zoneId AND v.radif = i.CustomerNumber
                     AND TRY_CONVERT(bigint, v.sh_ghabs) = TRY_CONVERT(bigint, i.BillId)
                     AND TRY_CONVERT(bigint, v.sh_pard) = TRY_CONVERT(bigint, i.PaymentId)
               ) THEN 1 ELSE 0 END AS bit) AS AlreadyPaid
        FROM OPENJSON(@rows) WITH (LineNumber int, CustomerNumber bigint, BillId nvarchar(13), PaymentId nvarchar(13)) i
        INNER JOIN [{dbName}].dbo.members m WITH (UPDLOCK, HOLDLOCK)
            ON m.town = @zoneId AND m.radif = i.CustomerNumber
            AND TRY_CONVERT(bigint, m.bill_id) = TRY_CONVERT(bigint, i.BillId);
        """;

    private static string InsertWaterSql(string dbName) => $"""
        INSERT INTO [{dbName}].dbo.vosolab
            (town, radif, sh_ghabs, sh_pard, pard, cod_bank, type_pay, pay_date, date_bank, date_bes, date_sabt, cod_enshab)
        SELECT @zoneId, CustomerNumber, BillId, PaymentId, Amount, @bankCode, ChannelCode,
            PayDate, PayDate, @registerDate, PayDate, UsageId
        FROM OPENJSON(@rows) WITH (CustomerNumber bigint, BillId nvarchar(13), PaymentId nvarchar(13),
            Amount bigint, ChannelCode nvarchar(2), PayDate nvarchar(10), UsageId int);
        """;

    private static string UpdateWaterDebtSql(string dbName) => $"""
        WITH totals AS (
            SELECT CustomerNumber, SUM(Amount) AS PaidAmount
            FROM OPENJSON(@rows) WITH (CustomerNumber bigint, Amount bigint)
            GROUP BY CustomerNumber
        )
        UPDATE m SET bed_bes = m.bed_bes - totals.PaidAmount
        FROM [{dbName}].dbo.members m
        INNER JOIN totals ON totals.CustomerNumber = m.radif
        WHERE m.town = @zoneId AND m.bed_bes IS NOT NULL;
        """;

    private static VosoEnInsertDto CreateServiceLinkPayment(int zoneId, RegionalPayment payment, int bankCode, string registerDate) =>
        new()
        {
            Town = zoneId, Radif = payment.CustomerNumber, ParNo = "0",
            PayDate = payment.PayDate, DateBank = payment.PayDate, DateBes = registerDate, DateSabt = payment.PayDate,
            CodBank = payment.BranchCode, Serial = bankCode, Ser = 1, Cod3 = payment.Amount, Pard = payment.Amount,
            Enshab = payment.DiameterId, CodEnshab = payment.UsageId, Operator = 666,
            TypePay = payment.ChannelCode, ShPard = payment.PaymentId, ShGhabs = payment.BillId,
            Type = 2, NoeBed = 2, TedadMas = payment.DomesticUnit, TedadTej = payment.CommercialUnit,
            TedadVahd = payment.OtherUnit, Mohlat = string.Empty, CheckNo = string.Empty, CodReport = string.Empty,
            TmpDateBes = string.Empty, TmpDateSabt = string.Empty, TmpPayDate = string.Empty, TmpDateBank = string.Empty
        };

    private sealed class AtlasImport
    {
        public int UploaderId { get; set; }
        public int RecordCount { get; set; }
        public long Amount { get; set; }
        public string CentralBankCode { get; set; } = string.Empty;
    }

    private sealed class AtlasPayment
    {
        public int LineNumber { get; set; }
        public string BillId { get; set; } = string.Empty;
        public string PaymentId { get; set; } = string.Empty;
        public long Amount { get; set; }
        public short ChannelType { get; set; }
        public string PayDate { get; set; } = string.Empty;
        public string BranchCode { get; set; } = string.Empty;
    }

    private sealed class CustomerLocation
    {
        public int LineNumber { get; set; }
        public int ZoneId { get; set; }
        public long CustomerNumber { get; set; }
    }

    private sealed class RoutedPayment(AtlasPayment payment, CustomerLocation location)
    {
        public int LineNumber => payment.LineNumber;
        public int ZoneId => location.ZoneId;
        public long CustomerNumber => location.CustomerNumber;
        public string BillId => payment.BillId;
        public string PaymentId => payment.PaymentId;
        public long Amount => payment.Amount;
        public string PayDate => payment.PayDate;
        public short ChannelType => payment.ChannelType;
        public string BranchCode => payment.BranchCode;
    }

    private sealed class RegionalMember
    {
        public int LineNumber { get; set; }
        public int UsageId { get; set; }
        public decimal DiameterId { get; set; }
        public int DomesticUnit { get; set; }
        public int CommercialUnit { get; set; }
        public int OtherUnit { get; set; }
        public bool AlreadyPaid { get; set; }
    }

    private sealed class RegionalPayment(RoutedPayment payment, RegionalMember member)
    {
        public long CustomerNumber => payment.CustomerNumber;
        public string BillId => payment.BillId.PadLeft(13, '0');
        public string PaymentId => payment.PaymentId.PadLeft(13, '0');
        public long Amount => payment.Amount;
        public string PayDate => TryFormatPaymentDate(payment.PayDate, out string formatted) ? formatted : throw new InvalidOperationException("Invalid payment date.");
        public string ChannelCode => payment.ChannelType.ToString("D2", CultureInfo.InvariantCulture);
        public string BranchCode => payment.BranchCode;
        public int UsageId => member.UsageId;
        public decimal DiameterId => member.DiameterId;
        public int DomesticUnit => member.DomesticUnit;
        public int CommercialUnit => member.CommercialUnit;
        public int OtherUnit => member.OtherUnit;
    }
}
