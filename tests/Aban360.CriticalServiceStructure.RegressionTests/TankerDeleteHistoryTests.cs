using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

public sealed class TankerDeleteHistoryTests
{
    private const string Commands = "Aban360.OldCalcPool.Persistence/Features/Processing/Commands/Implementations/";
    private const string Handler = "Aban360.CalculationPool.Application/Features/Sale/Handlers/Commands/Implementations/TankerDeleteHandler.cs";

    [Fact]
    public void ArchivesExactlyTheRowSelectedForDeletionUsingBillHistoryColumns()
    {
        string method = ReadMethodSource(Commands + "BedBesCommandService.cs", "GetDeleteQueryForTanker");
        string sql = NormalizeWhitespace(Regex.Replace(method, @"--[^\r\n]*", ""));
        string billHistory = ReadMethod(Commands + "HBedBesCommanddService.cs", "GetInsertCommand");
        const string historyColumns = @"INSERT INTO .*?\.dbo\.Hbedbes\s*\(([^)]+)\)";
        Match tankerColumns = Regex.Match(sql, historyColumns, RegexOptions.IgnoreCase);
        Match billColumns = Regex.Match(billHistory, historyColumns, RegexOptions.IgnoreCase);
        Assert.True(tankerColumns.Success && billColumns.Success);
        Assert.Equal(Normalize(billColumns.Groups[1].Value), Normalize(tankerColumns.Groups[1].Value));

        Assert.Contains("SELECT @id = MIN(id) FROM [{dbName}].dbo.bed_bes WITH (UPDLOCK, HOLDLOCK) WHERE radif = @CustomerNumber AND town = @ZoneId AND barge = @Barge AND date_bed = @registerDateJalali AND date_bed >= '1405/08/01' AND date_bed > @dateCheckJalali AND cod_enshab = 19 HAVING COUNT(*) = 1;", sql);
        Assert.Contains("sh_ghabs1, sh_pard1, @deletionDateJalali, @deletionOperator FROM [{dbName}].dbo.bed_bes WHERE id = @id AND town = @ZoneId;", sql);
        Assert.Contains("IF @@ROWCOUNT <> 1 BEGIN SELECT -1; RETURN; END; DELETE FROM [{dbName}].dbo.bed_bes WHERE id = @id AND town = @ZoneId AND date_bed > @dateCheckJalali;", sql);
    }

    [Fact]
    public void MissingRowAndFailedArchiveCannotReportSuccess()
    {
        string sql = ReadMethod(Commands + "BedBesCommandService.cs", "GetDeleteQueryForTanker");
        string command = ReadMethod(Commands + "BedBesCommandService.cs", "DeleteForTanker");
        Assert.Contains("IF @id IS NULL BEGIN SELECT 0; RETURN; END; INSERT INTO", sql);
        Assert.Contains("SELECT @@ROWCOUNT;", sql);
        Assert.Contains("input.ZoneId, input.CustomerNumber, input.Barge, registerDateJalali, dateCheckJalali, deletionDateJalali, deletionOperator }, _transaction)", command);
        Assert.Contains("if (rowsAffected == -1) { throw new InvalidBillCommandException", command);
        Assert.Contains("if (rowsAffected != 1) { throw new ReadingException", command);
    }

    [Fact]
    public void TankerDeletePassesItsTransactionAndCommitsOnlyAfterAllCommands()
    {
        string handler = ReadMethod(Handler, "ExecSql");
        string entryPoint = ReadMethod(Handler, "Handle");
        Assert.Contains("string dateCheckJalali = await _variabService.GetDateCheck(inputDto.ZoneId);", entryPoint);
        Assert.Contains("await ExecSql(tankerDeleteDto, dateCheckJalali, appUser, opLogText);", entryPoint);
        Assert.Contains("BedBesCommandService bedBesCommandService = new(connection, transaction);", handler);
        Assert.Contains("await tankerCommandService.Delete(tankerDeleteDto, dbName); await billCommandService.DeleteForTanker(tankerDeleteDto, dbName, tankerDeleteDto.RegisterDateJalali); await bedBesCommandService.DeleteForTanker( tankerDeleteDto, dbName, tankerDeleteDto.RegisterDateJalali, dateCheckJalali, tankerDeleteDto.CurrentDateJalali, _operator); await opLogCommandService.Insert(opLogText, appUser); transaction.Commit();", handler);
    }

    private static string ReadMethod(string path, string name) =>
        NormalizeWhitespace(ReadMethodSource(path, name));

    private static string ReadMethodSource(string path, string name)
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Aban360.sln")))
            root = root.Parent;

        Assert.NotNull(root);
        string source = File.ReadAllText(Path.Combine(root.FullName, path));
        MethodDeclarationSyntax method = CSharpSyntaxTree.ParseText(source).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(candidate => candidate.Identifier.ValueText == name);
        return method.ToString();
    }

    private static string NormalizeWhitespace(string source) => Regex.Replace(source, @"\s+", " ");

    private static string Normalize(string columns) =>
        Regex.Replace(columns, @"[\s\[\]]", "").ToLowerInvariant();
}
