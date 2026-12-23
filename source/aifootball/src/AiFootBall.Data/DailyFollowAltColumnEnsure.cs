namespace AiFootBall.Data;

/// <summary>
/// Instance gate: set ensured flag only after ALTER succeeds; failed attempts may retry.
/// </summary>
internal sealed class DailyFollowAltColumnEnsure
{
    private int _ensured;
    private readonly SemaphoreSlim _gate = new(1, 1);

    internal bool IsEnsured => Volatile.Read(ref _ensured) == 1;

    internal async Task RunOnceAsync(Func<CancellationToken, Task> alter, CancellationToken ct = default)
    {
        if (Volatile.Read(ref _ensured) == 1)
            return;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _ensured) == 1)
                return;
            await alter(ct).ConfigureAwait(false);
            Volatile.Write(ref _ensured, 1);
        }
        finally
        {
            _gate.Release();
        }
    }
}