namespace TellaStore.Services.Interfaces;

public interface IDispatchLockService
{
    Task<IAsyncDisposable> AcquireAsync(CancellationToken cancellationToken = default);
}
