using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ImageConverter.Core.Printing;

namespace ImageConverter.ViewModels;

/// <summary>
/// Print images computed ahead while the print dialog is open: one entry per image and printed size, computed in the
/// background with a few images at a time. Printing then only has to write the pages.
/// </summary>
/// <remarks>
/// <para>
/// An entry depends only on what changes the pixels: the image, its size in pixels on paper, the rotation, black and
/// white and the print resolution. Moving an image on the page or changing the paper keeps its entry; changing its
/// size computes it anew. Entries the current arrangement no longer needs are dropped (running ones cancelled), so
/// that the memory stays at one set of print images.
/// </para>
/// <para>
/// Not thread-safe: <see cref="Request"/>, <see cref="Get"/> and <see cref="Cancel"/> are called on the UI thread.
/// The render function is started there too; it moves its heavy work to a worker thread itself.
/// </para>
/// </remarks>
internal sealed class PrintRenderCache
{
    /// <summary>What determines the pixels of a print image.</summary>
    /// <param name="Id">Image within the layout.</param>
    /// <param name="Width">Width in pixels before the rotation.</param>
    /// <param name="Height">Height in pixels before the rotation.</param>
    /// <param name="Rotated">Turned by 90° on the page.</param>
    /// <param name="Grayscale">Printed in black and white.</param>
    /// <param name="Dpi">Print resolution.</param>
    internal readonly record struct Key(int Id, int Width, int Height, bool Rotated, bool Grayscale, int Dpi);

    private sealed record Entry(Task<byte[]> Task, CancellationTokenSource Cts);

    private readonly Func<Key, Placement, CancellationToken, Task<byte[]>> _render;
    private readonly SemaphoreSlim _gate;
    private readonly Dictionary<Key, Entry> _entries = [];
    private HashSet<Key> _wanted = [];

    /// <summary>Creates the cache.</summary>
    /// <param name="render">Computes the print image of a placement; must honour the cancellation where it can.</param>
    /// <param name="parallel">Number of images computed at the same time (at least one).</param>
    public PrintRenderCache(Func<Key, Placement, CancellationToken, Task<byte[]>> render, int parallel)
    {
        _render = render;
        Parallel = Math.Max(1, parallel);
        _gate = new SemaphoreSlim(Parallel);
    }

    /// <summary>Number of images computed at the same time.</summary>
    public int Parallel { get; }

    /// <summary>Raised on the UI thread when an image of the requested set is finished.</summary>
    public event Action? Progress;

    /// <summary>Images of the requested set that are finished (also failed ones).</summary>
    public int Ready => _wanted.Count(k => _entries.TryGetValue(k, out var e) && e.Task.IsCompleted);

    /// <summary>Images in the requested set.</summary>
    public int Total => _wanted.Count;

    /// <summary>The key of a placement at <paramref name="dpi"/>.</summary>
    /// <param name="p">Placement on the page.</param>
    /// <param name="grayscale">Black and white.</param>
    /// <param name="dpi">Print resolution.</param>
    public static Key KeyOf(Placement p, bool grayscale, int dpi)
    {
        var (w, h) = PrintDocument.PixelSize(p, dpi);
        return new Key(p.ItemId, w, h, p.Rotated, grayscale, Math.Max(1, dpi));
    }

    /// <summary>
    /// Makes the placements the set to compute: missing images are started, images no longer needed are dropped.
    /// </summary>
    /// <param name="placements">All placements of the current arrangement.</param>
    /// <param name="grayscale">Black and white.</param>
    /// <param name="dpi">Print resolution.</param>
    public void Request(IEnumerable<Placement> placements, bool grayscale, int dpi)
    {
        var wanted = new Dictionary<Key, Placement>();
        foreach (var p in placements) wanted.TryAdd(KeyOf(p, grayscale, dpi), p);
        _wanted = [.. wanted.Keys];

        foreach (var (key, entry) in _entries.Where(e => !_wanted.Contains(e.Key)).ToList())
        {
            entry.Cts.Cancel();
            _entries.Remove(key);
        }
        foreach (var (key, p) in wanted)
            Start(key, p);
        Progress?.Invoke();
    }

    /// <summary>The print image of a placement: finished, still running, or started now.</summary>
    /// <param name="p">Placement on the page.</param>
    /// <param name="grayscale">Black and white.</param>
    /// <param name="dpi">Print resolution.</param>
    /// <returns>The encoded image (JPEG or PNG, see <see cref="PrintDocument.RenderForPrint"/>).</returns>
    /// <remarks>A failed or cancelled entry is computed again.</remarks>
    public Task<byte[]> Get(Placement p, bool grayscale, int dpi) => Start(KeyOf(p, grayscale, dpi), p);

    /// <summary>Cancels everything and forgets all images (window closed).</summary>
    public void Cancel()
    {
        foreach (var e in _entries.Values) e.Cts.Cancel();
        _entries.Clear();
        _wanted = [];
    }

    private Task<byte[]> Start(Key key, Placement p)
    {
        if (_entries.TryGetValue(key, out var existing))
        {
            if (!existing.Task.IsFaulted && !existing.Task.IsCanceled) return existing.Task;
            _entries.Remove(key);
        }
        var cts = new CancellationTokenSource();
        var task = RunAsync(key, p, cts.Token);
        _entries[key] = new Entry(task, cts);
        _ = ReportWhenDoneAsync(key, task);
        return task;
    }

    private async Task<byte[]> RunAsync(Key key, Placement p, CancellationToken ct)
    {
        await Task.Yield();   // the entry is registered before any work happens
        await _gate.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            return await _render(key, p, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Reports a finished image once its task is complete; also observes failures of images computed ahead.</summary>
    private async Task ReportWhenDoneAsync(Key key, Task<byte[]> task)
    {
        try { await task; }
        catch (Exception) { /* failed or cancelled: printing computes it again and shows the error there */ }
        if (_wanted.Contains(key)) Progress?.Invoke();
    }
}
