using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class ConsolidationRevision
{
    internal const string Revision = "ab1d78d3395ba69e174b18f98b0f59d07dd64cdf";
    internal const string Parent = "9dd9b6c375b7e8a096c0e9b08f8c73a4c5d22d35";
    internal const string LayerMerge = "7a9ef66d81dd841972a4977839daed44e5ee5e86";
    private static readonly ConcurrentDictionary<string, CompilationUnitSyntax> Sources = new();

    internal static CompilationUnitSyntax Read(string path)
    {
        string normalized = path.Replace('\\', '/').TrimStart('.', '/');
        return Sources.GetOrAdd(normalized, file =>
        {
            string source = file.StartsWith("tests/", StringComparison.Ordinal)
                ? File.ReadAllText(file)
                : Git("show", Revision + ":" + HistoricalPath(file));
            return CSharpSyntaxTree.ParseText(source.Replace("\r\n", "\n", StringComparison.Ordinal)).GetCompilationUnitRoot();
        });
    }

    internal static string HistoricalPath(string path)
    {
        const string prefix = "Modules/Aban360.ClaimPool/";
        return path.StartsWith(prefix, StringComparison.Ordinal)
            ? "Aban360.ClaimPool." + path[prefix.Length..]
            : path;
    }

    internal static CompilationUnitSyntax ReadAt(string revision, string path) =>
        CSharpSyntaxTree.ParseText(Git("show", revision + ":" + path.Replace('\\', '/').TrimStart('.', '/'))
            .Replace("\r\n", "\n", StringComparison.Ordinal)).GetCompilationUnitRoot();

    internal static string Git(params string[] arguments)
    {
        ProcessStartInfo start = new("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string result = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Cannot read consolidation revision: {error.GetAwaiter().GetResult()}");
        return result;
    }
}
