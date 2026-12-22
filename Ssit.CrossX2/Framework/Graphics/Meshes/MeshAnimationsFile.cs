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
///
/// events:       (optional: the lines below are events)
/// 000: footstep
/// 036: footstep
/// </code>
/// Ranges are inclusive frame numbers; a name is the rest of the line and may contain spaces. Blank lines and
/// comments (<c>#</c>, <c>//</c>) are ignored.
/// <para>
/// Events use the same frame numbers as the ranges and belong to every sequence that contains their frame. A frame
/// where one sequence ends and another starts (072 above) counts only for the one that starts there. They are raised
/// through <see cref="IMeshAnimator.IHandler.OnEvent"/>.
/// </para>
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
    private const string EventsHeader = "events:";
    private const double DefaultFramesPerSecond = 30;

    private sealed record Range(string Name, double Start, double End, int Line);

    private sealed record FrameEvent(string Name, double Frame, int Line);

    [GeneratedRegex(@"^(?<start>\d+(?:\.\d+)?)\s*-\s*(?<end>\d+(?:\.\d+)?)\s+(?<name>\S.*?)\s*$")]
    private static partial Regex RangeLine();

    [GeneratedRegex(@"^fps\s*[:=]?\s*(?<fps>\d+(?:\.\d+)?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex FpsLine();

    [GeneratedRegex(@"^(?<frame>\d+(?:\.\d+)?)\s*:\s*(?<name>\S.*?)\s*$")]
    private static partial Regex EventLine();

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

        var (ranges, events, fps) = Parse(text, path);

        if (mesh.Animations.Count == 0)
            throw new InvalidDataException($"'{path}': the mesh has no animation to cut sequences from.");

        // Key-unit formats (.x): locate the frames in key units, then re-time them to play at fps.
        // Seconds-based formats (glTF): frame N is at N / fps seconds, timing unchanged.
        var keyRate = mesh.AnimationFramesPerSecond;
        var playbackRate = fps ?? keyRate ?? DefaultFramesPerSecond;
        var locateRate = keyRate ?? playbackRate;
        var timeScale = keyRate is { } k ? (float)(k / playbackRate) : 1f;

        mesh.ReplaceAnimations(Split(mesh.Animations[0], ranges, events, locateRate, timeScale));
    }

    private static (List<Range> Ranges, List<FrameEvent> Events, double? Fps) Parse(string text, string path)
    {
        var ranges = new List<Range>();
        var events = new List<FrameEvent>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var isEventsSection = false;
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

            if (line.Equals(EventsHeader, StringComparison.OrdinalIgnoreCase))
            {
                isEventsSection = true;
                continue;
            }

            if (isEventsSection)
            {
                events.Add(ParseEvent(line, path, i + 1));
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

        foreach (var frameEvent in events)
        {
            if (!ranges.Any(r => frameEvent.Frame >= r.Start && frameEvent.Frame <= r.End))
                throw new InvalidDataException(
                    $"'{path}' line {frameEvent.Line}: event '{frameEvent.Name}' at frame {frameEvent.Frame} is outside of all sequences.");
        }

        return (ranges, events, fps);
    }

    private static FrameEvent ParseEvent(string line, string path, int lineNumber)
    {
        var match = EventLine().Match(line);

        if (!match.Success)
            throw new InvalidDataException($"'{path}' line {lineNumber}: expected 'frame: event name', found '{line}'.");

        var frame = double.Parse(match.Groups["frame"].Value, CultureInfo.InvariantCulture);
        return new FrameEvent(match.Groups["name"].Value, frame, lineNumber);
    }

    private static MeshAnimation[] Split(MeshAnimation source, List<Range> ranges, List<FrameEvent> events, double locateRate, float timeScale) =>
        ranges.Select(r =>
        {
            var from = (float)(r.Start / locateRate);
            var to = (float)(r.End / locateRate);

            return new MeshAnimation(r.Name,
                source.Channels.Select(c => Slice(c, from, to, timeScale)).ToArray(),
                events.Where(e => ContainsEvent(r, e, ranges))
                    .Select(e => new MeshAnimationEvent(e.Name, ((float)(e.Frame / locateRate) - from) * timeScale)));
        }).ToArray();

    /// <summary>
    /// True when the event belongs to the range. The end frame counts only when no other range starts there: with
    /// ranges like 160-190 and 190-220 an event at 190 marks the start of the second one, not the end of the first.
    /// </summary>
    private static bool ContainsEvent(Range range, FrameEvent frameEvent, List<Range> ranges)
    {
        var frame = frameEvent.Frame;

        if (frame == range.End && frame != range.Start)
            return !ranges.Any(r => r.Start == frame);

        return frame >= range.Start && frame <= range.End;
    }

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
