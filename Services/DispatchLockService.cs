using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TellaStore.Data;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

public sealed class DispatchLockService : IDispatchLockService
{
    private const string ResourceSuffix = ":TellaStore:DeliveryDispatch";
    private const int LockTimeoutMilliseconds = 15000;

    private static readonly SemaphoreSlim ProcessLock = new(1, 1);

    private readonly ApplicationDbContext _context;
    private readonly ILogger<DispatchLockService> _logger;

    public DispatchLockService(ApplicationDbContext context, ILogger<DispatchLockService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<IAsyncDisposable> AcquireAsync(CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsSqlServer())
            return await AcquireProcessLockAsync(cancellationToken);

        var connectionString = _context.Database.GetConnectionString();
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("تعذر الحصول على اتصال قاعدة البيانات لقفل التوزيع");

        var connection = new SqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var resource = connection.Database + ResourceSuffix;

            await using var command = connection.CreateCommand();
            command.CommandText = """
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock
                    @Resource = @resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Session',
                    @LockTimeout = @timeout;
                SELECT @result;
                """;
            command.Parameters.AddWithValue("@resource", resource);
            command.Parameters.AddWithValue("@timeout", LockTimeoutMilliseconds);

            var rawResult = await command.ExecuteScalarAsync(cancellationToken);
            var result = rawResult == null ? -999 : Convert.ToInt32(rawResult);

            if (result < 0)
            {
                _logger.LogWarning("Dispatch lock was not acquired. Resource={Resource}, Result={Result}", resource, result);
                throw new InvalidOperationException("هناك عملية توزيع أخرى قيد التنفيذ. أعد المحاولة بعد لحظات");
            }

            return new SqlServerLockLease(connection, resource, _logger);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task<IAsyncDisposable> AcquireProcessLockAsync(CancellationToken cancellationToken)
    {
        var acquired = await ProcessLock.WaitAsync(LockTimeoutMilliseconds, cancellationToken);
        if (!acquired)
            throw new InvalidOperationException("هناك عملية توزيع أخرى قيد التنفيذ. أعد المحاولة بعد لحظات");

        return new ProcessLockLease();
    }

    private sealed class SqlServerLockLease : IAsyncDisposable
    {
        private readonly SqlConnection _connection;
        private readonly string _resource;
        private readonly ILogger _logger;
        private bool _disposed;

        public SqlServerLockLease(SqlConnection connection, string resource, ILogger logger)
        {
            _connection = connection;
            _resource = resource;
            _logger = logger;
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;

            try
            {
                if (_connection.State == System.Data.ConnectionState.Open)
                {
                    await using var command = _connection.CreateCommand();
                    command.CommandText = """
                        EXEC sys.sp_releaseapplock
                            @Resource = @resource,
                            @LockOwner = 'Session';
                        """;
                    command.Parameters.AddWithValue("@resource", _resource);
                    await command.ExecuteNonQueryAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to release dispatch lock. Resource={Resource}", _resource);
            }
            finally
            {
                await _connection.DisposeAsync();
            }
        }
    }

    private sealed class ProcessLockLease : IAsyncDisposable
    {
        private bool _disposed;

        public ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                ProcessLock.Release();
            }

            return ValueTask.CompletedTask;
        }
    }
}
