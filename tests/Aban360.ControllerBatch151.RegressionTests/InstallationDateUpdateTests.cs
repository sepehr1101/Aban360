using System.Reflection;
using System.Text.Json;
using Aban360.ClaimPool.Application.Features.Land.Validations;
using Aban360.ClaimPool.Domain.Features.Land.Dto.Commands;
using Aban360.ClaimPool.Persistence.Features.Land.Commands.Implementations;
using Aban360.Common.Exceptions;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

public sealed class InstallationDateUpdateTests
{
    [Theory]
    [InlineData("1405/01/01", true)]
    [InlineData("1405/07/31", false)]
    [InlineData("1405/1/01", false)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData(null, true)]
    public void DedicatedUpdateAcceptsJalaliDatesAndExplicitDeletion(string? date, bool isValid)
    {
        MeterInstallationUpdateInputDto input = new()
        {
            Id = 1, ZoneId = 131420, CustomerNumber = 2, BillId = "123",
            MeterInstallationDateJalali = date, SiphonInstallationDateJalali = date
        };
        Assert.Equal(isValid, new MeterInstallationDateUpdateValidator().Validate(input).IsValid);

        MeterInstallationUpdateDto command = new(1, 131420, 2, "123", date, date);
        Assert.Equal(date?.Trim(), command.MeterInstallationDateJalali);
        Assert.Equal(date?.Trim(), command.SiphonInstallationDateJalali);
        Assert.Matches(@"^[0-9]{4}/[0-9]{2}/[0-9]{2}$", command.ToDayDateJalali);
    }

    [Fact]
    public void FullEditIgnoresPostedDatesAndArchivesCurrentMemberDates()
    {
        const string payload = """
            {"id":1,"meterInstallationDateJalali":"1404/01/01","sewageInstallationDateJalali":"1404/02/01",
             "meterRegisterDateJalali":"1404/03/01","sewageRegisterDateJalali":"1404/04/01"}
            """;
        CustomerUpdateInputDto input = JsonSerializer.Deserialize<CustomerUpdateInputDto>(
            payload, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(1, input.Id);
        Assert.DoesNotContain("InstallationDate", JsonSerializer.Serialize(input));
        Assert.DoesNotContain("RegisterDate", JsonSerializer.Serialize(input));
        string memberSql = ReadQuery<MembersCommandService>("GetUpdateCommand", "TestRegion", true);
        string archiveSql = ReadQuery<ArchMemCommandService>("GetInsertByPreviousRecordQuery", "TestRegion", "TestRegion", true);
        foreach (string column in new[] { "inst_ab", "inst_fas", "G_inst_ab", "G_inst_fas" })
        {
            Assert.DoesNotContain(column, memberSql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"currentMember.{column}", archiveSql);
        }
        Assert.Contains("installation.WaterPhysical, @SewageRequestDateJalali, installation.SewagePhysical", archiveSql);
        Assert.Contains("installation.WaterRegistration, installation.SewageRegistration", archiveSql);
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData("1405/01/01", true, true)]
    [InlineData("1405/07/31", false, false)]
    [InlineData("1405/1/01", false, false)]
    [InlineData("", false, true)]
    [InlineData("   ", false, false)]
    public void OnlySewageRequestDateSupportsExplicitDeletion(string? date, bool waterValid, bool sewageValid)
    {
        MeterInstallationUpdateInputDto input = new() { Id = 1, ZoneId = 131420, CustomerNumber = 2, BillId = "123" };
        MeterInstallationDateUpdateValidator validator = new();
        Assert.Equal(waterValid, validator.Validate(input with { MeterRequestDateJalali = date }).IsValid);
        Assert.Equal(sewageValid, validator.Validate(input with { SiphonRequestDateJalali = date }).IsValid);
    }

    [Theory]
    [InlineData("1405/01/01", false)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData(null, true)] // The existing installation date must be checked in SQL.
    [InlineData("1330/01/01", true)]
    public void DeletingSewageRequestCannotKeepAnExplicitInstallationDate(string? installation, bool isValid)
    {
        MeterInstallationUpdateInputDto input = new()
        {
            Id = 1, ZoneId = 131420, CustomerNumber = 2, BillId = "123",
            SiphonRequestDateJalali = "", SiphonInstallationDateJalali = installation
        };
        Assert.Equal(isValid, new MeterInstallationDateUpdateValidator().Validate(input).IsValid);
    }

    [Theory]
    [InlineData("1405/01/01", "1405/01/02", true)]
    [InlineData("1405/01/02", "1405/01/02", true)]
    [InlineData("1405/01/03", "1405/01/02", false)]
    [InlineData("1405/01/03", null, true)]
    [InlineData(null, "1405/01/02", true)]
    [InlineData("1405/01/03", "", true)]
    [InlineData("1405/01/03", "1330/01/01", true)]
    [InlineData("1329/12/01", "1329/11/01", false)]
    public void RequestDateCannotFollowInstallationWhenBothSupplied(string? request, string? installation, bool isValid)
    {
        MeterInstallationUpdateInputDto input = new() { Id = 1, ZoneId = 131420, CustomerNumber = 2, BillId = "123" };
        MeterInstallationDateUpdateValidator validator = new();
        Assert.Equal(isValid, validator.Validate(input with { MeterRequestDateJalali = request, MeterInstallationDateJalali = installation }).IsValid);
        Assert.Equal(isValid, validator.Validate(input with { SiphonRequestDateJalali = request, SiphonInstallationDateJalali = installation }).IsValid);
    }

    [Fact]
    public void OlderPayloadPreservesBothRequestDatesAndSqlUsesCurrentMemberValues()
    {
        MeterInstallationUpdateInputDto input = JsonSerializer.Deserialize<MeterInstallationUpdateInputDto>(
            """{"id":1,"zoneId":131420,"customerNumber":2,"billId":"123","meterInstallationDateJalali":"1405/02/01"}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Null(input.MeterRequestDateJalali);
        Assert.Null(input.SiphonRequestDateJalali);
        Assert.True(new MeterInstallationDateUpdateValidator().Validate(input).IsValid);

        string memberSql = ReadQuery<MembersCommandService>("GetUpdateMeterInstallationDateCommand", "TestRegion");
        Assert.Contains("ask_ab=COALESCE(@MeterRequestDateJalali, ask_ab)", memberSql);
        Assert.Contains("ask_fas=COALESCE(@SiphonRequestDateJalali, ask_fas)", memberSql);
        Assert.Contains("@effectiveWaterRequest varchar(10) = COALESCE(@MeterRequestDateJalali, @waterRequest)", memberSql);
        Assert.Contains("@effectiveSewageRequest varchar(10) = COALESCE(@SiphonRequestDateJalali, @sewageRequest)", memberSql);
        Assert.Contains("WITH (UPDLOCK, HOLDLOCK)", memberSql);
        Assert.Contains("THROW 51032", memberSql);
        Assert.Contains("THROW 51033", memberSql);
        Assert.Contains("AND NULLIF(TRIM(@effectiveSewageRequest), '') IS NULL", memberSql);
        Assert.Contains("THROW 51034", memberSql);
        string archiveSql = ReadQuery<ArchMemCommandService>("GetInsertMeterInstallationDateQuery", "TestRegion");
        Assert.Contains("currentMember.ask_ab AS WaterRequest, currentMember.ask_fas AS SewageRequest", archiveSql);
        Assert.Contains("installation.WaterRequest, installation.WaterPhysical, installation.SewageRequest, installation.SewagePhysical", archiveSql);
        string fullArchiveSql = ReadQuery<ArchMemCommandService>("GetInsertByPreviousRecordQuery", "TestRegion", "TestRegion", true);
        Assert.DoesNotContain("currentMember.ask_ab AS WaterRequest", fullArchiveSql);
        string warehouseSql = ReadQuery<ClientsCommandService>("GetInsertByArchMemCommand", "TestRegion");
        Assert.Matches(@"m\.ask_ab\s+AS\s+\[WaterRequestDate\]", warehouseSql);
        Assert.Matches(@"m\.ask_fas\s+AS\s+\[SewageRequestDate\]", warehouseSql);
    }

    [Fact]
    public void ArchivedBillCheckUsesTheArchivedBillIdentifier()
    {
        string query = ReadQuery<MembersCommandService>("GetUpdateMeterInstallationDateCommand", "TestRegion");
        Assert.Matches(@"(?i)dbo\.bed_bes[^)]*\(HOLDLOCK\)\s+WHERE[^\r\n]*\bghabs\s+IN", query);
        string archiveCheck = query.Split("dbo.Hbedbes", StringSplitOptions.None)[1]
            .Split("BEGIN", StringSplitOptions.None)[0];
        Assert.Contains("NULLIF(TRIM(sh_ghabs1), '') IS NOT NULL", archiveCheck);
        Assert.DoesNotMatch(@"(?i)\bghabs\b", archiveCheck);
    }

    [Fact]
    public void IssuedBillCheckExcludesOnlyTheThreeMeterStates()
    {
        string query = ReadQuery<MembersCommandService>("GetUpdateMeterInstallationDateCommand", "TestRegion");
        Assert.Matches(@"(?i)dbo\.bed_bes[^)]*\(HOLDLOCK\)\s+WHERE[^\r\n]*\bghabs\s+IN\s*\('1',\s*'2'\)\s+AND\s+cod_vas\s+NOT\s+IN\s*\(4,\s*7,\s*8\)", query);
        string archiveCheck = query.Split("dbo.Hbedbes", StringSplitOptions.None)[1]
            .Split("BEGIN", StringSplitOptions.None)[0];
        Assert.DoesNotContain("cod_vas", archiveCheck, StringComparison.OrdinalIgnoreCase);
    }

    [InstallationDateSqlFact]
    public async Task MemberDatesArePairedAndIssuedWaterDatesAreLocked()
    {
        string database = "Aban360InstallationTests_" + Guid.NewGuid().ToString("N");
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(InstallationDateSqlFactAttribute.ConnectionVariable))
        {
            InitialCatalog = "master", Pooling = false
        };
        await using SqlConnection connection = new(server.ConnectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync($"CREATE DATABASE [{database}];");
        try
        {
            await connection.ExecuteAsync($"""
                CREATE TABLE [{database}].dbo.members (
                    id int PRIMARY KEY, town int, radif int, bill_id varchar(15),
                    inst_ab char(10), g_inst_ab char(10), inst_fas char(10), g_inst_fas char(10),
                    ask_ab char(10), ask_fas char(10),
                    date_sabt char(10), operator int);
                CREATE TABLE [{database}].dbo.bed_bes (town int, radif int, ghabs char(1), cod_vas int);
                CREATE TABLE [{database}].dbo.Hbedbes (town int, radif int, sh_ghabs1 char(15));
                {CreateArchiveTable(database)}
                INSERT [{database}].dbo.members (id, town, radif, bill_id) VALUES (1, 131420, 2, '123');
                INSERT [{database}].dbo.arch_mem (town, radif, bill_id, date_roz, ask_ab, ask_fas, VillageId)
                    VALUES (131420, 2, '123', '1403/01/01', '1400/01/01', '1400/02/01', 321);
                INSERT [{database}].dbo.bed_bes VALUES (131420, 2, '0', 0), (131421, 2, '1', 0),
                    (131420, 2, '1', 4), (131420, 2, '1', 7), (131420, 2, '1', 8),
                    (131420, 2, '2', 4), (131420, 2, '2', 7), (131420, 2, '2', 8);
                INSERT [{database}].dbo.Hbedbes VALUES (131420, 2, '  '), (131421, 2, '123');
                """);

            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update("1404/01/01", "1404/02/01", "1405/01/01"));
            await Update("1404/01/01", "1404/02/01", "1405/01/01", null, "1403/12/01");
            Assert.Equal(("1404/01/01", "1405/01/01", "1404/02/01", "1405/01/01"), await Read());

            await Update(null, null, "1405/01/01", "1403/11/01", "1403/12/01");
            Assert.Equal(("1403/11/01", "1403/12/01"), await ReadRequestDates());
            Assert.Equal(await ReadRequestDates(), await ReadArchivedRequestDates());
            await Update(null, null, "1405/01/01", "1404/01/01", null);
            Assert.Equal(("1404/01/01", "1403/12/01"), await ReadRequestDates());
            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update(null, null, "1405/01/01", "1404/01/02", "1404/01/01"));
            Assert.Equal(("1404/01/01", "1403/12/01"), await ReadRequestDates());
            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update("1403/12/29", null, "1405/01/01"));
            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update(null, null, "1405/01/01", null, "1404/02/02"));
            await Update(null, null, "1405/01/01", null, "1404/02/01");
            Assert.Equal(("1404/01/01", "1404/02/01"), await ReadRequestDates());
            Assert.Equal(await ReadRequestDates(), await ReadArchivedRequestDates());
            Assert.Equal(("1404/01/01", "1405/01/01", "1404/02/01", "1405/01/01"), await Read());

            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update(null, null, "1405/01/01", null, ""));
            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update(null, "1404/03/01", "1405/01/01", null, ""));
            Assert.Equal(("1404/01/01", "1404/02/01"), await ReadRequestDates());
            Assert.Equal(("1404/01/01", "1405/01/01", "1404/02/01", "1405/01/01"), await Read());

            await Update("", null, "1405/01/02");
            Assert.Equal(("", "", "1404/02/01", "1405/01/01"), await Read());
            await Update("1404/03/01", null, "1405/01/02");
            foreach (string issuedFlag in new[] { "1", "2" })
            {
                await connection.ExecuteAsync($"INSERT [{database}].dbo.bed_bes VALUES (131420, 2, @issuedFlag, 0);", new { issuedFlag });
                await Update(null, null, "1405/01/03", "1404/02/01", null);
                Assert.Equal(("1404/02/01", "1404/02/01"), await ReadRequestDates());
                await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update("1404/04/01", "", "1405/01/03"));
                await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update("", null, "1405/01/03"));
                Assert.Equal(("1404/03/01", "1405/01/02", "1404/02/01", "1405/01/01"), await Read());
                await connection.ExecuteAsync($"DELETE [{database}].dbo.bed_bes WHERE town=131420 AND radif=2 AND ghabs=@issuedFlag AND cod_vas=0;", new { issuedFlag });
            }

            await connection.ExecuteAsync($"""
                INSERT [{database}].dbo.Hbedbes VALUES (131420, 2, '123');
                """);
            // The archive-only bill guard is currently disabled in production SQL.
            await Update("", null, "1405/01/03");
            Assert.Equal(("", "", "1404/02/01", "1405/01/01"), await Read());
            await Update("1404/03/01", "", "1405/01/03");
            Assert.Equal(("1404/03/01", "1405/01/03", "", ""), await Read());
            Assert.Equal(await ReadRequestDates(), await ReadArchivedRequestDates());

            // Removing installation alone is allowed; removing both dates is also allowed.
            await Update(null, "1404/02/01", "1405/01/04");
            await Update(null, "", "1405/01/04", null, "");
            Assert.Equal(("1404/03/01", "1405/01/03", "", ""), await Read());
            Assert.Equal(("1404/02/01", ""), await ReadRequestDates());
            Assert.Equal(await ReadRequestDates(), await ReadArchivedRequestDates());
            Assert.Equal(("", "", ""), await connection.QuerySingleAsync<(string, string, string)>(
                $"SELECT TOP 1 TRIM(ask_fas), TRIM(inst_fas), TRIM(G_inst_fas) FROM [{database}].dbo.arch_mem ORDER BY date_roz DESC, id DESC;"));
            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update(null, "1404/02/01", "1405/01/04"));
            await Update(null, "1404/02/01", "1405/01/04", null, "1404/01/01");
            Assert.Equal(("1404/02/01", "1404/01/01"), await ReadRequestDates());
        }
        finally
        {
            await connection.ExecuteAsync($"DROP DATABASE [{database}];");
        }

        async Task Update(string? water, string? sewage, string today, string? waterRequest = null, string? sewageRequest = null)
        {
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            MembersCommandService members = new(connection, transaction);
            MeterInstallationUpdateDto update = new(1, 131420, 2, "123", water, sewage)
            {
                ToDayDateJalali = today,
                MeterRequestDateJalali = waterRequest,
                SiphonRequestDateJalali = sewageRequest
            };
            await members.Update(update, database);
            ArchMemCommandService archive = new(connection, transaction);
            int archiveId = await archive.Insert(update, database);
            Assert.Equal(321, await connection.QuerySingleAsync<int>(
                $"SELECT VillageId FROM [{database}].dbo.arch_mem WHERE id = @archiveId",
                new { archiveId }, transaction));
            await transaction.CommitAsync();
        }

        Task<(string, string, string, string)> Read() => connection.QuerySingleAsync<(string, string, string, string)>(
            $"SELECT TRIM(inst_ab), TRIM(g_inst_ab), TRIM(inst_fas), TRIM(g_inst_fas) FROM [{database}].dbo.members;");

        Task<(string, string)> ReadRequestDates() => connection.QuerySingleAsync<(string, string)>(
            $"SELECT TRIM(ask_ab), TRIM(ask_fas) FROM [{database}].dbo.members;");

        Task<(string, string)> ReadArchivedRequestDates() => connection.QuerySingleAsync<(string, string)>(
            $"SELECT TOP 1 TRIM(ask_ab), TRIM(ask_fas) FROM [{database}].dbo.arch_mem ORDER BY date_roz DESC, id DESC;");
    }

    internal static string CreateArchiveTable(string database) => $"""
                CREATE TABLE [{database}].dbo.arch_mem (
                    id int IDENTITY PRIMARY KEY, town int, radif int, bill_id varchar(15), date_roz char(10),
                    ask_ab char(10), ask_fas char(10), inst_ab char(10), inst_fas char(10), G_inst_ab char(10), G_inst_fas char(10),
                    par_no varchar(30), eshtrak varchar(30), name varchar(30), family varchar(30), father_nam varchar(30),
                    enshab varchar(30), cod_enshab varchar(30), tedad_vahd varchar(30), tedad_mas varchar(30),
                    ted_khane varchar(30), tedad_tej varchar(30), date_sabt varchar(30), arse varchar(30), aian varchar(30),
                    aian_mas varchar(30), aian_tej varchar(30), address varchar(30), pelak varchar(30), bed_bes varchar(30),
                    edareh_k varchar(30), hasf varchar(30), n_ab varchar(30), n_faz varchar(30), noe_va varchar(30),
                    master_sif varchar(30), sif_1 varchar(30), sif_2 varchar(30), sif_3 varchar(30), sif_4 varchar(30),
                    sif_mosh_1 varchar(30), fix_mas varchar(30), group1 varchar(30), serial_co varchar(30), operator int,
                    POST_COD varchar(30), PHONE_NO varchar(30), MOBILE varchar(30), MELI_COD varchar(30), oRadif varchar(30),
                    sif_5 varchar(30), sif_6 varchar(30), sif_7 varchar(30), sif_8 varchar(30), MOJAVZ varchar(30), VillageId int NULL, DATEINS datetime NULL,
                    c20 varchar(30), balansing varchar(30), tmp_date_sabt varchar(30), tmp_ask_ab varchar(30),
                    tmp_ask_fas varchar(30), tmp_inst_ab varchar(30), tmp_inst_fas varchar(30), tmp_g_inst_ab varchar(30),
                    tmp_g_inst_fas varchar(30), tmp_date_roz varchar(30), Khali_s varchar(30), Senf varchar(30), date_KHANE varchar(30));
                """;

    private static string ReadQuery<T>(string method, params object[] arguments) =>
        (string)typeof(T).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T)), arguments)!;
}

public sealed class InstallationDateSqlFactAttribute : FactAttribute
{
    internal const string ConnectionVariable = "ABAN360_INSTALLATION_SQL_TEST_CONNECTION";

    public InstallationDateSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to a disposable SQL Server.";
    }
}
