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
internal sealed record RenderResult(TileResult[] Tiles, TimeSpan Elapsed);
internal sealed record RenderSettings(int Width, int Height, int TileSize, int Samples)
{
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
        CancellationToken cancellationToken = default)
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
        var results = parallel
            ? tiles.AsParallel().WithCancellation(cancellationToken).Where(InRegion).Select(RenderTile).ToArray()
            : tiles.Where(InRegion).Select(RenderTile).ToArray();
        return new RenderResult(results, timer.Elapsed);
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
