using Ssit.CrossX2.Framework.Graphics.Meshes.DirectX;
using Ssit.CrossX2.Framework.Graphics.Meshes.Gltf;
using Ssit.CrossX2.Framework.IO;
using Ssit.CrossX2.Framework.IoC;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Content loader for <see cref="Mesh"/>: picks the format from the file content - DirectX .x ("xof " header),
/// binary glTF ("glTF" header) or glTF JSON - and applies a <c>Name.animations.txt</c> sidecar file (see <see cref="MeshAnimationsFile"/>).
/// </summary>
internal static class MeshFileLoader
{
    public static Mesh Load(string path, IFilesProvider filesProvider, IIoCContainer container)
    {
        path = path.TrimEnd('!');

        byte[] data;
        using (var stream = filesProvider.Open(path))
        {
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            data = buffer.ToArray();
        }

        var mesh = XFileTokenizer.IsXFile(data)
            ? XFileMeshLoader.Load(data, path, filesProvider, container)
            : GltfMeshLoader.Load(data, path, filesProvider, container);

        try
        {
            // Name.animations.txt next to the mesh replaces its sequences.
            MeshAnimationsFile.TryApply(mesh, path, filesProvider);
        }
        catch
        {
            mesh.Dispose();
            throw;
        }

        return mesh;
    }
}
