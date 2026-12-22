using System.Numerics;

namespace Ssit.CrossX2.Framework.Graphics.Meshes;

/// <summary>
/// Plays the animations (sequences) of a <see cref="Mesh"/> - the 3D counterpart of <c>SpriteInstance</c>.
/// Create it through the IoC container with <see cref="CreateMeshAnimatorParameters"/>, call <see cref="Update"/>
/// every frame and draw it with <see cref="MeshRenderingExtensions.DrawMesh(IRenderer, IMeshAnimator, Matrix4x4)"/>.
/// <para>
/// The animator never draws by itself. It only computes the pose: <see cref="GetSkinMatrices"/> and
/// <see cref="GetNodeTransform"/> are plain matrices that the primitive renderer (or any other consumer,
/// e.g. attaching a weapon to a hand) can use.
/// </para>
/// <para>
/// The animator does not own the mesh: keep the mesh (its resource handle) alive while the animator is used.
/// </para>
/// </summary>
public interface IMeshAnimator
{
    /// <summary>
    /// Receives animator notifications.
    /// </summary>
    public interface IHandler
    {
        /// <summary>
        /// Called when the current sequence reaches its end (or its start when playing backwards).
        /// A looping sequence then starts over unless the handler switches to another sequence.
        /// </summary>
        void OnSequenceFinished(IMeshAnimator animator, string sequenceName)
        {
        }

        /// <summary>
        /// Called from <see cref="Update"/> for every event of the current sequence (<see cref="Animation.MeshAnimation.Events"/>)
        /// that the playback passes, in playback order. An event on the first frame is raised by the first update after
        /// the sequence is set, and again each time it loops.
        /// </summary>
        void OnEvent(IMeshAnimator animator, string eventName)
        {
        }
    }

    /// <summary>
    /// Animated mesh.
    /// </summary>
    Mesh Mesh { get; }

    /// <summary>
    /// Textures the mesh is drawn with, one per slot of <see cref="Mesh.Textures"/> (<see cref="MeshPart.TextureIndex"/>
    /// indexes it): the mesh's embedded textures or the ones passed in <see cref="CreateMeshAnimatorParameters.Textures"/>.
    /// Empty for a mesh without textures.
    /// </summary>
    IReadOnlyList<ITexture> Textures { get; }

    /// <summary>
    /// Names of the sequences the mesh has (its animations), in file order.
    /// </summary>
    IReadOnlyList<string> Sequences { get; }

    /// <summary>
    /// Name of the playing sequence; empty when none is set (the mesh is in its rest pose).
    /// </summary>
    string CurrentSequence { get; }

    /// <summary>
    /// Position in the current sequence in seconds. Set it to continue a sequence from a remembered position;
    /// the value is clamped to the sequence. Setting it raises no events: the playback goes on as if it had just reached
    /// that position, so an event exactly there counts as already raised.
    /// </summary>
    float Time { get; set; }

    /// <summary>
    /// Length of the current sequence in seconds; 0 when none is set.
    /// </summary>
    float Duration { get; }

    /// <summary>
    /// Playback speed multiplier; 1 by default, negative values play backwards.
    /// </summary>
    float Speed { get; set; }

    /// <summary>
    /// True (default) to repeat the sequence; false to stop on its last frame.
    /// </summary>
    bool Loop { get; set; }

    /// <summary>
    /// True when a non-looping sequence reached its end.
    /// </summary>
    bool IsFinished { get; }

    /// <summary>
    /// Cross-fade time in seconds used when <see cref="SetSequence"/> switches to another sequence; 0 (default) switches at once.
    /// </summary>
    float BlendDuration { get; set; }

    /// <summary>
    /// Notification receiver, may be null.
    /// </summary>
    IHandler Handler { get; set; }

    /// <summary>
    /// Plays the sequence with the given name. Setting the playing sequence again keeps its position
    /// unless <paramref name="resetPosition"/> is true. Null or empty returns the mesh to its rest pose.
    /// </summary>
    /// <exception cref="ArgumentException">The mesh has no sequence with this name.</exception>
    void SetSequence(string sequenceName, bool resetPosition = false);

    /// <summary>
    /// Advances the animation by <paramref name="dt"/> seconds (scaled by <see cref="Speed"/>) and notifies
    /// <see cref="Handler"/> about the events and sequence ends passed on the way.
    /// </summary>
    void Update(float dt);

    /// <summary>
    /// Joint matrices of a skin (index into <see cref="Mesh.Skins"/>) for the current pose, one per joint:
    /// each maps a rest-pose vertex in model space to its posed position in model space.
    /// Pass them to <see cref="Renderers.IPrimitiveRenderer.RenderSkinnedMesh"/>. The span is valid until the next
    /// <see cref="Update"/> or <see cref="SetSequence"/>.
    /// </summary>
    ReadOnlySpan<Matrix4x4> GetSkinMatrices(int skinIndex);

    /// <summary>
    /// Transform of a node (index into <see cref="Mesh.Nodes"/>) in model space for the current pose.
    /// Rigid parts use it to follow their node; it can also attach objects to a joint.
    /// </summary>
    Matrix4x4 GetNodeTransform(int nodeIndex);
}
