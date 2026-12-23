using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

internal static class RequestKartDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        using SqlTransaction transaction = connection.BeginTransaction();
        await connection.ExecuteAsync("""
            CREATE TABLE dbo.kart (
                town int, radif int, eshtrak varchar(20), par_no varchar(11), serial int,
                [date] varchar(10), mohlat varchar(10), cod_takh int, pard bigint, takhfif bigint,
                pard_n bigint, pard_g bigint, jam_ha bigint, [type] int, noe_bed int, ser int,
                enshab int, siphon int, cod_enshab int, sabt bit, kol_hasene bigint, total bigint,
                pish_gest bigint, JGEST_FA bigint, pish_fa bigint, drsd_gest int, tedad_gest int,
                ghest bigint, date_bank varchar(10), date_sabt varchar(10), [operator] int,
                tedad_mas int, tedad_tej int, tedad_vahd int, cat_cod int, ICT_CO int, barge int);
            SELECT TOP (0) * INTO dbo.karten75 FROM dbo.kart;
            CREATE TABLE dbo.ghest (town int, par_no varchar(11), no_gest int, sh_pard1 varchar(20));
            CREATE TABLE Db70.dbo.ModifyType (Karten75Id int, RequestBillDetailsId int, Title nvarchar(50));
            CREATE TABLE Db70.dbo.T100 (C0 int, C1 nvarchar(50));
            CREATE TABLE Db70.dbo.T15 (C0 int, C1 nvarchar(50));
            CREATE TABLE Db70.dbo.T41 (C0 int, C1 nvarchar(50));
            CREATE TABLE CustomerWarehouse.dbo.RequestBillDetails (
                TrackNumber varchar(11), ZoneId int, CustomerNumber int, TypeId nvarchar(50),
                ItemId int, ItemTitle nvarchar(50), Amount bigint, BillId varchar(20),
                DomesticCount int, CommercialCount int, OtherCount int, ContractualCapacity int,
                OffAmount bigint, OffTitle nvarchar(50), FinalAmount bigint, RegisterDate varchar(10),
                ZoneTitle nvarchar(50), TypeCode int, UsageId int, UsageTitle nvarchar(50), PayId varchar(20));
            INSERT Db70.dbo.ModifyType VALUES (1, 19, 'Sale'), (3, 21, 'Return'), (5, 23, 'Negative correction');
            INSERT Db70.dbo.T100 VALUES (1,'Water'),(2,'Adjusted refund'),(3,'Return'),(4,'Correction');
            INSERT dbo.ghest VALUES (7,'00000000123',0,'12345'),(7,'00000000123',1,'99999');
            INSERT dbo.kart (town, par_no, radif, [type], noe_bed, pard, takhfif, jam_ha, total, pard_g)
            VALUES (7,'00000000123',0,1,1,100,10,90,25,40),(7,'00000000123',0,1,2,-100,0,-30,25,0),
                   (7,'00000000123',0,3,3,40,5,-20,25,0),(7,'00000000123',0,5,4,50,5,-15,25,0),
                   (8,'00000000123',0,3,1,200,0,200,200,0),(7,'00000000124',42,3,1,300,0,300,300,0);
            """, transaction: transaction);

        TrackingOutputDto tracking = new() { StringTrackNumber = "00000000123", BillId = "45678", ZoneTitle = "Zone" };
        MoshtrakOutputDto request = new() { ZoneId = 7, CustomerNumber = 42, ReadingNumber = "001", ContractualCapacity = 5 };
        KartCommandService service = new(connection, transaction);
        Task Transfer() => service.FinalizeRequestAsync(connection.Database, tracking, request);
        Task<int> Count(string sql) => connection.ExecuteScalarAsync<int>(sql, transaction: transaction);

        transaction.Save("beforeTransfer");
        await Transfer();
        await Transfer();
        Assert.Equal(2, await Count("SELECT COUNT(*) FROM dbo.kart WHERE town = 8 OR par_no = '00000000124'"));
        Assert.Equal(0, await Count("SELECT COUNT(*) FROM dbo.kart WHERE town = 7 AND par_no = '00000000123'"));
        Assert.Equal(4, await Count("SELECT COUNT(*) FROM dbo.karten75 WHERE radif = 42 AND eshtrak = '001'"));
        Assert.Equal(40, await Count("SELECT pard_g FROM dbo.karten75 WHERE noe_bed = 1"));
        Assert.Equal(4, await Count("SELECT COUNT(*) FROM CustomerWarehouse.dbo.RequestBillDetails"));
        Assert.Equal(1, await Count("""
            SELECT COUNT(*) FROM CustomerWarehouse.dbo.RequestBillDetails
            WHERE CustomerNumber = 42 AND TypeCode = 19 AND ItemTitle = 'Water' AND Amount = 100
              AND OffAmount = 10 AND FinalAmount = 90 AND PayId = '12345' AND BillId = '45678'
              AND ContractualCapacity = 5
            """));
        Assert.Equal(1, await Count("""
            SELECT COUNT(*) FROM CustomerWarehouse.dbo.RequestBillDetails
            WHERE CustomerNumber = 42 AND ItemId = 2 AND Amount = -100 AND FinalAmount = -100
            """));
        Assert.Equal(1, await Count("""
            SELECT COUNT(*) FROM CustomerWarehouse.dbo.RequestBillDetails
            WHERE ItemId = 3 AND Amount = 40 AND OffAmount = 0 AND FinalAmount = -40
            """));
        Assert.Equal(1, await Count("""
            SELECT COUNT(*) FROM CustomerWarehouse.dbo.RequestBillDetails
            WHERE ItemId = 4 AND Amount = 50 AND OffAmount = 5 AND FinalAmount = -55
            """));
        Assert.Equal(-105, await Count("SELECT SUM(FinalAmount) FROM CustomerWarehouse.dbo.RequestBillDetails"));
        Assert.Equal(25, await Count("SELECT SUM(jam_ha) FROM dbo.karten75"));
        Assert.Equal(4, await Count("SELECT COUNT(*) FROM dbo.karten75 WHERE total = 25"));
        Assert.Equal(4, await Count("""
            SELECT COUNT(*) FROM dbo.karten75 k
            JOIN CustomerWarehouse.dbo.RequestBillDetails w
                ON w.TrackNumber = k.par_no AND w.ZoneId = k.town AND w.ItemId = k.noe_bed
            WHERE w.FinalAmount = IIF(k.type = 3 OR k.type = 5, -1*k.pard, k.pard) - IIF(k.type = 3, 0, k.takhfif)
                AND w.OffAmount = IIF(k.type = 3, 0, k.takhfif)
            """));
        transaction.Rollback("beforeTransfer");
        await connection.ExecuteAsync("ALTER TABLE CustomerWarehouse.dbo.RequestBillDetails ADD CHECK (Amount < 100)",
            transaction: transaction);
        transaction.Save("beforeFailedTransfer");
        SqlException error = await Assert.ThrowsAsync<SqlException>(Transfer);
        Assert.Equal(547, error.Number);
        transaction.Rollback("beforeFailedTransfer");
        Assert.Equal(6, await Count("SELECT COUNT(*) FROM dbo.kart"));
        Assert.Equal(0, await Count("SELECT COUNT(*) FROM dbo.karten75"));
        Assert.Equal(0, await Count("SELECT COUNT(*) FROM CustomerWarehouse.dbo.RequestBillDetails"));
        transaction.Rollback();
    }
}
