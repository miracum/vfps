using Microsoft.AspNetCore.Components;

namespace Vfps.Components;

/// <summary>
/// A component whose reads stop when it goes away. Under Blazor Server nothing else cancels them:
/// there is no request to abort, so a query started by a page that has since been left - a slow
/// count, a list on a page navigated away from - would otherwise run to the end for nobody.
///
/// Only reads take <see cref="Lifetime"/> or <see cref="BeginLoad"/>. Writes keep
/// CancellationToken.None: a create or delete that was clicked should happen, whether or not the
/// reader stays to see it confirmed.
///
/// A read cancelled this way throws OperationCanceledException out of a lifecycle method or event
/// handler, which ComponentBase ignores for a cancelled task - so there is nothing to catch.
/// </summary>
public abstract class LifetimeComponentBase : ComponentBase, IDisposable
{
    // Cancelled, never disposed: a continuation still finishing after disposal may ask for the
    // token, which a disposed source would answer with ObjectDisposedException.
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _load;

    /// <summary>Cancelled once this component is disposed.</summary>
    protected CancellationToken Lifetime => _lifetime.Token;

    /// <summary>
    /// The token for a load that replaces whatever the component showed before - the data for a
    /// new route parameter, or a reload after a write. Cancels the previous load if it is still
    /// running, so a slow load for what was on screen before can't finish last and overwrite the
    /// newer one. Check the token once more after the last await and before assigning anything:
    /// a query that completed just as it was cancelled still returns.
    /// </summary>
    protected CancellationToken BeginLoad()
    {
        _load?.Cancel();
        _load?.Dispose();
        _load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        return _load.Token;
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lifetime.Cancel();
        }
    }
}
