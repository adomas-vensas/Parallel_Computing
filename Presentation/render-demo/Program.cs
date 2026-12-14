using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;

namespace RenderDemo;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
            var renderer = new Renderer(Scene.Load(assets));
            if (args is ["--benchmark", ..])
                return Benchmark(renderer, args);
            if (args is ["--snapshot", var destination, ..])
                return Snapshot(renderer, destination, ReadArgument(args, 2, 1, RenderSettings.MaximumSamples, "Samples"));
            if (args.Length != 0)
                throw new ArgumentException("Use --benchmark [runs] [samples] or --snapshot <image.png> [samples].");

            ApplicationConfiguration.Initialize();
            Application.Run(new DemoWindow(renderer, Path.Combine(assets, "classroom-render.png")));
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static int Benchmark(Renderer renderer, string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var runs = ReadArgument(args, 1, 3, 256, "Runs");
        var samples = ReadArgument(args, 2, RenderSettings.Full.Samples, RenderSettings.MaximumSamples, "Samples");
        var warmup = new RenderSettings(320, 180, 32, 1);
        var warmupTiles = Renderer.CreateTiles(warmup);
        for (var i = 0; i < 3; i++)
        {
            renderer.Render(warmupTiles, warmup, parallel: false);
            renderer.Render(warmupTiles, warmup, parallel: true);
        }

        Console.WriteLine($"{Environment.Version} | {Environment.ProcessorCount} logical processors | {renderer.TriangleCount:N0} triangles");
        foreach (var sampling in new[] { 1, samples }.Distinct())
        {
            var settings = RenderSettings.Full with { Samples = sampling };
            var tiles = Renderer.CreateTiles(settings);
            var sequential = new List<double>();
            var parallel = new List<double>();
            string? fingerprint = null;
            for (var i = 0; i < runs; i++)
            {
                var parallelFirst = i % 2 == 1;
                var first = renderer.Render(tiles, settings, parallelFirst);
                var second = renderer.Render(tiles, settings, !parallelFirst);
                sequential.Add((parallelFirst ? second : first).Elapsed.TotalMilliseconds);
                parallel.Add((parallelFirst ? first : second).Elapsed.TotalMilliseconds);

                var firstPixels = Renderer.Assemble(first.Tiles, settings);
                var secondPixels = Renderer.Assemble(second.Tiles, settings);
                if (first.Tiles.Length != tiles.Length || second.Tiles.Length != tiles.Length ||
                    firstPixels.Contains(0) || !firstPixels.AsSpan().SequenceEqual(secondPixels))
                    throw new InvalidDataException("Sequential LINQ and PLINQ returned different images.");

                var current = Renderer.Fingerprint(firstPixels);
                if (fingerprint is not null && fingerprint != current)
                    throw new InvalidDataException("The same render settings produced different images between runs.");

                fingerprint = current;
                Console.WriteLine($"  run {i + 1}: {sequential[^1]:F0} ms sequential, {parallel[^1]:F0} ms PLINQ");
            }

            var serialMedian = Median(sequential);
            var parallelMedian = Median(parallel);
            Console.WriteLine($"{settings.Width}x{settings.Height} | {settings.TileSize}px tiles | {sampling} samples | median of {runs}");
            Console.WriteLine($"  Sequential {serialMedian:F0} ms | PLINQ {parallelMedian:F0} ms | {serialMedian / parallelMedian:F2}x | matching image {fingerprint}");
        }

        return 0;
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        return (values[(values.Count - 1) / 2] + values[values.Count / 2]) / 2;
    }

    private static int Snapshot(Renderer renderer, string destination, int samples)
    {
        var settings = RenderSettings.Full with { Samples = samples };
        var result = renderer.Render(Renderer.CreateTiles(settings), settings, parallel: true);
        var pixels = Renderer.Assemble(result.Tiles, settings);
        using var bitmap = new Bitmap(settings.Width, settings.Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var row = 0; row < settings.Height; row++)
                Marshal.Copy(pixels, row * settings.Width, data.Scan0 + row * data.Stride, settings.Width);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        bitmap.Save(destination, ImageFormat.Png);
        Console.WriteLine($"Saved {destination} | {result.Elapsed.TotalMilliseconds:F0} ms | {Renderer.Fingerprint(pixels)}");
        return 0;
    }

    private static int ReadArgument(string[] args, int index, int fallback, int maximum, string name)
    {
        if (index >= args.Length)
            return fallback;
        if (int.TryParse(args[index], out var value) && value > 0 && value <= maximum)
            return value;
        throw new ArgumentException($"{name} must be an integer from 1 to {maximum}.");
    }
}
