using System.Data;
using System.Data.Common;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Microsoft.Data.SqlClient;
using Xunit;

public sealed class ManualCalculationCommandTests
{
    private const int ZoneId = 131420;
    private const string TrackNumber = "00000012345";
    private const string BillId = "5562853516313";

    [Theory]
    [InlineData(12000L, 3000L, 15000L)]
    [InlineData(12000L, -3000L, 9000L)]
    [InlineData(12000L, -12000L, 0L)]
    [InlineData(12000L, -15000L, -3000L)]
    [InlineData(-3000L, 15000L, 12000L)]
    [InlineData(3_000_000_000L, 1000L, 3_000_001_000L)]
    public async Task SingleInstallmentUpdatesAmountAndPaymentIdTogether(long oldAmount, long delta, long payable)
    {
        using RecordingConnection connection = new(Installments((oldAmount, BillId, 0)));
        using DbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        GhestCommandService service = new(connection, transaction);
        await service.UpdateManualAmountAsync(new(TrackNumber, delta), ZoneId, "isolated");
        Assert.Equal(2, connection.Commands.Count);
        RecordedCommand read = connection.Commands[0];
        Assert.Contains("UPDLOCK, HOLDLOCK", read.Sql);
        Assert.Contains("town = @ZoneId AND par_no = @StringTrackNumber", read.Sql);
        RecordedCommand update = connection.Commands[1];
        Assert.Contains("SET pard = @Payable, sh_pard1 = @PaymentId", update.Sql);
        Assert.Contains("town = @ZoneId AND par_no = @StringTrackNumber AND no_gest = 0", update.Sql);
        Assert.Equal(payable, update.Parameters["Payable"]);
        Assert.Equal(payable < 0 ? "" : TransactionIdGenerator.GeneratePaymentId(payable, BillId, $"{CommonLiterals.BranchPayIdUniqueCode}00"), update.Parameters["PaymentId"]);
        Assert.All(connection.Commands, command =>
        {
            Assert.Same(transaction, command.Transaction);
            Assert.Equal(ZoneId, command.Parameters["ZoneId"]);
            Assert.Equal(TrackNumber, command.Parameters["StringTrackNumber"]);
        });
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    [InlineData(2, 1)]
    public async Task MissingOrSplitInstallmentsAreRejectedWithoutUpdate(int count, int firstQueue)
    {
        DataTable rows = Installments();
        for (int i = 0; i < count; i++) rows.Rows.Add(10000L, BillId, firstQueue + i);
        using RecordingConnection connection = new(rows);
        using DbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        GhestCommandService service = new(connection, transaction);
        if (count == 0)
            await Assert.ThrowsAsync<InvalidBillCommandException>(() => service.UpdateManualAmountAsync(new(TrackNumber, 3000), ZoneId, "isolated"));
        else
            await Assert.ThrowsAsync<InvalidInstallmentException>(() => service.UpdateManualAmountAsync(new(TrackNumber, 3000), ZoneId, "isolated"));
        Assert.Single(connection.Commands);
    }

    [Fact]
    public async Task MissingBillIdAndUnexpectedUpdateCountAreRejected()
    {
        using RecordingConnection invalidBill = new(Installments((10000, " ", 0)));
        using DbTransaction billTransaction = invalidBill.BeginTransaction(IsolationLevel.Serializable);
        await Assert.ThrowsAsync<InvalidBillIdException>(() => new GhestCommandService(invalidBill, billTransaction).UpdateManualAmountAsync(new(TrackNumber, 1000), ZoneId, "isolated"));
        Assert.Single(invalidBill.Commands);

        using RecordingConnection missingUpdate = new(Installments((10000, BillId, 0)), affectedRows: 0);
        using DbTransaction updateTransaction = missingUpdate.BeginTransaction(IsolationLevel.Serializable);
        await Assert.ThrowsAsync<InvalidBillCommandException>(() => new GhestCommandService(missingUpdate, updateTransaction).UpdateManualAmountAsync(new(TrackNumber, 1000), ZoneId, "isolated"));
        Assert.Equal(2, missingUpdate.Commands.Count);
    }

    [Fact]
    public async Task NullInstallmentAmountIsNotTreatedAsZero()
    {
        DataTable rows = Installments();
        rows.Rows.Add(DBNull.Value, BillId, 0);
        using RecordingConnection connection = new(rows);
        using DbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        await Assert.ThrowsAsync<InvalidBillCommandException>(() => new GhestCommandService(connection, transaction)
            .UpdateManualAmountAsync(new(TrackNumber, 1000), ZoneId, "isolated"));
        Assert.Single(connection.Commands);
    }

    [Theory]
    [InlineData(1234L)]
    [InlineData(-1234L)]
    [InlineData(0L)]
    [InlineData(null)]
    public async Task DeletionIsScopedAndUsesAmountFromDeletedRow(long? deletedAmount)
    {
        DataTable rows = new();
        rows.Columns.Add("Amount", typeof(long));
        if (deletedAmount.HasValue) rows.Rows.Add(deletedAmount.Value);
        using RecordingConnection connection = new(rows);
        using DbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        KartCommandService service = new(connection, transaction);
        if (deletedAmount.HasValue)
            Assert.Equal(deletedAmount.Value, await service.RemoveManualItemAsync(25, 10000, ZoneId, TrackNumber, "isolated"));
        else
            await Assert.ThrowsAsync<InvalidTrackingException>(() => service.RemoveManualItemAsync(25, 10000, ZoneId, TrackNumber, "isolated"));
        RecordedCommand command = Assert.Single(connection.Commands);
        Assert.Contains("OUTPUT DELETED.jam_ha", command.Sql);
        Assert.Contains("id = @Id AND Serial = @Serial AND town = @ZoneId AND par_no = @StringTrackNumber", command.Sql);
        Assert.Equal(25, command.Parameters["Id"]);
        Assert.Equal(10000, command.Parameters["Serial"]);
        Assert.Equal(ZoneId, command.Parameters["ZoneId"]);
        Assert.Equal(TrackNumber, command.Parameters["StringTrackNumber"]);
        Assert.Same(transaction, command.Transaction);
    }

    private static DataTable Installments(params (long Amount, string BillId, int Queue)[] rows)
    {
        DataTable table = new();
        table.Columns.Add("Amount", typeof(long));
        table.Columns.Add("BillId", typeof(string));
        table.Columns.Add("Queue", typeof(int));
        foreach ((long amount, string billId, int queue) in rows) table.Rows.Add(amount, billId, queue);
        return table;
    }

    private sealed record RecordedCommand(string Sql, Dictionary<string, object?> Parameters, DbTransaction? Transaction);

    // Isolated ADO.NET boundary: executes actual Dapper mapping, captures SQL/parameters and returns fixture rows.
    private sealed class RecordingConnection(DataTable rows, int affectedRows = 1) : DbConnection
    {
        public readonly List<RecordedCommand> Commands = [];
        public override string ConnectionString { get; set; } = "isolated";
        public override string Database => "isolated";
        public override string DataSource => "isolated";
        public override string ServerVersion => "1";
        public override ConnectionState State => ConnectionState.Open;
        public override void Open() { }
        public override void Close() { }
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new RecordingTransaction(this, isolationLevel);
        protected override DbCommand CreateDbCommand() => new RecordingDbCommand(this, rows, affectedRows);
    }

    private sealed class RecordingTransaction(DbConnection connection, IsolationLevel isolationLevel) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => isolationLevel;
        protected override DbConnection DbConnection => connection;
        public override void Commit() { }
        public override void Rollback() { }
    }

    private sealed class RecordingDbCommand(RecordingConnection connection, DataTable rows, int affectedRows) : DbCommand
    {
        private readonly SqlCommand _parameters = new();
        public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = connection;
        protected override DbTransaction? DbTransaction { get; set; }
        protected override DbParameterCollection DbParameterCollection => _parameters.Parameters;
        protected override DbParameter CreateDbParameter() => new SqlParameter();
        public override void Cancel() { }
        public override void Prepare() { }
        public override object? ExecuteScalar() => throw new NotSupportedException();
        public override int ExecuteNonQuery() { Record(); return affectedRows; }
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) { Record(); return rows.CreateDataReader(); }
        private void Record() => connection.Commands.Add(new(CommandText, DbParameterCollection.Cast<DbParameter>()
            .ToDictionary(parameter => parameter.ParameterName.TrimStart('@'), parameter => parameter.Value), DbTransaction));
        protected override void Dispose(bool disposing) { if (disposing) _parameters.Dispose(); base.Dispose(disposing); }
    }
}
