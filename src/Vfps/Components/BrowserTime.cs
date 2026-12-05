using Microsoft.JSInterop;

namespace Vfps.Components;

/// <summary>
/// How a point in time is shown in the UI: in the viewer's own time zone, in one format everywhere.
/// </summary>
public static class BrowserTime
{
    public static string Format(DateTimeOffset timestamp, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(timestamp, zone).ToString("yyyy-MM-dd HH:mm:ss");
}

/// <summary>
/// The viewer's time zone, asked of the browser once per circuit rather than once per page.
/// Blazor Server renders on the server, so the first page of a session starts out in UTC until the
/// round trip in <see cref="EnsureResolvedAsync"/> has come back - an accepted brief flash, the
/// same as the dark-mode detection in wwwroot/js/themeToggle.js. Every page after it renders in
/// the right zone straight away. Scoped, so one per circuit: one browser tab.
/// </summary>
public sealed class BrowserTimeZone(IJSRuntime js, ILogger<BrowserTimeZone> logger)
{
    private Task? _resolving;

    /// <summary>The browser's time zone once resolved; UTC until then.</summary>
    public TimeZoneInfo Current { get; private set; } = TimeZoneInfo.Utc;

    public bool IsResolved { get; private set; }

    /// <summary>
    /// Asks the browser for its zone unless that has already happened. JS interop, so only from
    /// OnAfterRenderAsync. True when the caller rendered before the zone was known, and has to
    /// render again to show its times in it.
    /// </summary>
    public async Task<bool> EnsureResolvedAsync()
    {
        if (IsResolved)
        {
            return false;
        }

        // Shared, so the pages and panels that render together ask the browser once between them.
        await (_resolving ??= ResolveAsync());
        return true;
    }

    private async Task ResolveAsync()
    {
        try
        {
            var ianaId = await js.InvokeAsync<string>("vfpsTimeZone.get");
            Current = TimeZoneInfo.FindSystemTimeZoneById(ianaId);
        }
        catch (Exception ex) when (ex is JSException or TimeZoneNotFoundException)
        {
            // A missing or unrecognized zone shouldn't break a page, just leave its times in UTC.
            logger.LogWarning(ex, "Failed to resolve the browser's time zone, defaulting to UTC");
            Current = TimeZoneInfo.Utc;
        }
        catch
        {
            // Anything else - a dropped connection, the interop timeout - says nothing about the
            // zone itself, so the next page gets to ask again.
            _resolving = null;
            throw;
        }

        IsResolved = true;
    }
}
