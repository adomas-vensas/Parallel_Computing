using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace RenderDemo;

internal readonly record struct Tile(int X, int Y, int Width, int Height)
{
    public Rectangle Bounds => new(X, Y, Width, Height);
}
internal sealed record TileResult(Tile Bounds, int[] Pixels, int Worker);
internal sealed record RenderResult(TileResult[] Tiles, TimeSpan Elapsed,
    TimeSpan? FirstReceived = null, TimeSpan? LastReceived = null);
internal sealed record RenderSettings(int Width, int Height, int TileSize, int Samples)
{
    public const int MaximumSamples = 1024;
    public static RenderSettings Full => new(640, 360, 32, 10);
}

internal sealed class Renderer(Scene scene)
{
    public int TriangleCount => scene.TriangleCount;

    public static Tile[] CreateTiles(RenderSettings settings)
    {
        var tiles = new List<Tile>();
        for (var y = 0; y < settings.Height; y += settings.TileSize)
            for (var x = 0; x < settings.Width; x += settings.TileSize)
                tiles.Add(new Tile(x, y, Math.Min(settings.TileSize, settings.Width - x),
                    Math.Min(settings.TileSize, settings.Height - y)));
        return tiles.ToArray();
    }

    public RenderResult Render(Tile[] tiles, RenderSettings settings, bool parallel,
        Action<TileResult>? progress = null, Rectangle? region = null,
        CancellationToken cancellationToken = default, int? degree = null)
    {
        var renderRegion = region ?? new Rectangle(0, 0, settings.Width, settings.Height);
        bool InRegion(Tile tile) => tile.Bounds.IntersectsWith(renderRegion);

        TileResult RenderTile(Tile tile)
        {
            var result = RenderPixels(tile, settings, cancellationToken);
            progress?.Invoke(result);
            return result;
        }

        var timer = Stopwatch.StartNew();
        if (!parallel)
            return new RenderResult(tiles.Where(InRegion).Select(RenderTile).ToArray(), timer.Elapsed);

        var query = tiles.AsParallel().WithCancellation(cancellationToken);
        if (degree is int limit)
            query = query.WithDegreeOfParallelism(limit);
        var selected = query.Where(InRegion);
        if (progress is not null)
            return ReceiveTiles(selected, settings, progress, cancellationToken);

        var results = selected.Select(RenderTile).ToArray();
        return new RenderResult(results, timer.Elapsed);
    }

    public RenderResult RenderPrefix(Tile[] tiles, RenderSettings settings, int count,
        bool ordered, Action<TileResult> receive, CancellationToken token)
    {
        var query = tiles.AsParallel();
        if (ordered)
            query = query.AsOrdered();
        var selected = query.WithCancellation(token).Take(count);
        return ReceiveTiles(selected, settings, receive, token);
    }

    public RenderResult RenderWithMerge(Tile[] tiles, RenderSettings settings, ParallelMergeOptions merge,
        Action<TileResult> receive, CancellationToken token)
    {
        var query = tiles.AsParallel().WithCancellation(token).WithMergeOptions(merge);
        return ReceiveTiles(query, settings, receive, token);
    }

    private RenderResult ReceiveTiles(ParallelQuery<Tile> query, RenderSettings settings,
        Action<TileResult> receive, CancellationToken token)
    {
        var delivered = new List<TileResult>();
        var timer = Stopwatch.StartNew();
        TimeSpan? first = null;
        TimeSpan? last = null;
        foreach (var tile in query.Select(tile => RenderPixels(tile, settings, token)))
        {
            last = timer.Elapsed;
            first ??= last;
            delivered.Add(tile);
            receive(tile);
        }
        return new RenderResult(delivered.ToArray(), timer.Elapsed, first, last);
    }

    public static int[] Histogram(TileResult[] tiles, bool parallel, CancellationToken token)
    {
        if (parallel)
            return tiles.AsParallel().WithCancellation(token).Aggregate(
                () => new int[256],
                (bins, tile) => CountPixelsIntoBins(bins, tile, token),
                AddBinCounts,
                bins => bins);

        var bins = new int[256];
        foreach (var tile in tiles)
            CountPixelsIntoBins(bins, tile, token);
        return bins;
    }

    private static int[] CountPixelsIntoBins(int[] bins, TileResult tile, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var pixel in tile.Pixels)
        {
            var red = (pixel >> 16) & 255;
            var green = (pixel >> 8) & 255;
            var blue = pixel & 255;
            bins[(77 * red + 150 * green + 29 * blue) >> 8]++;
        }
        return bins;
    }

    private static int[] AddBinCounts(int[] left, int[] right)
    {
        for (var index = 0; index < left.Length; index++)
            left[index] += right[index];
        return left;
    }

    private TileResult RenderPixels(Tile tile, RenderSettings settings, CancellationToken cancellationToken)
    {
        var pixels = new int[tile.Width * tile.Height];
        for (var row = 0; row < tile.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < tile.Width; column++)
            {
                var x = tile.X + column;
                var y = tile.Y + row;
                uint random = unchecked((uint)(1 + x + y * settings.Width) * 0x9E3779B9);
                var color = Vector3.Zero;
                for (var sample = 0; sample < settings.Samples; sample++)
                {
                    var dx = settings.Samples == 1 ? 0.5f : Sample(ref random);
                    var dy = settings.Samples == 1 ? 0.5f : Sample(ref random);
                    var ray = scene.CameraRay(x + dx, y + dy, settings.Width, settings.Height);
                    color += scene.Trace(ray);
                }
                pixels[row * tile.Width + column] = Pack(color / settings.Samples);
            }
        }
        return new TileResult(tile, pixels, Environment.CurrentManagedThreadId);
    }

    public static int[] Assemble(IEnumerable<TileResult> tiles, RenderSettings settings)
    {
        var pixels = new int[settings.Width * settings.Height];
        foreach (var tile in tiles)
        {
            var bounds = tile.Bounds;
            for (var row = 0; row < bounds.Height; row++)
            {
                Array.Copy(tile.Pixels, row * bounds.Width, pixels,
                    (bounds.Y + row) * settings.Width + bounds.X, bounds.Width);
            }
        }
        return pixels;
    }

    public static string Fingerprint(int[] pixels) =>
        Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pixels.AsSpan())))[..12];

    private static float Sample(ref uint random)
    {
        random ^= random << 13;
        random ^= random >> 17;
        random ^= random << 5;
        return (random >> 8) * (1f / 16_777_216);
    }

    private static int Pack(Vector3 color)
    {
        static int Encode(float channel) => (int)(255 * MathF.Sqrt(Math.Clamp(channel, 0, 1)) + 0.5f);
        return unchecked((int)0xFF000000) | (Encode(color.X) << 16) | (Encode(color.Y) << 8) | Encode(color.Z);
    }
}
