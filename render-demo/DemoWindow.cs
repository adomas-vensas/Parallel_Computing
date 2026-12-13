using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms.VisualStyles;

namespace RenderDemo;

internal sealed class DemoWindow : Form
{
    private enum Scenario { Execution, Ordering, PreviewDelivery, PixelAnalysis }

    private static readonly Color Canvas = Color.FromArgb(16, 22, 30);
    private static readonly Color Panel = Color.FromArgb(23, 31, 42);
    private static readonly Color DisabledButton = Color.FromArgb(42, 46, 52);
    private static readonly Color Ink = Color.FromArgb(234, 239, 248);
    private static readonly Color Muted = Color.FromArgb(162, 175, 193);
    private static readonly Color Accent = Color.FromArgb(111, 226, 205);

    private const int PrefixLength = 12;
    private const int ShowWindow = 5;
    private readonly Renderer renderer;
    private readonly Bitmap? reference;
    private readonly Preview preview = new() { Dock = DockStyle.Fill };
    private readonly Button run = MakeButton("Run");
    private readonly Button stopReset = MakeButton("Reset");
    private readonly Font stopButtonBold = new("Segoe UI", 10, FontStyle.Bold);
    private readonly ComboBox scenarioSelect = Choice(271, "Execution", "Ordering", "Merge Options", "Pixel analysis");
    private readonly ComboBox degreeSelect = Choice(96, "Default", "1", "2", "4");
    private readonly Label degreeLabel = MakeLabel("Task cap", 10, Muted);
    private readonly SidebarRadioButton firstOption = new() { Checked = true };
    private readonly SidebarRadioButton secondOption = new();
    private readonly QuerySnippet query = new();
    private readonly Label metrics = MakeLabel("", 14, Accent);
    private readonly Label comparison = MakeLabel("", 11, Muted);
    private readonly Font comparisonFont;
    private readonly Font orderingTimingsFont = new("Consolas", 10);
    private readonly Label renderDetails = MakeLabel("", 9, Muted);
    private readonly NumericUpDown samples = new() { Minimum = 1, Maximum = RenderSettings.MaximumSamples, Width = 78 };
    private readonly System.Windows.Forms.Timer refresh = new() { Interval = 30 };
    private readonly ConcurrentQueue<(TileResult Result, TimeSpan Received)> completed = new();
    private readonly HashSet<int> workers = [];
    private readonly Stopwatch wallClock = new();
    private readonly Dictionary<string, (TimeSpan Elapsed, string Hash)> executionResults = [];
    private readonly Dictionary<bool, (TimeSpan First, TimeSpan Last, string Hash)> deliveryResults = [];
    private readonly List<(int Id, TimeSpan Received)> orderingTiles = [];
    private Bitmap? frame;
    private CancellationTokenSource? activeRender;
    private bool reloading;
    private (TileResult[] Tiles, RenderSettings Settings)? cachedFrame;
    private int tileCount;
    private int displayed;
    private RenderSettings? lastSettings;

    private Scenario SelectedScenario => (Scenario)scenarioSelect.SelectedIndex;
    private int? TaskCap => degreeSelect.SelectedIndex == 0 ? null : int.Parse((string)degreeSelect.SelectedItem!);
    private bool CanAnalyze => cachedFrame.HasValue || reference is not null;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindowAsync(nint window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);

    public DemoWindow(Renderer renderer, string referencePath)
    {
        this.renderer = renderer;
        if (File.Exists(referencePath))
            reference = new Bitmap(referencePath);

        Text = "PLINQ Demo";
        ClientSize = new Size(1250, 750);
        MinimumSize = new Size(1030, 670);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Canvas;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10);
        comparisonFont = comparison.Font;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(24, 16, 24, 6), ColumnCount = 1, RowCount = 2
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        Controls.Add(root);

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = Padding.Empty
        };
        for (var column = 0; column < 3; column++)
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.Controls.Add(toolbar, 0, 1);

        toolbar.Controls.Add(run, 0, 0);
        var samplesLabel = MakeLabel("Samples per pixel", 11, Muted);
        samplesLabel.Anchor = AnchorStyles.Left;
        toolbar.Controls.Add(samplesLabel, 1, 0);
        samples.Value = RenderSettings.Full.Samples;
        samples.Anchor = AnchorStyles.Left;
        samples.Margin = new Padding(4, 0, 0, 0);
        toolbar.Controls.Add(samples, 2, 0);

        stopReset.Anchor = AnchorStyles.Right;
        stopReset.Margin = Padding.Empty;
        toolbar.Controls.Add(stopReset, 4, 0);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 325));
        var sidebar = Sidebar();
        body.Controls.Add(preview, 0, 0);
        body.Controls.Add(sidebar, 1, 0);
        root.Controls.Add(body, 0, 0);
        toolbar.Padding = new Padding(body.Margin.Left + preview.Margin.Left, 0,
            body.Margin.Right + sidebar.Margin.Right, 0);

        scenarioSelect.SelectedIndexChanged += (_, _) => SelectScenario();
        degreeSelect.SelectedIndexChanged += (_, _) => ShowQuery(second: !firstOption.Checked);
        foreach (var option in new[] { firstOption, secondOption })
        {
            option.CheckedChanged += (_, _) =>
            {
                if (option.Checked)
                    ShowQuery(second: option != firstOption);
            };
        }
        refresh.Tick += (_, _) => ShowProgress();
        run.Click += async (_, _) => await RunAsync(second: !firstOption.Checked);
        stopReset.Click += (_, _) => StopOrReset();
        FormClosing += (_, _) => activeRender?.Cancel();
        FormClosed += (_, _) =>
        {
            refresh.Dispose();
            frame?.Dispose();
            reference?.Dispose();
            stopButtonBold.Dispose();
            orderingTimingsFont.Dispose();
        };
        SelectScenario();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != (Keys.Control | Keys.Shift | Keys.R))
            return base.ProcessCmdKey(ref msg, keyData);

        if (!reloading)
            _ = ReloadAsync();
        return true;
    }

    private async Task ReloadAsync()
    {
        reloading = true;
        try
        {
            var source = new DirectoryInfo(AppContext.BaseDirectory);
            while (source is not null && !File.Exists(Path.Combine(source.FullName, "RenderDemo.csproj")))
                source = source.Parent;
            if (source is null)
                throw new InvalidOperationException("The demo project could not be found beside this build.");

            var reloadFolder = Path.Combine(source.FullName, "bin", "reload");
            var firstSlot = Path.Combine(reloadFolder, "first");
            var firstOutput = Path.Combine(firstSlot, "bin", "RenderDemo", "release");
            var currentOutput = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            var artifacts = currentOutput.Equals(firstOutput, StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(reloadFolder, "second")
                : firstSlot;

            var buildInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = source.FullName,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in new[]
                { "build", "RenderDemo.csproj", "-c", "Release", "--artifacts-path", artifacts, "-p:OutputType=WinExe" })
                buildInfo.ArgumentList.Add(argument);

            using var build = Process.Start(buildInfo) ?? throw new InvalidOperationException("The build could not start.");
            var stdout = build.StandardOutput.ReadToEndAsync();
            var stderr = build.StandardError.ReadToEndAsync();
            await build.WaitForExitAsync();
            var diagnostics = await Task.WhenAll(stdout, stderr);
            if (IsDisposed)
                return;
            if (build.ExitCode != 0)
                throw new InvalidOperationException(string.Join(Environment.NewLine, diagnostics
                    .SelectMany(output => output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .TakeLast(12)));

            var executable = Path.Combine(artifacts, "bin", "RenderDemo", "release", "RenderDemo.exe");
            using var replacement = Process.Start(new ProcessStartInfo(executable)
            {
                WorkingDirectory = source.FullName,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Normal
            }) ?? throw new InvalidOperationException("The rebuilt demo could not start.");

            var startup = Stopwatch.StartNew();
            while (!replacement.HasExited && startup.Elapsed < TimeSpan.FromSeconds(10))
            {
                replacement.Refresh();
                var window = replacement.MainWindowHandle;
                if (window != 0)
                {
                    ShowWindowAsync(window, ShowWindow);
                    SetForegroundWindow(window);
                    if (!IsDisposed)
                        Close();
                    return;
                }
                await Task.Delay(50);
            }
            if (!replacement.HasExited)
                replacement.Kill();
            throw new InvalidOperationException("The rebuilt demo did not open a window.");
        }
        catch (Exception exception)
        {
            if (!IsDisposed)
                MessageBox.Show(this, exception.Message, "Could not reload the demo", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            reloading = false;
        }
    }

    private Control Sidebar()
    {
        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new Padding(16, 12, 12, 12), Margin = new Padding(16, 0, 0, 0), BackColor = Panel
        };
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var content = Flow();
        content.FlowDirection = FlowDirection.TopDown;
        content.AutoScroll = true;
        content.Controls.Add(MakeLabel("Scenario", 10, Muted));
        content.Controls.Add(scenarioSelect);
        var queryOptions = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = Padding.Empty
        };
        queryOptions.Controls.AddRange([firstOption, secondOption]);
        content.Controls.Add(queryOptions);
        var degreeRow = Flow();
        degreeRow.Dock = DockStyle.None;
        degreeRow.AutoSize = true;
        degreeRow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        degreeRow.Controls.AddRange([degreeLabel, degreeSelect]);
        content.Controls.Add(degreeRow);
        query.Margin = new Padding(0, 16, 0, 15);
        content.Controls.Add(query);
        content.Controls.Add(metrics);
        comparison.MaximumSize = new Size(265, 0);
        content.Controls.Add(comparison);
        sidebar.Controls.Add(content, 0, 0);

        scenarioSelect.Margin = new Padding(0, 0, 0, 9);
        degreeSelect.Margin = new Padding(0, 3, 0, 0);
        renderDetails.Margin = new Padding(0, 8, 0, 0);
        sidebar.Controls.Add(renderDetails, 0, 1);
        return sidebar;
    }

    private void SelectScenario()
    {
        (firstOption.Text, secondOption.Text) = SelectedScenario switch
        {
            Scenario.Ordering => ("Take first 12 in any order", "Take first 12 in input order"),
            Scenario.PreviewDelivery => ("Incremental preview", "Fully buffered"),
            Scenario.PixelAnalysis => ("LINQ histogram", "PLINQ histogram"),
            _ => ("Sequential LINQ", "PLINQ")
        };
        degreeSelect.Parent!.Visible = SelectedScenario == Scenario.Execution;
        var ordering = SelectedScenario == Scenario.Ordering;
        comparison.Font = ordering ? orderingTimingsFont : comparisonFont;
        firstOption.Checked = true;
        ShowQuery(second: false);
        SetRenderControls(running: false);
        ShowReference();
    }

    private void ShowQuery(bool second)
    {
        var scenario = SelectedScenario;
        var code = scenario switch
        {
            Scenario.Execution when !second => "tiles\n  .Where(InRegion)\n  .Select(RenderTile)\n  .ToArray();",
            Scenario.Execution => "tiles\n  .AsParallel()\n  .WithCancellation(token)\n" +
                (TaskCap is int cap ? $"  .WithDegreeOfParallelism({cap})\n" : "") +
                "  .Where(InRegion)\n  .Select(RenderTile);",
            Scenario.Ordering => "tiles\n  .AsParallel()\n" + (second ? "  .AsOrdered()\n" : "") +
                "  .Take(12)\n  .Select(RenderTile);",
            Scenario.PreviewDelivery => "tiles\n  .AsParallel()\n  .WithMergeOptions(\n    ParallelMergeOptions.\n      " +
                (second ? "FullyBuffered" : "NotBuffered") + ")\n  .Select(RenderTile);",
            Scenario.PixelAnalysis when second => "cachedTiles\n  .AsParallel()\n  .Aggregate(\n    () => new int[256],\n    CountPixelsIntoBins,\n    AddBinCounts,\n    bins => bins);",
            _ => "foreach (var tile\n    in cachedTiles)\n  CountPixelsIntoBins(\n    bins, tile);"
        };
        string[] highlighted = scenario switch
        {
            Scenario.Execution when second =>
                [".AsParallel()", ".WithCancellation(", ".WithDegreeOfParallelism("],
            Scenario.Ordering when second => [".AsOrdered()"],
            Scenario.Ordering => [".Take(12)"],
            Scenario.PreviewDelivery => [second ? "FullyBuffered" : "NotBuffered"],
            Scenario.PixelAnalysis when second => [".AsParallel()", ".Aggregate(", "AddBinCounts,"],
            _ => []
        };
        query.SetCode(code, highlighted);
    }

    private void ShowReference()
    {
        orderingTiles.Clear();
        preview.ShowFrame(reference, null);
        renderDetails.Text = "";
        metrics.Text = SelectedScenario == Scenario.PixelAnalysis
            ? CanAnalyze ? "Frame ready for analysis" : "Render a full frame first"
            : "Ready to render";
        comparison.Text = "";
    }

    private void StopOrReset()
    {
        if (activeRender is not null)
        {
            activeRender.Cancel();
            refresh.Stop();
            wallClock.Stop();
            completed.Clear();
            executionResults.Clear();
            deliveryResults.Clear();
            stopReset.Enabled = false;
        }
        ShowReference();
        frame?.Dispose();
        frame = null;
        if (activeRender is not null)
            metrics.Text = "Stopping…";
    }

    private async Task RunAsync(bool second)
    {
        ShowQuery(second);
        using var cancellation = new CancellationTokenSource();
        activeRender = cancellation;
        SetRenderControls(running: true);
        try
        {
            if (SelectedScenario == Scenario.PixelAnalysis)
                await AnalyzeAsync(second, cancellation.Token);
            else
                await RenderAsync(second, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            if (!IsDisposed)
                ShowReference();
        }
        catch (Exception exception)
        {
            if (!IsDisposed)
            {
                orderingTiles.Clear();
                comparison.Text = exception.Message;
                metrics.Text = "Run failed";
            }
        }
        finally
        {
            activeRender = null;
            if (!IsDisposed)
            {
                refresh.Stop();
                wallClock.Stop();
                metrics.AutoSize = comparison.AutoSize = true;
                SetRenderControls(running: false);
            }
        }
    }

    private async Task RenderAsync(bool second, CancellationToken token)
    {
        var scenario = SelectedScenario;
        var settings = RenderSettings.Full with { Samples = (int)samples.Value };
        var cap = TaskCap;
        if (lastSettings != settings)
        {
            lastSettings = settings;
            executionResults.Clear();
            deliveryResults.Clear();
        }

        var tiles = Renderer.CreateTiles(settings);
        tileCount = scenario == Scenario.Ordering ? PrefixLength : tiles.Length;
        displayed = 0;
        workers.Clear();
        completed.Clear();
        orderingTiles.Clear();
        frame?.Dispose();
        frame = new Bitmap(settings.Width, settings.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(frame))
            graphics.Clear(Color.FromArgb(29, 42, 55));
        preview.ShowFrame(frame, settings);
        // Keep timer-driven text changes out of the scenario selector's layout.
        metrics.AutoSize = comparison.AutoSize = false;
        metrics.Size = new Size(comparison.MaximumSize.Width, metrics.Font.Height + 4);
        var comparisonLines = scenario == Scenario.Ordering ? PrefixLength + 2 : 2;
        comparison.Size = new Size(comparison.MaximumSize.Width, comparisonLines * comparison.Font.Height + 4);
        ShowRenderTime(TimeSpan.Zero);
        if (scenario == Scenario.Ordering)
            ShowOrderingTimings();
        else
            comparison.Text = $"0 / {tileCount} tiles · Workers seen: 0";
        ShowSettings(settings);
        wallClock.Restart();
        refresh.Start();

        long? firstReceivedAt = null;
        void ReceiveOrderingTile(TileResult tile)
        {
            var receivedAt = Stopwatch.GetTimestamp();
            firstReceivedAt ??= receivedAt;
            completed.Enqueue((tile, Stopwatch.GetElapsedTime(firstReceivedAt.Value, receivedAt)));
        }

        void ReceiveTile(TileResult tile) => completed.Enqueue((tile, TimeSpan.Zero));

        var result = await Task.Run(() => scenario switch
        {
            Scenario.Ordering => renderer.RenderPrefix(tiles, settings, PrefixLength,
                second, ReceiveOrderingTile, token),
            Scenario.PreviewDelivery => renderer.RenderWithMerge(tiles, settings,
                second ? ParallelMergeOptions.FullyBuffered : ParallelMergeOptions.NotBuffered,
                ReceiveTile, token),
            _ => renderer.Render(tiles, settings, second, ReceiveTile, cancellationToken: token, degree: cap)
        }, token);
        token.ThrowIfCancellationRequested();
        if (IsDisposed)
            return;
        refresh.Stop();
        ShowProgress();
        ShowRenderTime(result.Elapsed);

        if (scenario == Scenario.Ordering)
            return;

        cachedFrame = (result.Tiles, settings);
        var hash = Renderer.Fingerprint(Renderer.Assemble(result.Tiles, settings));
        if (scenario == Scenario.PreviewDelivery)
            ShowDeliveryResult(second, (result.FirstReceived!.Value, result.LastReceived!.Value, hash));
        else
            ShowExecutionResult(second, cap, (result.Elapsed, hash));
    }

    private static int TileIndex(Tile tile, RenderSettings settings)
    {
        var columns = (settings.Width + settings.TileSize - 1) / settings.TileSize;
        return tile.Y / settings.TileSize * columns + tile.X / settings.TileSize;
    }

    private void ShowOrderingTimings()
    {
        var entries = orderingTiles.Select(tile => $"{tile.Id,-4:00} {Microseconds(tile.Received),13}");
        var rows = new List<string>
        {
            $"{displayed} / {tileCount} tiles · Workers seen: {workers.Count}",
            $"{"Tile",-4} {"Received",13}"
        };
        rows.AddRange(entries);
        comparison.Text = string.Join("\n", rows);
    }

    private void ShowExecutionResult(bool parallel, int? cap, (TimeSpan Elapsed, string Hash) result)
    {
        if (parallel && cap.HasValue)
            foreach (var key in executionResults.Keys.Where(key => key.StartsWith("PLINQ cap")).ToArray())
                executionResults.Remove(key);
        var label = !parallel ? "Sequential" : cap is int limit ? $"PLINQ cap {limit}" : "PLINQ default";
        executionResults[label] = result;
        var rows = executionResults.Select(item => $"{item.Key}  {Seconds(item.Value.Elapsed)}").ToList();
        if (executionResults.Values.Any(value => value.Hash != result.Hash))
            rows.Add("Image mismatch");
        rows.Add($"Image {result.Hash}");
        comparison.Text = string.Join("\n", rows);
    }

    private void ShowDeliveryResult(bool buffered, (TimeSpan First, TimeSpan Last, string Hash) result)
    {
        deliveryResults[buffered] = result;
        var rows = new List<string> { "First / last tile received" };
        foreach (var item in deliveryResults.OrderBy(item => item.Key))
            rows.Add($"{(item.Key ? "Buffered" : "Incremental")}  {Seconds(item.Value.First)} / {Seconds(item.Value.Last)}");
        if (deliveryResults.Values.Any(value => value.Hash != result.Hash))
            rows.Add("Image mismatch");
        comparison.Text = string.Join("\n", rows);
    }

    private async Task AnalyzeAsync(bool parallel, CancellationToken token)
    {
        var cached = cachedFrame ??= ReadReferenceFrame(reference!);
        metrics.Text = "Counting cached pixels…";
        comparison.Text = "";
        ShowSettings(cached.Settings);
        var result = await Task.Run(() =>
        {
            var timer = Stopwatch.StartNew();
            var bins = Renderer.Histogram(cached.Tiles, parallel, token);
            var elapsed = timer.Elapsed;
            var matches = !parallel || bins.AsSpan().SequenceEqual(Renderer.Histogram(cached.Tiles, false, token));
            return (Bins: bins, Elapsed: elapsed, Matches: matches);
        }, token);
        token.ThrowIfCancellationRequested();
        if (IsDisposed)
            return;

        preview.ShowHistogram(result.Bins);
        metrics.Text = FormattableString.Invariant($"Time Elapsed · {result.Elapsed.TotalMilliseconds:F2} ms");
        comparison.Text = $"{result.Bins.Sum():N0} pixels · {result.Bins.Length} bins" +
            (result.Matches ? "" : "\nHistogram mismatch");
    }

    private static (TileResult[] Tiles, RenderSettings Settings) ReadReferenceFrame(Bitmap image)
    {
        var settings = RenderSettings.Full with { Width = image.Width, Height = image.Height };
        var bounds = new Rectangle(0, 0, image.Width, image.Height);
        var data = image.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var tiles = Renderer.CreateTiles(settings).Select(tile =>
            {
                var pixels = new int[tile.Width * tile.Height];
                for (var row = 0; row < tile.Height; row++)
                {
                    var offset = (tile.Y + row) * data.Stride + tile.X * sizeof(int);
                    Marshal.Copy(data.Scan0 + offset, pixels, row * tile.Width, tile.Width);
                }
                return new TileResult(tile, pixels, Worker: 0);
            }).ToArray();
            return (tiles, settings);
        }
        finally
        {
            image.UnlockBits(data);
        }
    }

    private void ShowSettings(RenderSettings settings)
    {
        var sampleUnit = settings.Samples == 1 ? "sample" : "samples";
        renderDetails.Text = $"{settings.Width} × {settings.Height} px\n" +
            $"{settings.TileSize} px tiles\n{settings.Samples} {sampleUnit} per pixel";
    }

    private void ShowProgress()
    {
        if (frame is null)
            return;

        var orderingSettings = SelectedScenario == Scenario.Ordering ? lastSettings : null;
        var changed = false;
        while (completed.TryDequeue(out var entry))
        {
            var (result, received) = entry;
            var tile = result.Bounds;
            var data = frame.LockBits(tile.Bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (var row = 0; row < tile.Height; row++)
                    Marshal.Copy(result.Pixels, row * tile.Width, data.Scan0 + row * data.Stride, tile.Width);
            }
            finally
            {
                frame.UnlockBits(data);
            }

            preview.LastTile = tile.Bounds;
            if (orderingSettings is not null)
                orderingTiles.Add((TileIndex(tile, orderingSettings), received));
            displayed++;
            workers.Add(result.Worker);
            changed = true;
        }

        ShowRenderTime(wallClock.Elapsed);
        if (changed)
        {
            if (orderingSettings is null)
                comparison.Text = $"{displayed} / {tileCount} tiles · Workers seen: {workers.Count}";
            else
                ShowOrderingTimings();
            preview.Invalidate();
        }
    }

    private void ShowRenderTime(TimeSpan elapsed) => metrics.Text = $"Time Elapsed · {Seconds(elapsed)}";

    private static string Seconds(TimeSpan elapsed) => FormattableString.Invariant($"{elapsed.TotalSeconds:F2} s");

    private static string Microseconds(TimeSpan elapsed) => FormattableString.Invariant($"{elapsed.TotalMicroseconds:0.0} μs");

    private static FlowLayoutPanel Flow() =>
        new() { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };

    private void SetRenderControls(bool running)
    {
        var analysis = SelectedScenario == Scenario.PixelAnalysis;
        run.Enabled = !running && (!analysis || CanAnalyze);
        samples.Enabled = !running && !analysis;
        scenarioSelect.Enabled = degreeSelect.Enabled = !running;
        firstOption.Parent!.Enabled = !running;
        stopReset.Enabled = running || reference is not null;
        stopReset.Font = running ? stopButtonBold : Font;
    }

    private static ComboBox Choice(int width, params string[] choices)
    {
        var box = new ComboBox
        {
            Width = width, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            BackColor = Canvas, ForeColor = Ink
        };
        box.Items.AddRange(choices);
        box.SelectedIndex = 0;
        return box;
    }

    private static Label MakeLabel(string text, int size, Color color) =>
        new() { Text = text, AutoSize = true, Font = new Font("Segoe UI", size), ForeColor = color,
            Margin = new Padding(0, 6, 12, 6) };

    private static Button MakeButton(string text)
    {
        var button = new ToolbarButton
        {
            Text = text, Size = new Size(152, 37), FlatStyle = FlatStyle.Flat,
            BackColor = Panel, ForeColor = Color.White, UseVisualStyleBackColor = false,
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(64, 82, 103);
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(31, 42, 56);
        button.FlatAppearance.MouseDownBackColor = Color.FromArgb(36, 49, 65);
        button.EnabledChanged += (_, _) => button.BackColor = button.Enabled ? Panel : DisabledButton;
        return button;
    }

    private sealed class QuerySnippet : Control
    {
        private static readonly Color Highlight = Color.FromArgb(35, 63, 71);
        private static readonly Color HighlightText = Color.FromArgb(128, 230, 214);
        private const int PaddingSize = 5;
        private string[] lines = [];
        private bool[] highlightedLines = [];
        private int LineHeight => Font.Height + 4;

        public QuerySnippet()
        {
            Width = 271;
            BackColor = Panel;
            ForeColor = Ink;
            Font = new Font("Consolas", 11);
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            DoubleBuffered = true;
        }

        public void SetCode(string code, string[] prefixes)
        {
            Text = AccessibleName = code;
            lines = code.Split('\n');
            highlightedLines = lines.Select(line =>
                prefixes.Any(prefix => line.TrimStart().StartsWith(prefix, StringComparison.Ordinal))).ToArray();
            Height = lines.Length * LineHeight;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var highlight = new SolidBrush(Highlight);
            for (var index = 0; index < lines.Length; index++)
            {
                var row = new Rectangle(0, index * LineHeight, ClientSize.Width, LineHeight);
                var highlighted = highlightedLines[index];
                if (highlighted)
                    e.Graphics.FillRectangle(highlight, row);

                var textBounds = Rectangle.FromLTRB(row.Left + PaddingSize, row.Top,
                    row.Right - PaddingSize, row.Bottom);
                TextRenderer.DrawText(e.Graphics, lines[index], Font, textBounds,
                    highlighted ? HighlightText : ForeColor,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    private sealed class SidebarRadioButton : RadioButton
    {
        public SidebarRadioButton()
        {
            AutoSize = true;
            ForeColor = Ink;
            Margin = new Padding(0, 2, 0, 0);
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled)
            {
                base.OnPaint(e);
                return;
            }

            using var background = new SolidBrush(BackColor);
            e.Graphics.FillRectangle(background, ClientRectangle);
            var state = Checked ? RadioButtonState.CheckedDisabled : RadioButtonState.UncheckedDisabled;
            var glyph = RadioButtonRenderer.GetGlyphSize(e.Graphics, state);
            RadioButtonRenderer.DrawRadioButton(e.Graphics, new Point(0, (Height - glyph.Height) / 2), state);
            var textLeft = glyph.Width + 4;
            var textBounds = new Rectangle(textLeft, 0, Width - textLeft, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, Muted,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform);
        }
    }

    private sealed class ToolbarButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Enabled)
            {
                base.OnPaint(e);
                return;
            }

            e.Graphics.Clear(BackColor);
            using var border = new Pen(FlatAppearance.BorderColor);
            e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    private sealed class Preview : Control
    {
        private Bitmap? image;
        private RenderSettings? settings;
        private int[]? histogram;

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
            histogram = null;
            LastTile = Rectangle.Empty;
            Invalidate();
        }

        public void ShowHistogram(int[] bins)
        {
            histogram = bins;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (histogram is not null)
            {
                PaintHistogram(e.Graphics, histogram);
                return;
            }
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

        private void PaintHistogram(Graphics graphics, int[] bins)
        {
            var plot = new Rectangle(52, 94, Math.Max(1, Width - 104), Math.Max(1, Height - 180));
            using var heading = new Font("Segoe UI", 19);
            TextRenderer.DrawText(graphics, "Brightness histogram", heading, new Point(50, 33), Ink);
            TextRenderer.DrawText(graphics, "Pixel count", Font, new Point(plot.Left, plot.Top - 27), Muted);
            using var axis = new Pen(Muted);
            using var bars = new SolidBrush(Accent);
            graphics.DrawLine(axis, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
            graphics.DrawLine(axis, plot.Left, plot.Top, plot.Left, plot.Bottom);
            var peak = Math.Max(1, bins.Max());
            var barWidth = (float)plot.Width / bins.Length;
            for (var index = 0; index < bins.Length; index++)
            {
                var height = (float)bins[index] * plot.Height / peak;
                graphics.FillRectangle(bars, plot.Left + index * barWidth, plot.Bottom - height,
                    barWidth, height);
            }
            TextRenderer.DrawText(graphics, "0 · dark", Font, new Point(plot.Left, plot.Bottom + 9), Muted);
            TextRenderer.DrawText(graphics, "255 · bright", Font, new Point(plot.Right - 78, plot.Bottom + 9), Muted);
        }
    }
}
