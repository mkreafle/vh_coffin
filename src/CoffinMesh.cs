using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>
    /// The coffin's shape, in metres: a six-sided box lying along X, widest at the shoulders.
    /// Everything is made of convex prisms with flat faces.
    /// </summary>
    internal static class CoffinMesh
    {
        private const float BodyHeight = 0.5f;
        private const float Board = 0.05f;
        private const float LidOverhang = 0.03f;

        // Heights within the lid: slab, raised panel, then the cross on top of it.
        private const float SlabTop = 0.05f;
        private const float PanelTop = 0.085f;
        private const float CrossTop = 0.105f;

        internal const float LidTop = BodyHeight + PanelTop;

        // Leaning against the long side, one edge on the rim and the other on the ground.
        internal static readonly Vector3 OpenLidPosition = new Vector3(0f, 0.28f, 0.76f);
        internal static readonly Quaternion OpenLidRotation = Quaternion.Euler(36f, 0f, 0f);
        internal static readonly Vector3 ClosedLidPosition = new Vector3(0f, BodyHeight, 0f);

        // Outline seen from above, as (x, z), in order around the edge.
        private static readonly Vector2[] Outline =
        {
            new Vector2(-1.00f, -0.24f), new Vector2(-0.45f, -0.40f), new Vector2(1.00f, -0.22f),
            new Vector2(1.00f, 0.22f), new Vector2(-0.45f, 0.40f), new Vector2(-1.00f, 0.24f),
        };

        internal static Mesh Body()
        {
            Builder b = new Builder();
            Vector2[] inner = Inset(Board);
            b.Prism(inner, 0f, Board);
            for (int i = 0; i < Outline.Length; i++)
            {
                int j = (i + 1) % Outline.Length;
                b.Prism(new[] { Outline[i], Outline[j], inner[j], inner[i] }, 0f, BodyHeight);
            }
            return b.ToMesh("coffin_body");
        }

        /// <summary>The lid, with its underside at y = 0.</summary>
        internal static Mesh Lid()
        {
            Builder b = new Builder();
            b.Prism(Inset(-LidOverhang), 0f, SlabTop);
            b.Prism(Inset(0.05f), SlabTop, PanelTop);
            b.Prism(Box(-0.75f, 0.70f, -0.045f, 0.045f), PanelTop, CrossTop);
            b.Prism(Box(-0.47f, -0.38f, -0.25f, -0.045f), PanelTop, CrossTop);
            b.Prism(Box(-0.47f, -0.38f, 0.045f, 0.25f), PanelTop, CrossTop);
            return b.ToMesh("coffin_lid");
        }

        /// <summary>One solid convex shape for collision.</summary>
        internal static Mesh Hull()
        {
            Builder b = new Builder();
            b.Prism(Outline, 0f, LidTop);
            return b.ToMesh("coffin_hull");
        }

        private static Vector2[] Box(float x0, float x1, float z0, float z1)
        {
            return new[] { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x1, z1), new Vector2(x0, z1) };
        }

        /// <summary>The outline with every side moved inwards by a distance (outwards if negative).</summary>
        private static Vector2[] Inset(float distance)
        {
            int n = Outline.Length;
            Vector2[] result = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 before = (Outline[i] - Outline[(i + n - 1) % n]).normalized;
                Vector2 after = (Outline[(i + 1) % n] - Outline[i]).normalized;
                Vector2 normalBefore = new Vector2(-before.y, before.x);
                Vector2 normalAfter = new Vector2(-after.y, after.x);
                Vector2 miter = (normalBefore + normalAfter).normalized;
                result[i] = Outline[i] + miter * (distance / Vector2.Dot(miter, normalAfter));
            }
            return result;
        }

        private sealed class Builder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<int> _triangles = new List<int>();

            internal void Prism(Vector2[] outline, float bottom, float top)
            {
                Vector3[] low = outline.Select(p => new Vector3(p.x, bottom, p.y)).ToArray();
                Vector3[] high = outline.Select(p => new Vector3(p.x, top, p.y)).ToArray();
                Vector3 centre = low.Concat(high).Aggregate(Vector3.zero, (a, v) => a + v) / (2 * outline.Length);

                Face(high, centre);
                Face(low, centre);
                for (int i = 0; i < outline.Length; i++)
                {
                    int j = (i + 1) % outline.Length;
                    Face(new[] { low[i], low[j], high[j], high[i] }, centre);
                }
            }

            /// <summary>Adds one flat convex face, turned to point away from the prism's centre.</summary>
            private void Face(Vector3[] corners, Vector3 centre)
            {
                Vector3 normal = Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).normalized;
                if (Vector3.Dot(normal, corners[0] - centre) < 0f)
                {
                    corners = corners.Reverse().ToArray();
                    normal = -normal;
                }

                // Run the grain along the coffin, or across it on faces that point along X.
                Vector3 grain = Mathf.Abs(normal.x) > 0.9f ? Vector3.forward : Vector3.right;
                grain = Vector3.ProjectOnPlane(grain, normal).normalized;
                Vector3 across = Vector3.Cross(normal, grain);

                int first = _vertices.Count;
                foreach (Vector3 corner in corners)
                {
                    _vertices.Add(corner);
                    _normals.Add(normal);
                    // Same scale as vanilla planks: one texture per 2 m of grain and 0.5 m of width.
                    _uvs.Add(new Vector2(Vector3.Dot(corner, grain) / 2f, Vector3.Dot(corner, across) / 0.5f));
                }
                for (int i = 1; i < corners.Length - 1; i++)
                {
                    _triangles.Add(first);
                    _triangles.Add(first + i);
                    _triangles.Add(first + i + 1);
                }
            }

            internal Mesh ToMesh(string name)
            {
                Mesh mesh = new Mesh { name = name };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
