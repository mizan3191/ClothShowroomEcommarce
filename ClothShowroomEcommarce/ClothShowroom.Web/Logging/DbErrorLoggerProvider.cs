using ClothShowroom.DataAccess;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.Web.Logging;

/// <summary>
/// Persists Error/Critical log entries to ErrorLogs so the staff Error Logs page
/// has useful troubleshooting data. Uses a fresh DbContext for every write and
/// swallows logging failures so a database problem never breaks the request.
/// </summary>
public sealed class DbErrorLoggerProvider : ILoggerProvider
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpContextAccessor _http;

    public DbErrorLoggerProvider(IServiceScopeFactory scopeFactory, IHttpContextAccessor http)
    {
        _scopeFactory = scopeFactory;
        _http = http;
    }

    public ILogger CreateLogger(string categoryName) => new DbErrorLogger(this, categoryName);

    public void Dispose() { }

    private sealed class DbErrorLogger : ILogger
    {
        private readonly DbErrorLoggerProvider _provider;
        private readonly string _category;

        public DbErrorLogger(DbErrorLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => NoopScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var message = formatter(state, exception);
            if (string.IsNullOrWhiteSpace(message) && exception is null) return;

            try
            {
                using var scope = _provider._scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var context = _provider._http.HttpContext;

                db.ErrorLogs.Add(new ErrorLog
                {
                    Message = Truncate(message, 2000) ?? exception?.Message ?? "Unknown error",
                    InnerException = Truncate(exception?.InnerException?.ToString(), 4000),
                    StackTrace = Truncate(exception?.ToString(), 8000),
                    RequestPath = Truncate(context?.Request.Path.Value, 500),
                    UserName = Truncate(context?.User?.Identity?.Name ?? _category, 200),
                    CreatedAt = DateTime.UtcNow
                });

                db.SaveChanges();
            }
            catch
            {
                // Error logging must never break the application.
            }
        }
    }

    private sealed class NoopScope : IDisposable
    {
        public static readonly NoopScope Instance = new();
        public void Dispose() { }
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];
}
