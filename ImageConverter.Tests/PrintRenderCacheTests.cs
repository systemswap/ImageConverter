using System.Collections.Concurrent;
using ImageConverter.Core.Printing;
using ImageConverter.ViewModels;

namespace ImageConverter.Tests;

/// <summary>Print images computed ahead: what is computed again, what is kept, how many at a time.</summary>
public class PrintRenderCacheTests
{
    private static Placement At(int id, double x, double w, double h = 60, bool rotated = false) =>
        new(id, x, 10, w, h, rotated, 1);

    /// <summary>A render function that counts its calls per key and can be held back.</summary>
    private sealed class FakeRender
    {
        public readonly ConcurrentDictionary<PrintRenderCache.Key, int> Calls = new();
        public int Running, MostAtOnce;
        public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Hold;
        public Func<PrintRenderCache.Key, bool> Fails = _ => false;

        public async Task<byte[]> Render(PrintRenderCache.Key key, Placement p, CancellationToken ct)
        {
            Calls.AddOrUpdate(key, 1, (_, n) => n + 1);
            var now = Interlocked.Increment(ref Running);
            lock (this) MostAtOnce = Math.Max(MostAtOnce, now);
            try
            {
                if (Hold) await Release.Task.WaitAsync(ct);
                else await Task.Delay(5, ct);
                if (Fails(key)) throw new InvalidOperationException("kaputt");
                return [(byte)key.Id, (byte)(key.Width & 0xFF)];
            }
            finally
            {
                Interlocked.Decrement(ref Running);
            }
        }
    }

    [Fact]
    public async Task SameArrangementAgain_ComputesNothingNew()
    {
        var fake = new FakeRender();
        var cache = new PrintRenderCache(fake.Render, 2);
        Placement[] layout = [At(1, 10, 80), At(2, 100, 50)];

        cache.Request(layout, false, 300);
        foreach (var p in layout) await cache.Get(p, false, 300);
        cache.Request(layout, false, 300);
        var again = await cache.Get(layout[0], false, 300);

        Assert.Equal(2, fake.Calls.Count);
        Assert.All(fake.Calls.Values, n => Assert.Equal(1, n));
        Assert.Equal(1, again[0]);
        Assert.Equal((2, 2), (cache.Ready, cache.Total));
    }

    [Fact]
    public async Task MovedOnThePage_KeepsTheImage_ResizedComputesOnlyThatOne()
    {
        var fake = new FakeRender();
        var cache = new PrintRenderCache(fake.Render, 2);
        cache.Request([At(1, 10, 80), At(2, 100, 50)], false, 300);
        await cache.Get(At(1, 10, 80), false, 300);
        await cache.Get(At(2, 100, 50), false, 300);

        // image 1 moved (other paper, centring …), image 2 smaller
        Placement[] next = [At(1, 40, 80), At(2, 130, 40)];
        cache.Request(next, false, 300);
        foreach (var p in next) await cache.Get(p, false, 300);

        Assert.Equal(1, fake.Calls[PrintRenderCache.KeyOf(At(1, 0, 80), false, 300)]);
        Assert.Equal(3, fake.Calls.Count);   // image 2 in its old and its new size
    }

    [Fact]
    public async Task ResolutionAndBlackAndWhite_AreImagesOfTheirOwn()
    {
        var fake = new FakeRender();
        var cache = new PrintRenderCache(fake.Render, 2);
        var p = At(1, 10, 80);

        await cache.Get(p, false, 300);
        await cache.Get(p, true, 300);
        var fine = await cache.Get(p, false, 600);

        Assert.Equal(3, fake.Calls.Count);
        Assert.Equal((byte)(1890 & 0xFF), fine[1]);   // 80 mm at 600 ppi = 1890 px
    }

    [Fact]
    public async Task ComputesOnlyAFewAtATime()
    {
        var fake = new FakeRender { Hold = true };
        var cache = new PrintRenderCache(fake.Render, 2);
        var layout = Enumerable.Range(1, 6).Select(i => At(i, i * 10, 30 + i)).ToList();

        cache.Request(layout, false, 300);
        var all = layout.Select(p => cache.Get(p, false, 300)).ToList();
        await WaitFor(() => fake.Running == 2);
        await Task.Delay(50);
        Assert.Equal(2, fake.Running);

        fake.Release.SetResult();
        await Task.WhenAll(all);
        Assert.Equal(2, fake.MostAtOnce);
        Assert.Equal(6, fake.Calls.Count);
    }

    [Fact]
    public async Task NoLongerNeeded_IsCancelledAndDropped()
    {
        var fake = new FakeRender { Hold = true };
        var cache = new PrintRenderCache(fake.Render, 1);
        var old = At(1, 10, 80);
        var stale = cache.Get(old, false, 300);
        cache.Request([old], false, 300);
        await WaitFor(() => fake.Running == 1);

        cache.Request([At(1, 10, 60)], false, 300);   // size changed before the image was finished

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stale);
        Assert.Equal(0, cache.Ready);
        fake.Release.SetResult();
        await cache.Get(At(1, 10, 60), false, 300);
        Assert.Equal((1, 1), (cache.Ready, cache.Total));
    }

    [Fact]
    public async Task Failed_IsComputedAgainWhenPrinting()
    {
        // held back until the first Get waits for it: an entry that has failed by then is computed again without an error
        var fake = new FakeRender { Hold = true };
        var failOnce = true;
        fake.Fails = _ => { var f = failOnce; failOnce = false; return f; };
        var cache = new PrintRenderCache(fake.Render, 1);
        var p = At(1, 10, 80);

        cache.Request([p], false, 300);
        var first = cache.Get(p, false, 300);
        fake.Release.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        var bytes = await cache.Get(p, false, 300);

        Assert.Equal(1, bytes[0]);
        Assert.Equal(2, fake.Calls.Values.Single());
    }

    [Fact]
    public async Task Progress_CountsFinishedImagesOfTheRequestedSet()
    {
        // held back until the request has reported: without a UI thread the reports come from several threads
        var fake = new FakeRender { Hold = true };
        var cache = new PrintRenderCache(fake.Render, 3);
        var reports = new ConcurrentQueue<(int Ready, int Total)>();
        cache.Progress += () => reports.Enqueue((cache.Ready, cache.Total));
        Placement[] layout = [At(1, 10, 80), At(2, 100, 50), At(3, 160, 20)];

        cache.Request(layout, false, 300);
        Assert.Equal([(0, 3)], reports);
        fake.Release.SetResult();
        await Task.WhenAll(layout.Select(p => cache.Get(p, false, 300)));
        await WaitFor(() => reports.Contains((3, 3)));
        Assert.True(reports.Count >= 2);
    }

    [Fact]
    public void PixelSize_FollowsTheRotation()
    {
        Assert.Equal((945, 709), PrintDocument.PixelSize(At(1, 0, 80, 60), 300));
        Assert.Equal((709, 945), PrintDocument.PixelSize(At(1, 0, 80, 60, rotated: true), 300));
        Assert.Equal((1890, 1417), PrintDocument.PixelSize(At(1, 0, 80, 60), 600));
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }
}
