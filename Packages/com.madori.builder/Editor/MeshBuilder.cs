using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MadoriBuilder.EditorTools
{
    /// <summary>マテリアルごとにサブメッシュを分けながら形を足していく。UVはメートル単位の平面投影。</summary>
    public class MeshBuilder
    {
        private readonly List<Vector3> verts = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector2> uvs = new List<Vector2>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<List<int>> tris = new List<List<int>>();

        public bool Empty => verts.Count == 0;
        public Material[] Materials => materials.ToArray();

        private List<int> Tris(Material m)
        {
            int i = materials.IndexOf(m);
            if (i < 0)
            {
                i = materials.Count;
                materials.Add(m);
                tris.Add(new List<int>());
            }
            return tris[i];
        }

        private int Vert(Vector3 p, Vector3 n)
        {
            verts.Add(p);
            normals.Add(n);
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            uvs.Add(ay >= ax && ay >= az ? new Vector2(p.x, p.z) : ax >= az ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
            return verts.Count - 1;
        }

        /// <summary>a-b-c-dの順に一周する四角形。normal側が必ず表になる。</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) (b, d) = (d, b);
            int i = Vert(a, normal);
            Vert(b, normal); Vert(c, normal); Vert(d, normal);
            Tris(m).AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }

        private void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) (b, c) = (c, b);
            int i = Vert(a, normal);
            Vert(b, normal); Vert(c, normal);
            Tris(m).AddRange(new[] { i, i + 1, i + 2 });
        }

        /// <summary>角を面取りした箱。bevelが0なら普通の箱。</summary>
        public void Box(Material m, Vector3 center, Vector3 size, float bevel = 0f)
        {
            Vector3 h = size * 0.5f;
            float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.8f);
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3, k = (i + 2) % 3;
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 P(float sj, float sk)
                    {
                        Vector3 p = center;
                        p[i] += s * h[i]; p[j] += sj * (h[j] - b); p[k] += sk * (h[k] - b);
                        return p;
                    }
                    Vector3 n = Vector3.zero; n[i] = s;
                    Quad(m, P(-1, -1), P(1, -1), P(1, 1), P(-1, 1), n);
                    if (b <= 0f) continue;
                    for (int t = -1; t <= 1; t += 2)
                    {
                        Vector3 E(bool onI, float sk)
                        {
                            Vector3 p = center;
                            p[i] += s * (onI ? h[i] : h[i] - b);
                            p[j] += t * (onI ? h[j] - b : h[j]);
                            p[k] += sk * (h[k] - b);
                            return p;
                        }
                        Vector3 en = Vector3.zero; en[i] = s; en[j] = t;
                        Quad(m, E(true, -1), E(false, -1), E(false, 1), E(true, 1), en.normalized);
                    }
                }
            }
            if (b <= 0f) return;
            for (int c = 0; c < 8; c++)
            {
                var s = new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1);
                Vector3 inner = center + Vector3.Scale(s, h - Vector3.one * b);
                Tri(m, inner + Vector3.right * s.x * b, inner + Vector3.up * s.y * b, inner + Vector3.forward * s.z * b, s.normalized);
            }
        }

        public void Cylinder(Material m, Vector3 bottom, float height, float r0, float r1, int sides = 20)
        {
            Vector3 top = bottom + Vector3.up * height;
            float slope = (r0 - r1) / height;
            int first = verts.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 n = (d + Vector3.up * slope).normalized;
                Vert(bottom + d * r0, n);
                Vert(top + d * r1, n);
                // 平面投影では側面のUVがつぶれるので巻きつける
                uvs[verts.Count - 2] = new Vector2(a * r0, 0f);
                uvs[verts.Count - 1] = new Vector2(a * r0, height);
            }
            List<int> t = Tris(m);
            for (int i = 0; i < sides; i++)
            {
                int k = first + i * 2;
                t.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 });
            }
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                if (r1 > 0f) Tri(m, top, top + d0 * r1, top + d1 * r1, Vector3.up);
                if (r0 > 0f) Tri(m, bottom, bottom + d0 * r0, bottom + d1 * r0, Vector3.down);
            }
        }

        public void Ellipsoid(Material m, Vector3 center, Vector3 radius, int rings = 7, int sides = 12)
        {
            int first = verts.Count;
            for (int y = 0; y <= rings; y++)
            {
                float v = Mathf.PI * y / rings;
                for (int x = 0; x <= sides; x++)
                {
                    float u = Mathf.PI * 2f * x / sides;
                    var d = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                    var n = new Vector3(d.x / radius.x, d.y / radius.y, d.z / radius.z).normalized;
                    Vert(center + Vector3.Scale(d, radius), n);
                }
            }
            List<int> t = Tris(m);
            for (int y = 0; y < rings; y++)
            for (int x = 0; x < sides; x++)
            {
                int a = first + y * (sides + 1) + x, b = a + sides + 1;
                if (y > 0) t.AddRange(new[] { a, a + 1, b + 1 });
                if (y < rings - 1) t.AddRange(new[] { a, b + 1, b });
            }
        }

        public Mesh Build(string name, bool lightmapped = true)
        {
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = tris.Count;
            for (int i = 0; i < tris.Count; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            if (lightmapped) LightmapUv.Generate(mesh, TexelsPerMeter);
            return mesh;
        }

        /// <summary>ライトマップの1mあたりの画素数。展開図のすき間を決めるのに使う。生成の前に設定する。</summary>
        public static float TexelsPerMeter = 24f;
    }
}
