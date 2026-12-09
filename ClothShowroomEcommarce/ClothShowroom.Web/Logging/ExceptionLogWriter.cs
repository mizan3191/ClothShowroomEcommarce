using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.Web.Logging;

/// <summary>
/// Writes an unhandled exception to ErrorLogs using a fresh service scope, so a broken
/// page/DbContext cannot prevent the error from being recorded.
/// </summary>
public static class ExceptionLogWriter
{
    public static async Task WriteAsync(
        IServiceScopeFactory scopeFactory,
        Exception exception,
        string? requestPath,
        string? userName)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var logs = scope.ServiceProvider.GetRequiredService<IErrorLogManager>();

            await logs.LogAsync(new ErrorLog
            {
                Message = Truncate(exception.Message, 2000) ?? "Unknown error",
                InnerException = Truncate(exception.InnerException?.ToString(), 4000),
                StackTrace = Truncate(exception.ToString(), 8000),
                RequestPath = Truncate(requestPath, 500),
                UserName = Truncate(string.IsNullOrWhiteSpace(userName) ? "system" : userName, 200),
                CreatedAt = DateTime.UtcNow
            });
        }
        catch
        {
            // Error logging must never break the error/redirect flow.
        }
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];
}
