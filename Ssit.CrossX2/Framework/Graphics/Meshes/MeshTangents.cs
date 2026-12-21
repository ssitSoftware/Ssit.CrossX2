using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Result of <see cref="MeshTangents.Generate"/>: vertices with tangents and the triangle list that indexes them.
/// Vertices can be split (see <see cref="MeshTangents.Generate"/>), so per-vertex data kept next to the vertices
/// (e.g. <see cref="VertexSkin"/>) has to be remapped with <see cref="Remap{T}"/>.
/// </summary>
/// <param name="Vertices">Vertices with tangents.</param>
/// <param name="Indices">Triangle list indices into <paramref name="Vertices"/>.</param>
/// <param name="SourceVertices">For every vertex in <paramref name="Vertices"/>, the index of the input vertex it was made from.</param>
public sealed record MeshTangentsResult(VertexPcntt[] Vertices, uint[] Indices, int[] SourceVertices)
{
    /// <summary>
    /// Remaps per-vertex data of the input vertices to the output vertices.
    /// </summary>
    public T[] Remap<T>(IReadOnlyList<T> perInputVertex)
    {
        ArgumentNullException.ThrowIfNull(perInputVertex);

        var result = new T[SourceVertices.Length];

        for (var i = 0; i < result.Length; i++)
            result[i] = perInputVertex[SourceVertices[i]];

        return result;
    }
}

/// <summary>
/// Calculates tangent frames for normal mapping (<see cref="VertexPcntt"/>).
/// <para>
/// Convention (same as glTF): the tangent points along +U, the bitangent <c>cross(normal, tangent.xyz) * tangent.w</c>
/// points up in the texture image (towards decreasing V, texture coordinates have a top-left origin). Normal maps are
/// expected in the OpenGL convention (green = up); DirectX-style maps (green = down) need their green channel inverted.
/// </para>
/// </summary>
public static class MeshTangents
{
    private const float Epsilon = 1e-12f;

    /// <summary>
    /// Calculates per-vertex tangents of a triangle list from its positions, normals and texture coordinates.
    /// <para>
    /// Face tangents (direction of +U on the triangle) are accumulated per vertex weighted by the corner angle and
    /// orthogonalized against the vertex normal. A vertex shared by triangles with opposite texture-space handedness
    /// (mirrored UVs, typical on symmetric models) is split, so each copy gets a consistent tangent frame; the
    /// result can therefore have more vertices than the input. Vertices no triangle uses are dropped. Triangles with
    /// degenerate texture coordinates don't contribute; a vertex without any tangent gets an arbitrary one
    /// perpendicular to its normal.
    /// </para>
    /// </summary>
    /// <param name="vertices">Vertices without tangents.</param>
    /// <param name="indices">Triangle list, three indices per triangle, counter-clockwise front faces.</param>
    public static MeshTangentsResult Generate(IReadOnlyList<VertexPcnt> vertices, IReadOnlyList<uint> indices)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);

        if (indices.Count % 3 != 0)
            throw new ArgumentException("Indices must be a triangle list (a multiple of 3).", nameof(indices));

        var triangleCount = indices.Count / 3;
        var faceTangents = new Vector3[triangleCount];
        var faceSigns = new sbyte[triangleCount];

        // Texture-space handedness each vertex is used with: bit 1 = right-handed (+1), bit 2 = left-handed (-1).
        var usedSigns = new byte[vertices.Count];

        for (var f = 0; f < triangleCount; f++)
        {
            var i0 = (int)indices[f * 3];
            var i1 = (int)indices[f * 3 + 1];
            var i2 = (int)indices[f * 3 + 2];

            if ((uint)i0 >= (uint)vertices.Count || (uint)i1 >= (uint)vertices.Count || (uint)i2 >= (uint)vertices.Count)
                throw new ArgumentException($"Triangle {f} indexes a vertex out of range of {vertices.Count} vertices.", nameof(indices));

            var v0 = vertices[i0];
            var v1 = vertices[i1];
            var v2 = vertices[i2];

            var e1 = v1.Position - v0.Position;
            var e2 = v2.Position - v0.Position;
            var d1 = v1.TexCoordinates - v0.TexCoordinates;
            var d2 = v2.TexCoordinates - v0.TexCoordinates;

            var det = d1.X * d2.Y - d2.X * d1.Y;

            if (MathF.Abs(det) < Epsilon || !float.IsFinite(det))
                continue;

            var r = 1f / det;
            var dPdu = (e1 * d2.Y - e2 * d1.Y) * r;
            var dPdv = (e2 * d1.X - e1 * d2.X) * r;

            if (dPdu.LengthSquared() < Epsilon || !float.IsFinite(dPdu.LengthSquared()))
                continue;

            // Face normal from the counter-clockwise winding; the bitangent is "up" in the image = -dP/dv.
            var faceNormal = Vector3.Cross(e1, e2);
            var sign = Vector3.Dot(Vector3.Cross(faceNormal, dPdu), -dPdv) < 0f ? -1 : 1;

            faceTangents[f] = Vector3.Normalize(dPdu);
            faceSigns[f] = (sbyte)sign;

            var bit = (byte)(sign > 0 ? 1 : 2);
            usedSigns[i0] |= bit;
            usedSigns[i1] |= bit;
            usedSigns[i2] |= bit;
        }

        var outputIndices = new uint[indices.Count];
        var sources = new List<int>(vertices.Count);
        var signs = new List<sbyte>(vertices.Count);
        var accumulated = new List<Vector3>(vertices.Count);

        // Output vertex per (input vertex, handedness).
        var positive = new int[vertices.Count];
        var negative = new int[vertices.Count];
        Array.Fill(positive, -1);
        Array.Fill(negative, -1);

        for (var f = 0; f < triangleCount; f++)
        {
            for (var k = 0; k < 3; k++)
            {
                var source = (int)indices[f * 3 + k];

                // Triangles without a tangent join the frame the vertex already uses (right-handed when free).
                var sign = faceSigns[f] != 0 ? faceSigns[f] : (usedSigns[source] & 1) != 0 || usedSigns[source] == 0 ? (sbyte)1 : (sbyte)-1;

                var map = sign > 0 ? positive : negative;

                if (map[source] < 0)
                {
                    map[source] = sources.Count;
                    sources.Add(source);
                    signs.Add(sign);
                    accumulated.Add(Vector3.Zero);
                }

                var target = map[source];
                outputIndices[f * 3 + k] = (uint)target;

                if (faceSigns[f] == 0)
                    continue;

                var p = vertices[source].Position;
                var a = vertices[(int)indices[f * 3 + (k + 1) % 3]].Position - p;
                var b = vertices[(int)indices[f * 3 + (k + 2) % 3]].Position - p;

                accumulated[target] += faceTangents[f] * CornerAngle(a, b);
            }
        }

        var output = new VertexPcntt[sources.Count];

        for (var i = 0; i < output.Length; i++)
        {
            var input = vertices[sources[i]];
            var normal = NormalizeOr(input.Normal, Vector3.UnitY);
            var tangent = OrthogonalTangent(normal, accumulated[i]);

            output[i] = new VertexPcntt(input.Position, input.Color, input.Normal, new Vector4(tangent, signs[i]), input.TexCoordinates);
        }

        return new MeshTangentsResult(output, outputIndices, sources.ToArray());
    }

    /// <summary>
    /// Combines vertices with tangents that come with the mesh (e.g. glTF TANGENT: xyz + handedness in w).
    /// The tangents are orthogonalized against the normals and normalized, w is snapped to +1 / -1.
    /// </summary>
    public static VertexPcntt[] Combine(IReadOnlyList<VertexPcnt> vertices, IReadOnlyList<Vector4> tangents)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(tangents);

        if (vertices.Count != tangents.Count)
            throw new ArgumentException($"{vertices.Count} vertices but {tangents.Count} tangents.", nameof(tangents));

        var result = new VertexPcntt[vertices.Count];

        for (var i = 0; i < result.Length; i++)
        {
            var v = vertices[i];
            var t = tangents[i];
            var normal = NormalizeOr(v.Normal, Vector3.UnitY);
            var tangent = OrthogonalTangent(normal, new Vector3(t.X, t.Y, t.Z));

            result[i] = new VertexPcntt(v.Position, v.Color, v.Normal, new Vector4(tangent, t.W < 0f ? -1f : 1f), v.TexCoordinates);
        }

        return result;
    }

    private static float CornerAngle(Vector3 a, Vector3 b)
    {
        var lengths = MathF.Sqrt(a.LengthSquared() * b.LengthSquared());

        if (lengths < Epsilon)
            return 0f;

        return MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / lengths, -1f, 1f));
    }

    private static Vector3 OrthogonalTangent(Vector3 normal, Vector3 tangent)
    {
        var t = tangent - normal * Vector3.Dot(normal, tangent);

        if (t.LengthSquared() > Epsilon && float.IsFinite(t.LengthSquared()))
            return Vector3.Normalize(t);

        // No usable tangent: any direction in the surface plane.
        var axis = MathF.Abs(normal.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
        return Vector3.Normalize(axis - normal * Vector3.Dot(normal, axis));
    }

    private static Vector3 NormalizeOr(Vector3 v, Vector3 fallback)
    {
        var lengthSq = v.LengthSquared();
        return lengthSq > Epsilon && float.IsFinite(lengthSq) ? v / MathF.Sqrt(lengthSq) : fallback;
    }
}
