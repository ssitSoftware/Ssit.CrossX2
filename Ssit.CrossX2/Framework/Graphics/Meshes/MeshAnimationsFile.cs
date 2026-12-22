using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Ssit.CrossX2.Framework.Graphics.Meshes.Animation;
using Ssit.CrossX2.Framework.IO;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Sidecar file that replaces the animation sequences of a mesh: <c>Name.animations.txt</c> next to <c>Name.x</c>
/// (or <c>Name.glb</c>, <c>Name.gltf</c>). Each line cuts one named sequence out of the mesh's animation timeline:
/// <code>
/// 000 - 072  walk
/// 072 - 120  strafe left
/// fps 60        (optional: playback frame rate)
/// </code>
/// Ranges are inclusive frame numbers; a name is the rest of the line and may contain spaces. Blank lines and
/// comments (<c>#</c>, <c>//</c>) are ignored.
/// <para>
/// .x files: frames are the key time units of the file, so the ranges always cut where the numbers say. The optional
/// <c>fps</c> line sets how many of those frames play per second (the sequences are re-timed); without it the file's
/// AnimTicksPerSecond (or the inferred rate, 30 for frame-numbered keys) is kept.
/// glTF files are timed in seconds: frame N is at N / fps seconds (fps 30 by default) and playback stays real-time.
/// </para>
/// The source timeline is the mesh's first animation (exporters often put all clips into one, e.g. "Anim-1").
/// </summary>
internal static partial class MeshAnimationsFile
{
    private const string Extension = ".animations.txt";
    private const double DefaultFramesPerSecond = 30;

    private sealed record Range(string Name, double Start, double End, int Line);

    [GeneratedRegex(@"^(?<start>\d+(?:\.\d+)?)\s*-\s*(?<end>\d+(?:\.\d+)?)\s+(?<name>\S.*?)\s*$")]
    private static partial Regex RangeLine();

    [GeneratedRegex(@"^fps\s*[:=]?\s*(?<fps>\d+(?:\.\d+)?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FpsLine();

    /// <summary>
    /// Path of the sidecar file of a mesh: the mesh path with its extension replaced by ".animations.txt".
    /// </summary>
    public static string GetPath(string meshPath)
    {
        meshPath = meshPath.TrimEnd('!');

        var slash = meshPath.LastIndexOf('/');
        var dot = meshPath.LastIndexOf('.');

        return (dot > slash ? meshPath[..dot] : meshPath) + Extension;
    }

    /// <summary>
    /// Replaces the mesh's animations with the sequences of its sidecar file, when there is one.
    /// </summary>
    /// <exception cref="InvalidDataException">The sidecar file is malformed, or the mesh has no animation to cut.</exception>
    public static void TryApply(Mesh mesh, string meshPath, IFilesProvider filesProvider)
    {
        var path = GetPath(meshPath);

        if (!filesProvider.FileExists(path))
            return;

        string text;
        using (var reader = new StreamReader(filesProvider.Open(path)))
        {
            text = reader.ReadToEnd();
        }

        var (ranges, fps) = Parse(text, path);

        if (mesh.Animations.Count == 0)
            throw new InvalidDataException($"'{path}': the mesh has no animation to cut sequences from.");

        // Key-unit formats (.x): locate the frames in key units, then re-time them to play at fps.
        // Seconds-based formats (glTF): frame N is at N / fps seconds, timing unchanged.
        var keyRate = mesh.AnimationFramesPerSecond;
        var playbackRate = fps ?? keyRate ?? DefaultFramesPerSecond;
        var locateRate = keyRate ?? playbackRate;
        var timeScale = keyRate is { } k ? (float)(k / playbackRate) : 1f;

        mesh.ReplaceAnimations(Split(mesh.Animations[0], ranges, locateRate, timeScale));
    }

    private static (List<Range> Ranges, double? Fps) Parse(string text, string path)
    {
        var ranges = new List<Range>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        double? fps = null;

        var lines = text.Split('\n');

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();

            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//"))
                continue;

            if (FpsLine().Match(line) is { Success: true } fpsMatch)
            {
                fps = double.Parse(fpsMatch.Groups["fps"].Value, CultureInfo.InvariantCulture);

                if (fps <= 0)
                    throw new InvalidDataException($"'{path}' line {i + 1}: fps must be positive.");
                continue;
            }

            var match = RangeLine().Match(line);

            if (!match.Success)
                throw new InvalidDataException($"'{path}' line {i + 1}: expected 'start - end name', found '{line}'.");

            var start = double.Parse(match.Groups["start"].Value, CultureInfo.InvariantCulture);
            var end = double.Parse(match.Groups["end"].Value, CultureInfo.InvariantCulture);
            var name = match.Groups["name"].Value;

            if (end < start)
                throw new InvalidDataException($"'{path}' line {i + 1}: sequence '{name}' ends ({end}) before it starts ({start}).");

            if (!names.Add(name))
                throw new InvalidDataException($"'{path}' line {i + 1}: sequence '{name}' is defined twice.");

            ranges.Add(new Range(name, start, end, i + 1));
        }

        if (ranges.Count == 0)
            throw new InvalidDataException($"'{path}': no sequences defined.");

        return (ranges, fps);
    }

    private static MeshAnimation[] Split(MeshAnimation source, List<Range> ranges, double locateRate, float timeScale) =>
        ranges.Select(r => new MeshAnimation(r.Name,
                source.Channels.Select(c => Slice(c, (float)(r.Start / locateRate), (float)(r.End / locateRate), timeScale)).ToArray()))
            .ToArray();

    /// <summary>
    /// Keys of <paramref name="channel"/> between <paramref name="from"/> and <paramref name="to"/> seconds, shifted to
    /// start at 0 and multiplied by <paramref name="timeScale"/> (playback rate change). The range ends are sampled,
    /// so the sequence starts and ends exactly on its frames.
    /// </summary>
    private static MeshAnimationChannel Slice(MeshAnimationChannel channel, float from, float to, float timeScale)
    {
        var times = new List<float> { 0f };
        var values = new List<Vector4> { channel.Sample(from) };

        if (to > from)
        {
            // Cubic spline keys carry tangents that no longer fit a cut range: the slice keeps their values, linearly.
            var cubic = channel.Interpolation == MeshAnimationInterpolation.CubicSpline;

            for (var k = 0; k < channel.Times.Count; k++)
            {
                var time = channel.Times[k];

                if (time <= from || time >= to)
                    continue;

                times.Add((time - from) * timeScale);
                values.Add(cubic ? channel.Values[k * 3 + 1] : channel.Values[k]);
            }

            times.Add((to - from) * timeScale);
            values.Add(channel.Sample(to));
        }

        var interpolation = channel.Interpolation == MeshAnimationInterpolation.Step
            ? MeshAnimationInterpolation.Step
            : MeshAnimationInterpolation.Linear;

        return new MeshAnimationChannel(channel.NodeIndex, channel.Path, interpolation, times.ToArray(), values.ToArray());
    }
}
