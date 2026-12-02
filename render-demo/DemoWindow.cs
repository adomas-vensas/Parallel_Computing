using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RenderDemo;

internal sealed class DemoWindow : Form
{
    private static readonly Color Canvas = Color.FromArgb(16, 22, 30);
    private static readonly Color Panel = Color.FromArgb(23, 31, 42);
    private static readonly Color Ink = Color.FromArgb(234, 239, 248);
    private static readonly Color Muted = Color.FromArgb(162, 175, 193);
    private static readonly Color Accent = Color.FromArgb(111, 226, 205);

    private readonly Renderer renderer;
    private readonly Bitmap? reference;
    private readonly Preview preview = new() { Dock = DockStyle.Fill };
    private readonly Button sequential = MakeButton("Run sequential", false);
    private readonly Button parallel = MakeButton("Run PLINQ", true);
    private readonly Button stopReset = MakeButton("Stop / reset", false);
    private readonly Button showReference = MakeButton("Reference frame", false);
    private readonly Label caption = MakeLabel("", 11, Muted);
    private readonly Label metrics = MakeLabel("", 14, Accent);
    private readonly Label comparison = MakeLabel("", 11, Muted);
    private readonly NumericUpDown samples = new() { Minimum = 1, Maximum = 256, Width = 78 };
    private readonly System.Windows.Forms.Timer refresh = new() { Interval = 30 };
    private readonly ConcurrentQueue<TileResult> completed = new();
    private readonly HashSet<int> workers = [];
    private readonly Stopwatch wallClock = new();
    private Bitmap? frame;
    private CancellationTokenSource? activeRender;
    private int tileCount;
    private int displayed;
    private string mode = "";
    private RenderSettings? lastSettings;
    private (TimeSpan Elapsed, string Hash)? sequentialResult;
    private (TimeSpan Elapsed, string Hash)? parallelResult;

    public DemoWindow(Renderer renderer, string referencePath)
    {
        this.renderer = renderer;
        if (File.Exists(referencePath))
            reference = new Bitmap(referencePath);

        Text = "Tile Rendering · LINQ and PLINQ";
        ClientSize = new Size(1250, 750);
        MinimumSize = new Size(1030, 670);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Canvas;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(24, 16, 24, 16), ColumnCount = 1, RowCount = 4
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        Controls.Add(root);
        root.Controls.Add(MakeLabel("Rendering a 3D scene, tile by tile", 24, Ink), 0, 0);

        var toolbar = Flow();
        root.Controls.Add(toolbar, 0, 1);
        toolbar.Controls.AddRange([sequential, parallel, stopReset, showReference]);
        toolbar.Controls.Add(MakeLabel("Samples per pixel", 11, Muted));
        samples.Value = RenderSettings.Full.Samples;
        samples.Margin = new Padding(4, 7, 0, 0);
        toolbar.Controls.Add(samples);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 325));
        body.Controls.Add(preview, 0, 0);
        body.Controls.Add(Sidebar(), 1, 0);
        root.Controls.Add(body, 0, 2);
        root.Controls.Add(caption, 0, 3);

        refresh.Tick += (_, _) => ShowProgress();
        sequential.Click += async (_, _) => await RunAsync(useParallel: false);
        parallel.Click += async (_, _) => await RunAsync(useParallel: true);
        stopReset.Click += (_, _) => StopOrReset();
        stopReset.Enabled = false;
        showReference.Click += (_, _) => ShowReference();
        showReference.Enabled = reference is not null;
        FormClosing += (_, _) => activeRender?.Cancel();
        FormClosed += (_, _) =>
        {
            refresh.Dispose();
            frame?.Dispose();
            reference?.Dispose();
        };
        ShowReference();
    }

    private Control Sidebar()
    {
        var sidebar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            Padding = new Padding(16, 12, 12, 0), Margin = new Padding(16, 0, 0, 0), BackColor = Panel
        };
        sidebar.Controls.Add(MakeLabel("SEQUENTIAL", 10, Muted));
        sidebar.Controls.Add(Code("tiles\n    .Where(InRegion)\n    .Select(RenderTile)\n    .ToArray();"));
        sidebar.Controls.Add(MakeLabel("PLINQ", 10, Muted));
        sidebar.Controls.Add(Code("tiles\n    .AsParallel()\n    .Where(InRegion)\n    .Select(RenderTile)\n    .ToArray();"));
        sidebar.Controls.Add(metrics);
        sidebar.Controls.Add(comparison);
        return sidebar;
    }

    private void ShowReference()
    {
        preview.ShowFrame(reference, null);
        caption.Text = reference is null
            ? "Choose a rendering mode to start."
            : "Classroom reference render by Christophe Seux. The C# demo uses simplified geometry and lighting.";
        metrics.Text = "Ready to render";
    }

    private void StopOrReset()
    {
        activeRender?.Cancel();
        refresh.Stop();
        wallClock.Stop();
        completed.Clear();
        sequentialResult = null;
        parallelResult = null;
        comparison.Text = "";
        ShowReference();
        frame?.Dispose();
        frame = null;
        stopReset.Enabled = false;
        if (activeRender is not null)
            metrics.Text = "Stopping render…";
    }

    private async Task RunAsync(bool useParallel)
    {
        var settings = RenderSettings.Full with { Samples = (int)samples.Value };
        if (lastSettings != settings)
        {
            lastSettings = settings;
            sequentialResult = null;
            parallelResult = null;
            comparison.Text = "";
        }

        var tiles = Renderer.CreateTiles(settings);
        tileCount = tiles.Length;
        displayed = 0;
        mode = useParallel ? "PLINQ" : "Sequential";
        workers.Clear();
        completed.Clear();
        sequential.Enabled = parallel.Enabled = showReference.Enabled = samples.Enabled = false;
        stopReset.Enabled = true;

        frame?.Dispose();
        frame = new Bitmap(settings.Width, settings.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(frame))
            graphics.Clear(Color.FromArgb(29, 42, 55));
        preview.ShowFrame(frame, settings);
        metrics.Text = $"{mode} · 0 / {tileCount} tiles";
        caption.Text = $"{settings.Width} × {settings.Height} · {settings.TileSize}px tiles · " +
            $"{settings.Samples} samples per pixel · {renderer.TriangleCount:N0} scene triangles";

        wallClock.Restart();
        refresh.Start();
        using var renderCancellation = new CancellationTokenSource();
        activeRender = renderCancellation;
        try
        {
            var token = renderCancellation.Token;
            var result = await Task.Run(
                () => renderer.Render(tiles, settings, useParallel, completed.Enqueue, cancellationToken: token),
                token);
            token.ThrowIfCancellationRequested();
            if (IsDisposed)
                return;
            refresh.Stop();
            ShowProgress();
            var hash = Renderer.Fingerprint(Renderer.Assemble(result.Tiles, settings));
            if (useParallel)
                parallelResult = (result.Elapsed, hash);
            else
                sequentialResult = (result.Elapsed, hash);
            metrics.Text = $"{mode} · {result.Elapsed.TotalSeconds:F2} s";
            comparison.Text = $"Image {hash}";
            if (sequentialResult is { } serial && parallelResult is { } concurrent)
            {
                var match = serial.Hash == concurrent.Hash ? "Images match" : "Image mismatch";
                comparison.Text = $"Sequential  {serial.Elapsed.TotalSeconds:F2} s\n" +
                    $"PLINQ         {concurrent.Elapsed.TotalSeconds:F2} s\n{match} · {hash}";
            }
        }
        catch (OperationCanceledException) when (renderCancellation.IsCancellationRequested)
        {
            if (!IsDisposed)
                metrics.Text = "Ready to render";
        }
        catch (Exception exception)
        {
            if (!IsDisposed)
            {
                caption.Text = exception.Message;
                metrics.Text = "Rendering failed";
            }
        }
        finally
        {
            activeRender = null;
            if (!IsDisposed)
            {
                refresh.Stop();
                wallClock.Stop();
                sequential.Enabled = parallel.Enabled = samples.Enabled = true;
                showReference.Enabled = reference is not null;
                stopReset.Enabled = frame is not null;
            }
        }
    }

    private void ShowProgress()
    {
        var changed = false;
        while (completed.TryDequeue(out var result))
        {
            var tile = result.Bounds;
            var bounds = new Rectangle(tile.X, tile.Y, tile.Width, tile.Height);
            var data = frame!.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (var row = 0; row < tile.Height; row++)
                    Marshal.Copy(result.Pixels, row * tile.Width, data.Scan0 + row * data.Stride, tile.Width);
            }
            finally
            {
                frame.UnlockBits(data);
            }

            preview.LastTile = bounds;
            displayed++;
            workers.Add(result.Worker);
            changed = true;
        }

        metrics.Text = $"{mode} · {wallClock.Elapsed.TotalSeconds:F1} s";
        comparison.Text = $"{displayed} / {tileCount} tiles · {workers.Count} workers seen";
        if (changed)
            preview.Invalidate();
    }

    private static FlowLayoutPanel Flow() =>
        new() { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };

    private static Label MakeLabel(string text, int size, Color color) =>
        new() { Text = text, AutoSize = true, Font = new Font("Segoe UI", size), ForeColor = color,
            Margin = new Padding(0, 6, 12, 6) };

    private static Label Code(string text) =>
        new() { Text = text, AutoSize = true, Font = new Font("Consolas", 13),
            ForeColor = Ink, Margin = new Padding(0, 5, 0, 19) };

    private static Button MakeButton(string text, bool emphasized)
    {
        var button = new Button
        {
            Text = text, Size = new Size(152, 37), FlatStyle = FlatStyle.Flat,
            BackColor = emphasized ? Accent : Panel, ForeColor = emphasized ? Canvas : Ink,
            Margin = new Padding(0, 2, 12, 8)
        };
        button.FlatAppearance.BorderSize = emphasized ? 0 : 1;
        button.FlatAppearance.BorderColor = Color.FromArgb(64, 82, 103);
        return button;
    }

    private sealed class Preview : Control
    {
        private Bitmap? image;
        private RenderSettings? settings;

        public Preview()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(10, 15, 23);
        }

        public Rectangle LastTile { get; set; }
        public void ShowFrame(Bitmap? bitmap, RenderSettings? grid)
        {
            image = bitmap;
            settings = grid;
            LastTile = Rectangle.Empty;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (image is null || Width == 0 || Height == 0)
                return;

            var scale = Math.Min((float)Width / image.Width, (float)Height / image.Height);
            var frame = new RectangleF((Width - image.Width * scale) / 2,
                (Height - image.Height * scale) / 2, image.Width * scale, image.Height * scale);
            e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            e.Graphics.DrawImage(image, frame);

            if (settings is null)
                return;

            using var grid = new Pen(Color.FromArgb(72, Accent));
            for (var x = settings.TileSize; x < settings.Width; x += settings.TileSize)
                e.Graphics.DrawLine(grid, frame.X + x * scale, frame.Y, frame.X + x * scale, frame.Bottom);
            for (var y = settings.TileSize; y < settings.Height; y += settings.TileSize)
                e.Graphics.DrawLine(grid, frame.X, frame.Y + y * scale, frame.Right, frame.Y + y * scale);
            using var marker = new Pen(Accent, 2);
            if (!LastTile.IsEmpty)
                e.Graphics.DrawRectangle(marker, frame.X + LastTile.X * scale, frame.Y + LastTile.Y * scale,
                    LastTile.Width * scale, LastTile.Height * scale);
        }
    }
}
