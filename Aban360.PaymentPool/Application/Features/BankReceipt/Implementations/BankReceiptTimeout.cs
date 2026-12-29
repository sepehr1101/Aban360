using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;

internal static class BankReceiptTimeout
{
    internal const int CommandTimeoutSeconds = 180;

    internal static async Task<T> RunAsync<T>(string operation, Func<Task<T>> action)
    {
        Stopwatch timer = Stopwatch.StartNew();
        try
        {
            return await action();
        }
        catch (Exception exception) when (IsUnlabelledTimeout(exception))
        {
            throw Describe(operation, timer, exception);
        }
    }

    internal static Task RunAsync(string operation, Func<Task> action) => RunAsync<object?>(operation, async () =>
    {
        await action();
        return null;
    });

    internal static void Run(string operation, Action action)
    {
        Stopwatch timer = Stopwatch.StartNew();
        try { action(); }
        catch (Exception exception) when (IsUnlabelledTimeout(exception))
        {
            throw Describe(operation, timer, exception);
        }
    }

    internal static bool IsUnlabelledTimeout(Exception exception)
    {
        if (exception is BankReceiptOperationTimeoutException or OperationCanceledException)
            return false;

        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current is BankReceiptOperationTimeoutException or OperationCanceledException)
                return false;
            if (current is SqlException sql && sql.Errors.Cast<SqlError>().Any(error => error.Number is -2 or 1222 or 258))
                return true;
            if (current is TimeoutException)
                return true;
            // SqlClient connection-pool exhaustion can surface as InvalidOperationException.
            if (current is InvalidOperationException && current.Message.Contains("Timeout expired", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    internal static BankReceiptOperationTimeoutException Describe(string operation, Stopwatch timer, Exception exception)
        => new($"Timeout در عملیات وصول بانکی «{operation}» (مدت اجرا: {timer.Elapsed.TotalSeconds:F1} ثانیه).", exception);
}

// Keep the original exception as InnerException and retain the existing HTTP 500 behavior.
internal sealed class BankReceiptOperationTimeoutException(string message, Exception innerException)
    : TimeoutException(message, innerException) { }
