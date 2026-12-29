using Dapper;
using Microsoft.Data.SqlClient;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Aban360.ClaimPool.Application.Features.Land.Services;
using Aban360.ClaimPool.Persistence.Features.Land.Commands.Implementations;
using Xunit;

public sealed class CustomerVillageTests
{
    [Fact]
    public void VillageArchiveChangesVillageAndPreservesMobile()
    {
        string sql = ArchiveSql(true);
        Assert.Contains("bill_id, VillageId, MOJAVZ", sql);
        Assert.Contains("bill_id, @VillageId, MOJAVZ", sql);
        Assert.DoesNotContain("@MobileNumber", sql);
        Assert.Contains("Order By date_roz desc,id desc", sql);
    }

    [Fact]
    public void MobileArchivePreservesPreviousVillage()
    {
        string sql = ArchiveSql(false);
        Assert.Contains("@MobileNumber", sql);
        Assert.Contains("bill_id, m.VillageId, MOJAVZ", sql);
        Assert.DoesNotContain("@VillageId", sql);
    }

    [Fact]
    public void AllPreviousRecordEditsCopyArchivedVillage()
    {
        Type type = typeof(ArchMemCommandService);
        object service = RuntimeHelpers.GetUninitializedObject(type);
        MethodInfo[] methods = type.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(method => method.Name.StartsWith("GetInsert") && method.Name != "GetInsertQuery")
            .ToArray();
        Assert.NotEmpty(methods);
        foreach (MethodInfo method in methods)
        {
            object[] args = method.GetParameters().Select(parameter =>
                parameter.ParameterType == typeof(bool) ? (object)true : "Abfar").ToArray();
            string sql = (string)method.Invoke(service, args)!;
            Assert.Contains("bill_id, VillageId, MOJAVZ", sql);
            Assert.Contains("bill_id, m.VillageId, MOJAVZ", sql);
            Assert.Contains("FROM cte m", sql);
            Assert.DoesNotContain("@VillageId", sql);
        }
    }

    [Theory]
    [InlineData("HouseholdRegisterCommandService")]
    [InlineData("EmptyUnitRegisterCommandService")]
    public void RegistrationCopiesVillageFromMembers(string name)
    {
        string sql = RegistrationSql(name, 131420);
        Assert.Contains("bill_id, VillageId, MOJAVZ", sql);
        Assert.Contains("bill_id, m.VillageId, MOJAVZ", sql);
        Assert.Contains("dbo.members m", sql);
    }

    [Fact]
    public void LookupExposesClientIdAndOnlyRequestedFields()
    {
        CustomerVillageDto client = new() { Id = 123, ZoneId = 141001, VillageId = 17, IsVillage = true };
        JsonElement json = JsonSerializer.SerializeToElement(client, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(123, json.GetProperty("id").GetInt32());
        Assert.Equal(new[] { "firstName", "id", "sureName", "villageId", "villageName", "zoneId", "zoneTitle" },
            json.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
    }

    private static string RegistrationSql(string name, int database)
    {
        Type archive = typeof(ArchMemCommandService);
        Type type = archive.Assembly.GetType($"{archive.Namespace}.{name}", throwOnError: true)!;
        MethodInfo method = type.GetMethod("GetInsertQuery", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (string)method.Invoke(RuntimeHelpers.GetUninitializedObject(type), new object[] { database })!;
    }

    [InstallationDateSqlFact]
    public async Task VillageSourcesAndNullsArePreservedInSqlServer()
    {
        int database = Random.Shared.Next(1000000000, int.MaxValue);
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(InstallationDateSqlFactAttribute.ConnectionVariable))
        {
            InitialCatalog = "master", Pooling = false
        };
        await using SqlConnection connection = new(server.ConnectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync($"CREATE DATABASE [{database}]");
        try
        {
            await connection.ExecuteAsync(InstallationDateUpdateTests.CreateArchiveTable(database.ToString()));
            await connection.ExecuteAsync($"""
                SELECT TOP (0) * INTO [{database}].dbo.members FROM [{database}].dbo.arch_mem;
                INSERT [{database}].dbo.members (town,radif,bill_id,VillageId)
                VALUES (141001,2,'123',777);
                INSERT [{database}].dbo.arch_mem (town,radif,bill_id,date_roz,VillageId,MOBILE)
                VALUES (141001,2,'123','1405/01/01',111,'01'),
                       (141001,2,'123','1405/01/01',222,'02'),
                       (141001,2,'123','1404/01/01',333,'03'),
                       (141002,2,'456','1406/01/01',444,'04');
                """);
            using SqlTransaction transaction = connection.BeginTransaction();
            ArchMemCommandService archive = new(connection, transaction);
            string mobileSql = ArchiveSql(false, database.ToString());
            async Task EditMobile(int? expected)
            {
                int id = await connection.QuerySingleAsync<int>(mobileSql, new
                {
                    zoneId = 141001, customerNumber = 2, MobileNumber = "09", ToDayDateJalali = "1405/02/01"
                }, transaction);
                Assert.Equal((expected, "09"), await Read(id));
            }

            Task<(int?, string)> Read(int id) => connection.QuerySingleAsync<(int?, string)>(
                $"SELECT VillageId, MOBILE FROM [{database}].dbo.arch_mem WHERE id=@id", new { id }, transaction);

            await EditMobile(222);
            int changed = await archive.InsertVillageAsync(database.ToString(), 141001, 2, 555, "1405/02/01");
            Assert.Equal(((int?)555, "09"), await Read(changed));
            await EditMobile(555);
            foreach (string name in new[] { "HouseholdRegisterCommandService", "EmptyUnitRegisterCommandService" })
            {
                foreach (int? village in new int?[] { 777, null })
                {
                    await connection.ExecuteAsync($"UPDATE [{database}].dbo.members SET VillageId=@village",
                        new { village }, transaction);
                    string sql = RegistrationSql(name, database);
                    Assert.Equal(1, await connection.ExecuteAsync(sql, new { billId = "123", date = "1405/02/01" }, transaction));
                    int? actual = await connection.QuerySingleAsync<int?>(
                        $"SELECT TOP 1 VillageId FROM [{database}].dbo.arch_mem ORDER BY id DESC", transaction: transaction);
                    Assert.Equal(village, actual);
                }
                await connection.ExecuteAsync($"UPDATE [{database}].dbo.members SET VillageId=888", transaction: transaction);
                await EditMobile(null);
            }
            transaction.Rollback();
        }
        finally
        {
            await connection.ExecuteAsync($"DROP DATABASE [{database}]");
        }
    }

    private static string ArchiveSql(bool changeVillage, string database = "Abfar")
    {
        Type type = typeof(ArchMemCommandService);
        MethodInfo method = type.GetMethod("GetContactOrVillageQuery", BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (string)method.Invoke(RuntimeHelpers.GetUninitializedObject(type), new object[] { database, changeVillage })!;
    }
}
