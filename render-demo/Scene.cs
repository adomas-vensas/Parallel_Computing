using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace RenderDemo;

internal readonly record struct Ray(Vector3 Origin, Vector3 Direction)
{
    public Vector3 InverseDirection { get; } = Vector3.One / Direction;
}

internal readonly record struct Bounds(Vector3 Min, Vector3 Max)
{
    public static Bounds Empty => new(new(float.PositiveInfinity), new(float.NegativeInfinity));
    public Bounds Include(Vector3 point) => new(Vector3.Min(Min, point), Vector3.Max(Max, point));

    public bool Intersects(in Ray ray, float nearest)
    {
        var toMin = (Min - ray.Origin) * ray.InverseDirection;
        var toMax = (Max - ray.Origin) * ray.InverseDirection;
        var near = Vector3.Min(toMin, toMax);
        var far = Vector3.Max(toMin, toMax);
        return MathF.Max(0, MathF.Max(near.X, MathF.Max(near.Y, near.Z))) <=
            MathF.Min(nearest, MathF.Min(far.X, MathF.Min(far.Y, far.Z)));
    }
}

internal readonly record struct Triangle(Vector3 Start, Vector3 Edge1, Vector3 Edge2, Vector3 Color)
{
    public Vector3 Center => Start + (Edge1 + Edge2) / 3;
    public Vector3 Normal { get; } = Vector3.Normalize(Vector3.Cross(Edge1, Edge2));

    public Bounds Expand(Bounds bounds) =>
        bounds.Include(Start).Include(Start + Edge1).Include(Start + Edge2);

    public bool Hit(in Ray ray, float nearest, out float distance)
    {
        distance = 0;
        var cross = Vector3.Cross(ray.Direction, Edge2);
        var determinant = Vector3.Dot(Edge1, cross);
        if (MathF.Abs(determinant) < 1e-8f)
            return false;

        var offset = ray.Origin - Start;
        var inverse = 1 / determinant;
        var u = inverse * Vector3.Dot(offset, cross);
        if (u < 0 || u > 1)
            return false;

        var otherCross = Vector3.Cross(offset, Edge1);
        var v = inverse * Vector3.Dot(ray.Direction, otherCross);
        if (v < 0 || u + v > 1)
            return false;

        distance = inverse * Vector3.Dot(Edge2, otherCross);
        return distance > 0.0001f && distance < nearest;
    }
}

internal sealed record CameraData(float[] Position, float[] Forward, float[] Up,
    float HorizontalFov, float CenterX, float CenterY);

internal sealed class Scene
{
    private readonly record struct Node(Bounds Bounds, int Left, int Right, int Start, int Count);

    private readonly Triangle[] triangles;
    private readonly List<Node> nodes = [];
    private readonly Vector3 forward;
    private readonly Vector3 right;
    private readonly Vector3 up;
    private readonly float horizontalScale;
    private readonly float centerX;
    private readonly float centerY;

    public Vector3 CameraPosition { get; }
    public Vector3 LightPosition { get; }
    public int TriangleCount => triangles.Length;

    private Scene(Triangle[] triangles, CameraData camera)
    {
        this.triangles = triangles;
        CameraPosition = new Vector3(camera.Position);
        forward = Vector3.Normalize(new Vector3(camera.Forward));
        right = Vector3.Normalize(Vector3.Cross(forward, new Vector3(camera.Up)));
        up = Vector3.Cross(right, forward);
        horizontalScale = MathF.Tan(camera.HorizontalFov / 2);
        centerX = camera.CenterX;
        centerY = camera.CenterY;
        LightPosition = CameraPosition + forward * 2.8f - right * 1.2f + up * 1.5f;
        Build(0, triangles.Length);
    }

    public static Scene Load(string directory)
    {
        var vertices = new List<Vector3>();
        var polygons = new List<Triangle>();
        var color = new Vector3(0.55f);
        foreach (var line in File.ReadLines(Path.Combine(directory, "classroom.obj")))
        {
            if (line.Length < 3 || (!line.StartsWith("v ") && !line.StartsWith("f ") &&
                !line.StartsWith("usemtl rgb_")))
                continue;

            if (line.StartsWith("usemtl rgb_"))
            {
                var rgb = line[11..].Split('_');
                color = new Vector3(int.Parse(rgb[0]), int.Parse(rgb[1]), int.Parse(rgb[2])) / 255;
                continue;
            }

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts[0] == "v")
            {
                vertices.Add(new Vector3(Number(parts[1]), Number(parts[2]), Number(parts[3])));
                continue;
            }

            var a = vertices[int.Parse(parts[1]) - 1];
            var b = vertices[int.Parse(parts[2]) - 1] - a;
            var c = vertices[int.Parse(parts[3]) - 1] - a;
            if (Vector3.Cross(b, c).LengthSquared() > 1e-14f)
                polygons.Add(new Triangle(a, b, c, color));
        }

        if (polygons.Count == 0)
            throw new InvalidDataException("The Classroom mesh contains no triangles.");

        var camera = JsonSerializer.Deserialize<CameraData>(
            File.ReadAllText(Path.Combine(directory, "camera.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("The Classroom camera data is missing.");

        return new Scene(polygons.ToArray(), camera);
    }

    private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

    public Ray CameraRay(float x, float y, int width, int height)
    {
        var angleX = centerX + (2 * x / width - 1) * horizontalScale;
        var angleY = centerY + (1 - 2 * y / height) * horizontalScale * height / width;
        return new Ray(CameraPosition, Vector3.Normalize(forward + right * angleX + up * angleY));
    }

    public Vector3 Trace(in Ray ray)
    {
        var distance = float.PositiveInfinity;
        var index = -1;
        FindNearest(0, ray, ref distance, ref index);
        if (index < 0)
            return new Vector3(0.17f, 0.24f, 0.34f);

        ref readonly var triangle = ref triangles[index];
        var point = ray.Origin + ray.Direction * distance;
        var normal = Vector3.Dot(triangle.Normal, ray.Direction) > 0 ? -triangle.Normal : triangle.Normal;
        var toLight = LightPosition - point;
        var lightDistance = toLight.Length();
        var lightDirection = toLight / lightDistance;
        var direct = MathF.Max(0, Vector3.Dot(normal, lightDirection));
        var illumination = 0.31f + 0.12f * MathF.Max(0, normal.Z);
        if (direct > 0)
        {
            var shadow = new Ray(point + normal * 0.003f, lightDirection);
            var blocked = -1;
            FindNearest(0, shadow, ref lightDistance, ref blocked);
            illumination += (blocked < 0 ? 0.85f : 0.11f) * direct;
        }

        var ambient = new Vector3(0.015f, 0.024f, 0.032f);
        return Vector3.Min(Vector3.One, triangle.Color * illumination + ambient);
    }

    private int Build(int start, int count)
    {
        var bounds = Bounds.Empty;
        var centers = Bounds.Empty;
        for (var i = start; i < start + count; i++)
        {
            bounds = triangles[i].Expand(bounds);
            centers = centers.Include(triangles[i].Center);
        }

        bounds = new Bounds(bounds.Min - new Vector3(0.0001f), bounds.Max + new Vector3(0.0001f));
        var node = nodes.Count;
        nodes.Add(default);
        if (count <= 8)
        {
            nodes[node] = new Node(bounds, -1, -1, start, count);
            return node;
        }

        var span = centers.Max - centers.Min;
        var axis = span.X >= span.Y && span.X >= span.Z ? 0 : span.Y >= span.Z ? 1 : 2;
        Array.Sort(triangles, start, count, Comparer<Triangle>.Create(
            (a, b) => a.Center[axis].CompareTo(b.Center[axis])));
        var firstCount = count / 2;
        var left = Build(start, firstCount);
        var right = Build(start + firstCount, count - firstCount);
        nodes[node] = new Node(bounds, left, right, 0, 0);
        return node;
    }

    private void FindNearest(int nodeIndex, in Ray ray, ref float nearest, ref int result)
    {
        var node = nodes[nodeIndex];
        if (!node.Bounds.Intersects(ray, nearest))
            return;

        if (node.Count == 0)
        {
            FindNearest(node.Left, ray, ref nearest, ref result);
            FindNearest(node.Right, ray, ref nearest, ref result);
            return;
        }

        for (var i = node.Start; i < node.Start + node.Count; i++)
        {
            if (!triangles[i].Hit(ray, nearest, out var distance))
                continue;
            nearest = distance;
            result = i;
        }
    }
}
