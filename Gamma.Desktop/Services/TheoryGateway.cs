using Gamma.Data;

namespace Gamma.Desktop.Services;

public sealed class TheoryGateway : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public TheoryGateway(TheorySession session)
    {
        Session = session;
    }

    public TheorySession Session { get; }

    public async Task<T> ReadAsync<T>(
        Func<TheorySession, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await action(Session, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task WriteAsync(
        Func<TheorySession, CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        return ReadAsync(async (session, token) =>
        {
            await action(session, token).ConfigureAwait(false);
            return 0;
        }, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await Session.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            gate.Dispose();
        }
    }
}
