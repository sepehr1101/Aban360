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
                    date_sabt char(10), operator int);
                CREATE TABLE [{database}].dbo.bed_bes (town int, radif int, ghabs char(1), cod_vas int);
                CREATE TABLE [{database}].dbo.Hbedbes (town int, radif int, sh_ghabs1 char(15));
                INSERT [{database}].dbo.members (id, town, radif, bill_id) VALUES (1, 131420, 2, '123');
                INSERT [{database}].dbo.bed_bes VALUES (131420, 2, '0', 0), (131421, 2, '1', 0),
                    (131420, 2, '1', 4), (131420, 2, '1', 7), (131420, 2, '1', 8),
                    (131420, 2, '2', 4), (131420, 2, '2', 7), (131420, 2, '2', 8);
                INSERT [{database}].dbo.Hbedbes VALUES (131420, 2, '  '), (131421, 2, '123');
                """);

            await Update("1404/01/01", "1404/02/01", "1405/01/01");
            Assert.Equal(("1404/01/01", "1405/01/01", "1404/02/01", "1405/01/01"), await Read());

            await Update("", null, "1405/01/02");
            Assert.Equal(("", "", "1404/02/01", "1405/01/01"), await Read());
            await Update("1404/03/01", null, "1405/01/02");
            foreach (string issuedFlag in new[] { "1", "2" })
            {
                await connection.ExecuteAsync($"INSERT [{database}].dbo.bed_bes VALUES (131420, 2, @issuedFlag, 0);", new { issuedFlag });
                await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update("1404/04/01", "", "1405/01/03"));
                await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update("", null, "1405/01/03"));
                Assert.Equal(("1404/03/01", "1405/01/02", "1404/02/01", "1405/01/01"), await Read());
                await connection.ExecuteAsync($"DELETE [{database}].dbo.bed_bes WHERE town=131420 AND radif=2 AND ghabs=@issuedFlag AND cod_vas=0;", new { issuedFlag });
            }

            await connection.ExecuteAsync($"""
                INSERT [{database}].dbo.Hbedbes VALUES (131420, 2, '123');
                """);
            await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Update("", null, "1405/01/03"));
            await Update("1404/03/01", "", "1405/01/03");
            Assert.Equal(("1404/03/01", "1405/01/02", "", ""), await Read());
        }
        finally
        {
            await connection.ExecuteAsync($"DROP DATABASE [{database}];");
        }

        async Task Update(string? water, string? sewage, string today)
        {
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            MembersCommandService members = new(connection, transaction);
            await members.Update(new MeterInstallationUpdateDto(1, 131420, 2, "123", water, sewage)
            {
                ToDayDateJalali = today
            }, database);
            await transaction.CommitAsync();
        }

        Task<(string, string, string, string)> Read() => connection.QuerySingleAsync<(string, string, string, string)>(
            $"SELECT TRIM(inst_ab), TRIM(g_inst_ab), TRIM(inst_fas), TRIM(g_inst_fas) FROM [{database}].dbo.members;");
    }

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
