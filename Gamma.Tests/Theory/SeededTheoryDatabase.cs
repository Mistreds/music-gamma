using Gamma.Data;

namespace Gamma.Tests.Theory;

public sealed class SeededTheoryDatabase : IAsyncLifetime
{
    private TheorySession? session;

    public TheorySession Session => session ?? throw new InvalidOperationException("Theory database is not open.");

    public async Task InitializeAsync() => session = await TheorySession.OpenMemoryAsync();

    public async Task DisposeAsync()
    {
        if (session is not null)
            await session.DisposeAsync();
    }
}
