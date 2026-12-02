# Classroom rendering demo

This Windows demo renders geometry exported from Christophe Seux’s *Classroom* scene with a small C# CPU ray tracer. The reference view shows the published Blender frame. The live render uses the original viewpoint, selected meshes, and simplified materials and lighting.

## Present it

1. Double-click `Run Demo.cmd`, or run the command below. The preview opens on the published frame.
2. Select **Run sequential** and watch the tiles appear. The outline marks the most recently displayed tile.
3. Select **Run PLINQ** with the same sample count. The window shows the elapsed times and a fingerprint for the final pixel buffer. The command-line benchmark checks the two buffers pixel by pixel.
4. Reveal the separate benchmark chart when the speech calls for measured performance. The preview timings include progress reporting and are useful for the live comparison.

Use **Stop / reset** at any time during a run to cancel it and return to the reference frame. After a run, the same button clears the results and resets the preview.

```powershell
dotnet run --project .\RenderDemo.csproj -c Release
```

The default is 640 × 360 pixels, 32-pixel tiles, and 10 samples per pixel. Use the same settings for both live runs. The preview only needs the .NET 8 SDK and the bundled files in `Assets`. Blender is only needed to inspect the original scene or regenerate the export.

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

The [benchmark chart](benchmark.png) shows medians of three runs per mode on this machine, which exposed six logical processors on an Intel Core Ultra 7 165H and ran .NET 8.0.25.

| Samples per pixel | Sequential LINQ | PLINQ | Speedup |
|---|---:|---:|---:|
| 1 | 1,497 ms | 379 ms | 3.95× |
| 10 | 13,053 ms | 2,534 ms | 5.15× |

Within each row, the complete images matched pixel for pixel in all runs. The preview itself also passed a run in each mode with progress updates visible.

## Scene files

- `Assets/classroom.obj` and `Assets/classroom.mtl` contain the exported meshes and simplified palette. `Assets/camera.json` contains the original camera transform and field of view.
- `Assets/classroom-reference.png` is the published reference image. *Classroom* by Christophe Seux is listed as CC0 on the [official Blender demo page](https://www.blender.org/download/demo-files/#cycles). The bundled image is from the [Wikimedia Commons file page](https://commons.wikimedia.org/wiki/File:Blender_render_(Blender_classroom_demo).png).
- The original download is available locally at `.local/classroom.zip` and from the [official Blender archive](https://download.blender.org/demo/test/classroom.zip). Extract it with its `assets` and `textures` folders alongside `classroom.blend`.

To regenerate the export, run the bundled Python script through Blender in background mode. Substitute the absolute paths for Blender and the extracted scene.

```powershell
& 'C:\path\to\blender.exe' --background --factory-startup --disable-autoexec 'C:\path\to\classroom.blend' --python-exit-code 1 --python .\export_classroom.py -- .\Assets
```
