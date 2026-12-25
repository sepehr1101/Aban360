using System.Data;
using System.Runtime.ExceptionServices;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Extensions;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.Data.SqlClient;

namespace Aban360.ClaimPool.Application.Features.Request.Services;

public interface ILegacy1522RegistrationService
{
    Task<Legacy1522Result> RegisterLegacy1522Async(int key, Legacy1522Input input, CancellationToken cancellationToken);
}

internal sealed partial class RequestRegistrationService
{
    public async Task<Legacy1522Result> RegisterLegacy1522Async(int key, Legacy1522Input input, CancellationToken cancellationToken)
    {
        string? billId = (key == 2 ? input.NeighbourBillId : input.BillId)?.Trim();
        if (key == 4 && string.IsNullOrWhiteSpace(billId))
            return LegacyResult(400, "شناسه قبض صحیح نمیباشد");
        if (key == 4 && string.IsNullOrWhiteSpace(input.NotificationMobile))
            return LegacyResult(400, "تلفن همراه صحیح نمیباشد");
        if (key is < 2 or > 4)
            throw new ArgumentOutOfRangeException(nameof(key));

        await using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        // The legacy system records the incoming call even when registration is rejected.
        Guid auditId = await InsertLegacyCallAsync(connection, key, input);
        if (string.IsNullOrWhiteSpace(billId))
            return LegacyResult(key == 2 ? 404 : 400, key == 2 ? input.NeighbourBillId ?? "" : "شناسه قبض صحیح نمیباشد");

        ZoneIdAndCustomerNumber? location = await ResolveLegacyMemberAsync(connection, billId);
        if (location is null || location.ZoneId <= 0)
            return LegacyResult(key == 2 ? 404 : 400, key == 2 ? billId : "شناسه قبض صحیح نمیباشد");
        MemberInfoGetDto? member = await _commonMemberQueryService.Get(location);
        if (member is null || !string.Equals(member.BillId?.Trim(), billId, StringComparison.Ordinal))
            return LegacyResult(key == 2 ? 404 : 400, key == 2 ? billId : "شناسه قبض صحیح نمیباشد");

        string dbName = GetDbName(member.ZoneId);
        int assessmentCode = 0;
        string assessmentDate = string.Empty;
        ExceptionDispatchInfo? assessmentError = null;
        // Do not turn an otherwise valid duplicate or already-installed response into a scheduler error.
        try
        {
            if (key == 2 && Legacy1522Policy.SaleServices(input.ServiceId) is not null)
                (assessmentCode, assessmentDate) = await CreateNewBranchGetAssessmentDateTime(member);
            else if (key == 3 && Legacy1522Policy.AfterSaleServices(input.ServiceId) is not null
                && !(input.ServiceId == 1 && Legacy1522Policy.HasSewage(member.SiphonInstallationDateJalali)))
                (assessmentCode, assessmentDate) = await CreateAfterSaleGetAssessmentDateTime(member);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            assessmentError = ExceptionDispatchInfo.Capture(exception);
        }
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        // RequestRegistrationService acquires T0 before writing regional requests. Keep that lock order here too,
        // rather than holding a moshtrak range lock while waiting for the global sequence held by another writer.
        // Merely lock the sequence; rejected calls must not consume a tracking number.
        await connection.QuerySingleAsync<int>("SELECT C1 FROM AbAndFazelab.dbo.T0 WITH (XLOCK, HOLDLOCK) WHERE C0 = 1", transaction: transaction);
        Legacy1522Result result = key == 4
            ? await RegisterLegacyWaterAsync(connection, transaction, input, member, auditId)
            : await RegisterLegacyConnectionAsync(connection, transaction, key, input, member, dbName, auditId, assessmentCode, assessmentDate, assessmentError);
        // The workflow and operation log must succeed together. Never return an error after a committed
        // request merely because the log could not be written. Rejected calls already have their Key2/3/4 audit row.
        if (result.StatusCode == 200 && result.RegisteredTrackNumber is int trackNumber)
        {
            OpLogWithTransactionCommandService opLog = new(_contextAccessor, connection, transaction);
            await opLog.Insert(Legacy1522Policy.RegistrationLog(key, input, trackNumber), new AppUserManual());
        }
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<ZoneIdAndCustomerNumber?> ResolveLegacyMemberAsync(SqlConnection connection, string billId)
    {
        // The IVR can receive calls immediately after a legacy member change, before the nightly Clients ETL.
        // Resolve the encoded radif and region from T52, then verify the exact bill ID against live members.
        if (billId.Length is < 6 or > 13 || billId.Any(character => character is < '0' or > '9') ||
            !int.TryParse(billId[..^5], out int customerNumber) || !int.TryParse(billId.Substring(billId.Length - 5, 3), out int governmentCode))
            return null;

        int[] zones = (await connection.QueryAsync<int>("""
            SELECT DISTINCT C1 FROM Db70.dbo.T52
            WHERE C3 = @GovernmentCode AND @CustomerNumber BETWEEN C9 AND C10
            """, new { GovernmentCode = governmentCode, CustomerNumber = customerNumber })).ToArray();
        if (zones.Length != 1)
            return null;

        bool rural = customerNumber > 95000000 || zones[0] > 140000;
        string dbName = rural ? "Abfar" : GetDbName(zones[0]);
        string townCondition = rural ? "" : "AND town = @ZoneId";
        int[] actualZones = (await connection.QueryAsync<int>($"""
            SELECT town FROM [{dbName}].dbo.members
            WHERE radif = @CustomerNumber AND TRIM(bill_id) = @BillId {townCondition}
            """, new { CustomerNumber = customerNumber, BillId = billId, ZoneId = zones[0] })).ToArray();
        if (actualZones.Length != 1 || !string.Equals(GetDbName(actualZones[0]), dbName, StringComparison.Ordinal))
            return null;
        return new(actualZones[0], customerNumber);
    }

    private static Legacy1522Result LegacyResult(int status, string message) => new(status, message, []);

    private static async Task<Guid> InsertLegacyCallAsync(SqlConnection connection, int key, Legacy1522Input input)
    {
        Guid id = Guid.NewGuid();
        DateTime now = DateTime.Now;
        string date = now.ToShortPersianDateString();
        string sql = key switch
        {
            2 => """
                INSERT INTO AbAndFazelab.dbo.Key2Requests
                    (Id, NeighbourBillId, NationalId, ServiceId2, CallerId, NotificationMobile, RegisterDateTime, RegisterDateJalali, VoiceAddress)
                VALUES (@Id, @NeighbourBillId, @NationalId, @ServiceId, @Caller, @Mobile, @Now, @Date, @Voice)
                """,
            3 => """
                INSERT INTO AbAndFazelab.dbo.Key3Requests
                    (Id, BillId, ServiceId3, CallerId, NotificationMobile, RegisterDateTime, RegisterDateJalali)
                VALUES (@Id, @BillId, @ServiceId, @Caller, @Mobile, @Now, @Date)
                """,
            4 => """
                INSERT INTO AbAndFazelab.dbo.Key4Requests
                    (Id, BillId, ServiceId4, CallerId, NotificationMobile, RegisterDateTime, RegisterDateJalali, VoiceAddress, CounterNumber)
                VALUES (@Id, @BillId, @ServiceId, @Caller, @Mobile, @Now, @Date, @Voice, @CounterNumber)
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        string? billId = key == 3 ? LegacyKey3Value(input.BillId, "000000") : input.BillId;
        string? caller = key == 3 ? LegacyKey3Value(input.CId, "00000000") : input.CId;
        string? mobile = key == 3 ? LegacyKey3Value(input.NotificationMobile, "00000000000") : input.NotificationMobile;
        await connection.ExecuteAsync(sql, new { Id = id, input.NeighbourBillId, input.NationalId, input.ServiceId,
            BillId = billId, Caller = caller, Mobile = mobile, Now = now, Date = date, input.Voice, input.CounterNumber });
        return id;
    }

    private static string LegacyKey3Value(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) || value.Length > 15 ? fallback : value;

    private async Task<Legacy1522Result> RegisterLegacyConnectionAsync(SqlConnection connection, SqlTransaction transaction,
        int key, Legacy1522Input input, MemberInfoGetDto member, string dbName, Guid auditId, int assessmentCode, string assessmentDate,
        ExceptionDispatchInfo? assessmentError)
    {
        bool isSale = key == 2;
        string? mobile = isSale ? input.NotificationMobile : LegacyKey3Value(input.NotificationMobile, "00000000000");
        string? caller = isSale ? input.CId : LegacyKey3Value(input.CId, "00000000");
        // Read and decide under the same transaction that writes the request. The old code checks only the latest open row.
        string condition = isSale ? "TRIM(meli_cod) = @NationalId" : "radif = @CustomerNumber AND town = @ZoneId";
        string query = $"""
            SELECT TOP (1) Id, TrackingNumber AS TrackNumber, par_no AS ParNumber, NeighbourBillID AS NeighbourBillId,
                           name AS FirstName, family AS Surname, s4 AS IsNameChange
            FROM [{dbName}].dbo.moshtrak WITH (UPDLOCK, HOLDLOCK)
            WHERE sabt = 0 AND {condition}
            ORDER BY date_sabt DESC, Id DESC
            """;
        LegacyOpenRequest? open = await connection.QueryFirstOrDefaultAsync<LegacyOpenRequest>(query,
            new { NationalId = input.NationalId?.Trim(), member.CustomerNumber, member.ZoneId }, transaction);
        bool duplicate = isSale
            ? Legacy1522Policy.IsSaleDuplicate(input.RegisterDuplicte, input.ServiceId, open?.NeighbourBillId, input.NeighbourBillId, open?.TrackNumber)
            : open?.TrackNumber is not null;
        if (duplicate && open?.TrackNumber is decimal existing)
        {
            string name = !isSale && open.IsNameChange != 0 ? "" : $"{open.FirstName?.Trim()} {open.Surname?.Trim()}";
            Legacy1522Sms sms = await LegacyDuplicateSmsAsync(connection, transaction, mobile, name, [existing]);
            return new(409, existing.ToString(), [sms]);
        }

        int[]? selectedServices = isSale ? Legacy1522Policy.SaleServices(input.ServiceId) : Legacy1522Policy.AfterSaleServices(input.ServiceId);
        if (selectedServices is null)
            return LegacyResult(400, $"کد خدمت صحیح وارد نشده است. این کد عددی بین 1 تا {(isSale ? 5 : 6)} است.");

        if (!isSale && input.ServiceId == 1 && Legacy1522Policy.HasSewage(member.SiphonInstallationDateJalali))
        {
            string message = $"مشترک گرامی {member.FullName}\nشما دارای انشعاب فاضلاب نصب شده در تاریخ {member.SiphonInstallationDateJalali} میباشید";
            return new(406, member.SiphonInstallationDateJalali, [new(mobile ?? "", message, Guid.NewGuid())]);
        }

        assessmentError?.Throw();
        if (!isSale && open is not null && open.TrackNumber is null)
            await CloseLegacyUntrackedRequestAsync(connection, transaction, open, member, dbName);

        int trackNumber = await AllocateLegacyTrackNumberAsync(connection, transaction);
        string description = isSale ? "ثبت هوشمند کلید2" : "ثبت هوشمند کلید3";
        MoshtrakCreateDto request;
        if (isSale)
        {
            RequestNewBranchInputDto dto = new()
            {
                FirstName = "", Surname = "", FatherName = "", PhoneNumber = "", Address = "", PostalCode = "",
                MobileNumber = mobile ?? "", NationalCode = input.NationalId ?? "", NeighbourBillId = input.NeighbourBillId,
                ZoneId = member.ZoneId, SelectedServices = selectedServices, Description = description, HasSms = true
            };
            // IVR intentionally does not collect applicant name/address. Do not run interactive Rayab form validation.
            request = await CreateNewBranchGetMoshtrackCreateDto(dto, trackNumber, member.ZoneId);
            bool preparationDisabled = await connection.QuerySingleAsync<bool>("SELECT C5 FROM Db70.dbo.T51 WHERE C0 = @ZoneId", new { member.ZoneId }, transaction);
            Legacy1522Policy.ApplySalePreparation(request, preparationDisabled);
        }
        else
        {
            RequestAfterSaleInputDto dto = new()
            {
                BillId = member.BillId, Address = member.Address ?? "", MobileNumber = mobile ?? "", NotificationNumber = mobile ?? "",
                SelectedServices = selectedServices, Description = description, HasSms = true
            };
            request = await CreateAfterSaleGetMoshtrackCreateDto(dto, member, trackNumber);
            request.MobileNumber = mobile ?? "";
            request.PhoneNumber = member.PhoneNumber is { Length: > 8 } ? member.PhoneNumber[..8] : member.PhoneNumber ?? "";
            Legacy1522Policy.ApplyAfterSalePreparation(request, Legacy1522Policy.HasSewage(member.SiphonInstallationDateJalali));
        }
        request.InsertWayTitle = "1522";
        request.BlockId = "          ";
        MoshtrakCommandService moshtrak = new(connection, transaction);
        await moshtrak.Insert(request, dbName);
        if (!isSale)
        {
            // These legacy after-sale fields are deliberately not part of the generic Rayab INSERT.
            // Copy them from the live regional member rather than from the ETL snapshot.
            string update = $"""
                UPDATE r SET ask_ab = m.ask_ab, ask_fas = m.ask_fas, n_faz = m.n_faz,
                    ted_khane = m.ted_khane, sif_5 = m.sif_5, sif_6 = m.sif_6, sif_7 = m.sif_7, sif_8 = m.sif_8,
                    mohlat = @Deadline
                FROM [{dbName}].dbo.moshtrak r
                INNER JOIN [{dbName}].dbo.members m ON r.town = m.town AND r.radif = m.radif
                WHERE r.TrackingNumber = @TrackNumber AND r.town = @ZoneId AND r.radif = @CustomerNumber;
                """;
            int rows = await connection.ExecuteAsync(update, new { TrackNumber = trackNumber, member.ZoneId, member.CustomerNumber,
                Deadline = DateTime.Now.AddDays(7).ToShortPersianDateString() }, transaction);
            if (rows != 1)
                throw new InvalidOperationException("Legacy after-sale member copy did not affect exactly one request.");
        }

        TrackingInsertDto tracking = new()
        {
            TrackNumber = trackNumber, ZoneId = member.ZoneId, BillId = isSale ? null : member.BillId,
            NeighbourBillId = isSale ? input.NeighbourBillId : null, ServiceGroupId = isSale ? 1 : 2,
            StatusId = 0, InsertByUserId = Legacy1522Policy.UserCode, RequestOrigin = Legacy1522Policy.Origin,
            Description = description, NotificationMobile = mobile ?? ""
        };
        await InsertLegacyTrackingAsync(connection, transaction, tracking, caller, canGoNext: true);
        if (isSale)
            await LinkLegacyCallAsync(connection, transaction, 2, auditId, trackNumber);

        List<Legacy1522Sms> notifications = [];
        if (!string.IsNullOrWhiteSpace(assessmentDate))
        {
            TrackingInsertDuplicateDto next = new(trackNumber, 10, description, Legacy1522Policy.UserCode, Legacy1522Policy.Origin, true, false, 1);
            AssessmentInsertDto assessment = isSale
                ? await CreateNewBranchGetAssessmentInsertDto(next, assessmentCode, assessmentDate, member.ZoneId)
                : await CreateAfterSaleGetAssessmentInsertDto(next, tracking, member, assessmentCode, assessmentDate);
            TrackingCommandService trackingCommands = new(connection, transaction);
            await trackingCommands.UpdateIsConsiderdLatest(trackNumber, true);
            await trackingCommands.InsertDuplicate(next);
            ExaminationCommandService examination = new(connection, transaction);
            await examination.Insert(assessment);
            SetAssessmentTimeDataOutputDto info = isSale
                ? await CreateNewBranchGetAssessmentTimeOutputDto(request, member, assessment, next.TrackId)
                : await CreateAfterSaleGetAssessmentTimeOutputDto(request, assessment, next.TrackId);
            string documents = isSale ? "پروانه ساختمان، سند مالکیت یا قولنامه و کد پستی" : input.ServiceId switch
            {
                2 => "شناسنامه، کارت ملی، سند مالکیت یا قولنامه، شناسه قبض آب بها و کد پستی",
                4 => "پروانه ساختمان(در صورت وجود)، شناسه قبض آب بها و کد پستی",
                _ => "شناسه قبض آب بها و کد پستی"
            };
            notifications.Add(new(mobile ?? "", $"متقاضی گرامی {info.FullName} مامور بازدید ملک شما آقای {info.AssessmentName} با شماره موبایل {info.AssessmentMobileNumber} میباشد. لطفا در تاریخ {assessmentDate} با اصل کلیه مدارک اعم از {documents} در محل حضور داشته باشید\nشماره پیگیری:{trackNumber}", next.TrackId));
            string billLabel = isSale ? $"شناسه همسایه:{input.NeighbourBillId}" : $"شناسه مشترک:{member.BillId}";
            string examinerText = $"ارزیاب محترم {info.AssessmentName} ارزیابی جدید شما در تاریخ {assessmentDate} به آدرس {info.Address} به نام {info.FullName} میباشد\n{billLabel}\nتلفن همراه مشترک:{mobile}\nفهرست خدمات:{info.ServiceSelectedList}\nشماره پیگیری:{trackNumber}";
            if (isSale)
                examinerText += $"\nآدرس همسایه: {member.Address}";
            notifications.Add(new(info.AssessmentMobileNumber, examinerText, next.TrackId));
        }
        string text = $"مشترک گرامی درخواست شما با موفقیت ثبت شد\nکد پیگیری: {trackNumber}";
        if (!isSale)
            text += $"\n شناسه قبض: {member.BillId}";
        return new(200, "متن زیر برای کاربر پیامک شد: <br> " + text, notifications, trackNumber, new(mobile ?? "", text, tracking.TrackId));
    }

    private static async Task CloseLegacyUntrackedRequestAsync(SqlConnection connection, SqlTransaction transaction,
        LegacyOpenRequest open, MemberInfoGetDto member, string dbName)
    {
        if (string.IsNullOrWhiteSpace(open.ParNumber))
            throw new InvalidOperationException("The untracked legacy request has no file number; archiving it is unsafe.");
        // Never archive another customer's financial rows, even if an old par_no was reused.
        string sql = $"""
            UPDATE [{dbName}].dbo.moshtrak SET sabt = 1, date_sabt = @Date, sharh = N'به دلیل تماس از کلید 3 سامانه 1522 مختومه شد.'
            WHERE Id = @Id AND town = @ZoneId AND radif = @CustomerNumber AND sabt = 0 AND TrackingNumber IS NULL;
            IF @@ROWCOUNT <> 1 THROW 51000, 'Untracked request changed.', 1;
            INSERT INTO [{dbName}].dbo.T69 SELECT * FROM [{dbName}].dbo.kart
            WHERE par_no = @ParNumber AND town = @ZoneId AND radif = @CustomerNumber;
            DELETE FROM [{dbName}].dbo.kart WHERE par_no = @ParNumber AND town = @ZoneId AND radif = @CustomerNumber;
            """;
        await connection.ExecuteAsync(sql, new { open.Id, ParNumber = open.ParNumber?.Trim(), member.ZoneId, member.CustomerNumber,
            Date = DateTime.Now.ToShortPersianDateString() }, transaction);
    }

    private static async Task<int> AllocateLegacyTrackNumberAsync(SqlConnection connection, SqlTransaction transaction)
    {
        // IVR callers historically receive the modulo-11 check digit, not the normal Rayab random suffix.
        int sequence = await connection.QuerySingleAsync<int>(
            "SELECT C1 FROM AbAndFazelab.dbo.T0 WITH (XLOCK, HOLDLOCK) WHERE C0 = 1", transaction: transaction);
        int rows = await connection.ExecuteAsync("UPDATE AbAndFazelab.dbo.T0 SET C1 = C1 + 1 WHERE C0 = 1", transaction: transaction);
        if (rows != 1)
            throw new InvalidOperationException("Invalid legacy tracking sequence update.");
        return int.Parse(TransactionIdGenerator.AppendCheckDigit(sequence.ToString()));
    }

    private static async Task InsertLegacyTrackingAsync(SqlConnection connection, SqlTransaction transaction,
        TrackingInsertDto tracking, string? caller, bool? canGoNext = null, int? waterService = null,
        string? waterTitle = null, string? waterAddress = null)
    {
        await connection.ExecuteAsync("""
            INSERT INTO AbAndFazelab.dbo.Tracking
              (TrackID, TrackNumber, ZoneID, DateAndTime, DateTimeJalali, BillID, ServiceGroup_FK, Status,
               RequestOrigin, IsConsiderd, InserrtedBy, Description, Caller, NotificationMobile, NeighbourBillId,
               AbBahaServiceId, AbBahaServiceTitle, C17, C18, C19)
            VALUES (@TrackId, @TrackNumber, @ZoneId, @CurrentDateGregorian, @CurrentDateJalali, @BillId, @ServiceGroupId,
               @StatusId, @RequestOrigin, 0, @InsertByUserId, @Description, @Caller, @NotificationMobile, @NeighbourBillId,
               @WaterService, @WaterTitle, @HasVisit, @WaterAddress, @CanGoNext)
            """, new { tracking.TrackId, tracking.TrackNumber, tracking.ZoneId, tracking.CurrentDateGregorian,
                tracking.CurrentDateJalali, tracking.BillId, tracking.ServiceGroupId, tracking.StatusId, tracking.RequestOrigin,
                tracking.InsertByUserId, tracking.Description, Caller = caller, tracking.NotificationMobile, tracking.NeighbourBillId,
                WaterService = waterService, WaterTitle = waterTitle, HasVisit = waterService.HasValue ? (bool?)true : null,
                WaterAddress = waterAddress, CanGoNext = canGoNext }, transaction);
    }

    private static async Task LinkLegacyCallAsync(SqlConnection connection, SqlTransaction transaction, int key, Guid id, int trackNumber)
    {
        string table = key == 2 ? "Key2Requests" : "Key4Requests";
        int rows = await connection.ExecuteAsync($"UPDATE AbAndFazelab.dbo.{table} SET TrackNumber = @TrackNumber WHERE Id = @Id", new { Id = id, TrackNumber = trackNumber }, transaction);
        if (rows != 1)
            throw new InvalidOperationException("The legacy audit row could not be linked to the tracking number.");
    }

    private static async Task<Legacy1522Sms> LegacyDuplicateSmsAsync(SqlConnection connection, SqlTransaction transaction,
        string? mobile, string? name, IReadOnlyList<decimal> tracks)
    {
        decimal track = tracks[0];
        string? examiner = await connection.QueryFirstOrDefaultAsync<string>("""
            SELECT TOP (1) ExaminerMobile FROM AbAndFazelab.dbo.Examination WHERE TrackNumber = @Track
            ORDER BY DayMiladi DESC, Id DESC
            """, new { Track = track }, transaction);
        Guid id = await connection.QueryFirstOrDefaultAsync<Guid>("""
            SELECT TOP (1) TrackID FROM AbAndFazelab.dbo.Tracking WHERE TrackNumber = @Track
            ORDER BY DateAndTime DESC, TrackID DESC
            """, new { Track = track }, transaction);
        string contact = string.IsNullOrWhiteSpace(examiner) ? "لطفاً با سامانه 1522 کلید شماره 9 تماس حاصل فرمایید." : $"لطفا با ارزیاب خود به شماره {examiner} تماس حاصل فرمایید";
        string numberLabel = tracks.Count == 1 ? "شماره پیگیری" : "شماره پیگیری های";
        return new(mobile ?? "", $"مشترک گرامی {name}\nشما دارای درخواست نیمه تمام با {numberLabel} {string.Join("،", tracks)} میباشید. {contact}", id == Guid.Empty ? Guid.NewGuid() : id);
    }

    private static async Task<Legacy1522Result> RegisterLegacyWaterAsync(SqlConnection connection, SqlTransaction transaction,
        Legacy1522Input input, MemberInfoGetDto member, Guid auditId)
    {
        decimal[] previous = (await connection.QueryAsync<decimal>("""
            SELECT TrackNumber FROM AbAndFazelab.dbo.Tracking WITH (UPDLOCK, HOLDLOCK)
            WHERE ServiceGroup_FK = 4 AND Status <> 90000 AND TRIM(BillID) = @BillId AND DateAndTime >= @Since
            ORDER BY DateAndTime, TrackID
            """, new { member.BillId, Since = DateTime.Now.AddDays(-7) }, transaction)).ToArray();
        string mobile = input.NotificationMobile ?? "";
        if (Legacy1522Policy.IsWaterDuplicate(previous.Length))
            return new(409, previous[0].ToString(), [await LegacyDuplicateSmsAsync(connection, transaction, mobile, member.FullName, previous)]);
        int? serviceId = Legacy1522Policy.WaterService(input.ServiceId);
        if (serviceId is null)
            return LegacyResult(400, "کد خدمت صحیح وارد نشده است. این کد عددی بین 1 تا 8 است.");
        LegacyWaterService service = await connection.QuerySingleAsync<LegacyWaterService>("""
            SELECT TOP (1) C3 AS Title, C10 AS ShouldSendSms FROM Db70.dbo.T9 WHERE C2 = @ServiceId AND C1 = 4 ORDER BY C0
            """, new { ServiceId = serviceId }, transaction);
        int trackNumber = await AllocateLegacyTrackNumberAsync(connection, transaction);
        string empty = serviceId == 78 && input.Empty.HasValue ? $"آحاد خالی:{input.Empty.Value}" : "";
        TrackingInsertDto tracking = new()
        {
            TrackNumber = trackNumber, ZoneId = member.ZoneId, BillId = member.BillId, ServiceGroupId = 4,
            StatusId = 800, InsertByUserId = Legacy1522Policy.UserCode, RequestOrigin = Legacy1522Policy.Origin,
            Description = "کلید 4 هوشمند;" + empty, NotificationMobile = mobile
        };
        await InsertLegacyTrackingAsync(connection, transaction, tracking, input.CId, waterService: serviceId,
            waterTitle: service.Title, waterAddress: member.Address?.Trim());
        await LinkLegacyCallAsync(connection, transaction, 4, auditId, trackNumber);
        List<Legacy1522Sms> notifications = [];
        if (input.ServiceId == 1)
            notifications.Add(new(mobile, $"آبفا اصفهان\nمشترک گرامی مانده بدهی قبض آب بهای شما {member.DebtAmount} ریال میباشد جهت کسب اطلاعات بیشتر به آدرس اینترنتی crm.abfaesfahan.ir/{member.BillId.Trim()}sms/kardex مراجعه فرمایید", Guid.NewGuid()));
        if (input.ServiceId == 6)
            notifications.Add(new(mobile, $"آبفا اصفهان\nمشترک گرامی {member.FullName} به شناسه قبض {member.BillId}\nبا عنایت به درخواست جنابعالی در خصوص اشتباه پرداخت قبض خود، لطفاً شناسه قبض و شناسه پرداخت و مبلغ اشتباه واریزی را در اسرع وقت به شماره 09134023654 پیامک فرمایید. لازم بذکر است جهت پیگیری پس از سه روز کاری از طریق همین شماره همراه اقدام فرمایید.", Guid.NewGuid()));

        if (!service.ShouldSendSms)
            return new(200, "سرویس انتخابی شما دارای پیام نمیباشد، پیام کوتاه ارسال نگردید.", notifications, trackNumber);
        string? phone = await connection.QuerySingleAsync<string?>("SELECT C6 FROM Db70.dbo.T51 WHERE C0 = @ZoneId", new { member.ZoneId }, transaction);
        Guid smsId = Guid.NewGuid();
        string smsText = $"مشترک گرامی درخواست شما با موفقیت ثبت گردید\nشماره پیگیری:{trackNumber}\nشناسه قبض:{member.BillId}";
        await connection.ExecuteAsync("""
            INSERT INTO AbAndFazelab.dbo.SmsColleague (Id, TrackingId, SmsId, SmsText, SmsState, InsertDateTime)
            VALUES (NEWID(), @TrackId, @SmsId, @SmsText, NULL, GETDATE())
            """, new { tracking.TrackId, SmsId = smsId, SmsText = smsText }, transaction);
        string text = $"مشترک گرامی درخواست {service.Title} شما با موفقیت ثبت گردید. جهت پیگیری درخواست ثبت شده طی 4 روز کاری آینده همکاران ما با شما تماس خواهند گرفت در غیر این صورت پس از زمان مقرر با شماره {phone} تماس حاصل فرمایید. \n شماره پیگیری:{trackNumber} \nشناسه قبض:{member.BillId}";
        return new(200, "متن زیر برای کاربر پیامک شد: <br> " + text, notifications, trackNumber, new(mobile, text, tracking.TrackId));
    }

    private sealed record LegacyOpenRequest
    {
        public int Id { get; init; }
        public decimal? TrackNumber { get; init; }
        public string? ParNumber { get; init; }
        public string? NeighbourBillId { get; init; }
        public string? FirstName { get; init; }
        public string? Surname { get; init; }
        public int IsNameChange { get; init; }
    }

    private sealed record LegacyWaterService
    {
        public string Title { get; init; } = "";
        public bool ShouldSendSms { get; init; }
    }
}
