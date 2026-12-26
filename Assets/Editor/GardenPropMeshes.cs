using System.Collections.Generic;
using UnityEngine;

/// <summary>Mesh construction for reusable authored scenery. Each mesh carries UVs and smooth normals.</summary>
internal static class GardenPropMeshes
{
    internal static Mesh Lathe(string name, Vector2[] profile, int sides = 64)
    {
        int stride = sides + 1;
        var vertices = new Vector3[profile.Length * stride];
        var normals = new Vector3[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[(profile.Length - 1) * sides * 6];
        for (int ring = 0; ring < profile.Length; ring++)
        {
            Vector2 tangent = profile[Mathf.Min(ring + 1, profile.Length - 1)] - profile[Mathf.Max(0, ring - 1)];
            for (int i = 0; i <= sides; i++)
            {
                float angle = i / (float)sides * Mathf.PI * 2;
                Vector3 radial = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                int vertex = ring * stride + i;
                vertices[vertex] = radial * profile[ring].x + Vector3.up * profile[ring].y;
                normals[vertex] = (radial * tangent.y - Vector3.up * tangent.x).normalized;
                uv[vertex] = new Vector2(i / (float)sides, ring / (float)(profile.Length - 1));
                if (ring == profile.Length - 1 || i == sides) continue;
                int t = (ring * sides + i) * 6;
                Quad(triangles, t, vertex, vertex + stride, vertex + stride + 1, vertex + 1);
            }
        }
        return MeshOf(name, vertices, normals, uv, triangles);
    }

    internal static Mesh Tube(string name, Vector3[] centers, float[] radii, int sides)
    {
        int stride = sides + 1;
        var vertices = new Vector3[centers.Length * stride];
        var normals = new Vector3[vertices.Length];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[(centers.Length - 1) * sides * 6];
        for (int ring = 0; ring < centers.Length; ring++)
        {
            Vector3 forward = (centers[Mathf.Min(ring + 1, centers.Length - 1)] -
                centers[Mathf.Max(ring - 1, 0)]).normalized;
            Vector3 across = Vector3.Cross(forward, Vector3.forward).normalized;
            if (across.sqrMagnitude < .1f) across = Vector3.Cross(forward, Vector3.up).normalized;
            Vector3 across2 = Vector3.Cross(across, forward).normalized;
            for (int i = 0; i <= sides; i++)
            {
                float angle = i / (float)sides * Mathf.PI * 2;
                Vector3 normal = across * Mathf.Cos(angle) + across2 * Mathf.Sin(angle);
                int vertex = ring * stride + i;
                vertices[vertex] = centers[ring] + normal * radii[ring];
                normals[vertex] = normal;
                uv[vertex] = new Vector2(i / (float)sides, ring / (float)(centers.Length - 1));
                if (ring == centers.Length - 1 || i == sides) continue;
                int t = (ring * sides + i) * 6;
                Quad(triangles, t, vertex, vertex + stride, vertex + stride + 1, vertex + 1);
            }
        }
        return MeshOf(name, vertices, normals, uv, triangles);
    }

    internal static Mesh RoundedBox()
    {
        const float bevel = .075f;
        float[] stations = { -.5f, -.486f, -.451f, -.425f, .425f, .451f, .486f, .5f };
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up,
            Vector3.down, Vector3.forward, Vector3.back };
        var vertices = new List<Vector3>();
        var vertexNormals = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();

        foreach (Vector3 face in normals)
        {
            Vector3 right = Vector3.Cross(Mathf.Abs(face.y) > .5f ? Vector3.forward : Vector3.up, face).normalized;
            Vector3 up = Vector3.Cross(face, right);
            int start = vertices.Count;
            for (int row = 0; row < stations.Length; row++)
            for (int col = 0; col < stations.Length; col++)
            {
                float a = stations[col], b = stations[row];
                Vector3 facePoint = face * .5f + right * a + up * b;
                Vector3 core = new(Mathf.Clamp(facePoint.x, -.5f + bevel, .5f - bevel),
                    Mathf.Clamp(facePoint.y, -.5f + bevel, .5f - bevel),
                    Mathf.Clamp(facePoint.z, -.5f + bevel, .5f - bevel));
                Vector3 normal = (facePoint - core).normalized;
                vertices.Add(core + normal * bevel);
                vertexNormals.Add(normal);
                uv.Add(new Vector2(a + .5f, b + .5f));
                if (row == stations.Length - 1 || col == stations.Length - 1) continue;
                int v = start + row * stations.Length + col;
                triangles.AddRange(new[] { v, v + 1, v + stations.Length,
                    v + 1, v + stations.Length + 1, v + stations.Length });
            }
        }
        return MeshOf("Rounded cabinet stock", vertices.ToArray(), vertexNormals.ToArray(), uv.ToArray(),
            triangles.ToArray());
    }

    internal static Mesh BroadLeaves()
    {
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        const int steps = 9;
        for (int blade = 0; blade < 13; blade++)
        {
            Quaternion turn = Quaternion.Euler(0, blade * 137.508f, 0);
            float length = .40f + (blade * 13 % 9) * .033f;
            float height = .38f + (blade * 17 % 7) * .055f;
            int offset = vertices.Count;
            for (int row = 0; row <= steps; row++)
            {
                float t = row / (float)steps;
                float belly = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), .85f);
                for (int col = -2; col <= 2; col++)
                {
                    float width = col * .059f * belly;
                    float y = height * (.91f * t + Mathf.Sin(t * Mathf.PI) * .45f)
                        - Mathf.Abs(col) * .026f * belly;
                    vertices.Add(turn * new Vector3(width, y, length * Mathf.Pow(t, 1.45f)));
                    uv.Add(new Vector2((col + 2) * .25f, t));
                }
            }
            for (int row = 0; row < steps; row++)
            for (int col = 0; col < 4; col++)
            {
                int v = offset + row * 5 + col;
                triangles.AddRange(new[] { v, v + 5, v + 1, v + 1, v + 5, v + 6 });
            }
        }
        var mesh = new Mesh { name = "Curved leaves with raised midribs", vertices = vertices.ToArray(),
            uv = uv.ToArray(), triangles = triangles.ToArray() };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void Quad(int[] indices, int offset, int a, int b, int c, int d)
    {
        indices[offset] = a; indices[offset + 1] = b; indices[offset + 2] = c;
        indices[offset + 3] = a; indices[offset + 4] = c; indices[offset + 5] = d;
    }

    private static Mesh MeshOf(string name, Vector3[] vertices, Vector3[] normals, Vector2[] uv, int[] triangles)
    {
        var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = triangles };
        mesh.RecalculateBounds();
        return mesh;
    }
}
