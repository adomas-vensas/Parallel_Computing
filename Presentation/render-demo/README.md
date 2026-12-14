# Classroom rendering demo

This Windows demo renders a simplified version of Christophe Seux’s *Classroom* with a small C# CPU ray tracer. The reference frame, live demo, and presentation visuals all use this renderer’s output. The scene uses the original camera viewpoint, selected meshes, and simplified materials and lighting.

## Present it

Double-click [run_demo.cmd](run_demo.cmd) or run the command below from `Presentation/render-demo`. Choose a scenario and a query in the right sidebar, then click **Run**.

| Scenario | What to run |
|---|---|
| **Execution** | Compare **Sequential LINQ** and **PLINQ** with the same samples. Set **Task cap** to **2** and rerun PLINQ to compare the times and image fingerprints. During an expensive run, click **Reset** to signal the cancellation token. |
| **Ordering** | Compare **Take first 12 in any order** with **Take first 12 in input order**. Both options can select the same twelve tiles in this demo. Only the ordered option guarantees that tiles 0 through 11 arrive in that order. The sidebar lists each tile and its receipt time in microseconds since the first tile arrived. |
| **Merge Options** | Compare **Incremental preview** and **Fully buffered**. The app records the first and last tile at the point where the consumer receives each result. |
| **Pixel analysis** | Select **LINQ histogram** or **PLINQ histogram**. Both use the last completed full render, or the bundled frame on a fresh launch. The PLINQ result is checked against the sequential bins. |

Use **Reset** to return to the bundled C# render between runs. The benchmark chart shows timings measured separately with live drawing turned off.

```powershell
dotnet run --project .\RenderDemo.csproj -c Release
```

The default is 640 × 360 pixels, tiles up to 32 × 32 pixels, and 10 samples per pixel. Use the same settings for both live runs. The preview only needs the .NET 8 SDK and the bundled files in `Assets`. Blender is only needed to inspect the original scene or regenerate the export.

## Measure it

From this directory, run the benchmark with the live window closed. This runs three repetitions at one sample per pixel and at ten samples per pixel. It times the render query through `ToArray()`, compares the final buffers, and reports medians. To tune the live run on another laptop, change the sample count in the app and use that value as the last benchmark argument.

```powershell
dotnet run --project .\RenderDemo.csproj -c Release -- --benchmark 3 10
```

To save the finished C# render as an image:

```powershell
dotnet run --project .\RenderDemo.csproj -c Release -- --snapshot classroom-render.png 10
```

## Rehearsal results

The [benchmark chart](benchmark.png) shows medians of three runs per mode on the rehearsal machine, which exposed six logical processors on an Intel Core Ultra 7 165H and ran .NET 8.0.25.

| Samples per pixel | Sequential LINQ | PLINQ | Speedup |
|---|---:|---:|---:|
| 1 | 1,497 ms | 379 ms | 3.95× |
| 10 | 13,053 ms | 2,534 ms | 5.15× |

Within each row, the complete images matched pixel for pixel in all runs. The preview itself also passed a run in each mode with progress updates visible.

## Scene files

- `Assets/classroom.obj` and `Assets/classroom.mtl` contain the exported meshes and simplified palette. `Assets/camera.json` contains the original camera transform and field of view.
- `Assets/classroom-render.png` is the bundled snapshot at 10 samples per pixel. Use `--snapshot Assets/classroom-render.png 10` with the command above to regenerate it. *Classroom* by Christophe Seux is listed as CC0 on the [official Blender demo page](https://www.blender.org/download/demo-files/#cycles).
- Download the original scene from the [official Blender archive](https://download.blender.org/demo/test/classroom.zip). Extract it with its `assets` and `textures` folders alongside `classroom.blend`.

To regenerate the export, run the bundled Python script through Blender in background mode. Substitute the absolute paths for Blender and the extracted scene.

```powershell
& 'C:\path\to\blender.exe' --background --factory-startup --disable-autoexec 'C:\path\to\classroom.blend' --python-exit-code 1 --python .\export_classroom.py -- .\Assets
```
