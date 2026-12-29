using System.Numerics;
using Ssit.CrossX2.Framework.Content;
using Ssit.CrossX2.Framework.Graphics;
using Ssit.CrossX2.Framework.IoC;

namespace Ssit.CrossX2.Framework.Games.Particles;

/// <summary>
/// Particles in a 3D world (Y goes up). They fly in an arc, land on the ground, lie there for a while and shrink away. All of them
/// have the same texture and blending, so they are drawn with one draw call; particles that look different need their own system.
/// </summary>
public class ParticleSystem3D : IDisposable
{
    public class Parameters
    {
        /// <summary>
        /// Texture with two rows of frames. The upper row has the particles in the air, flying to the right, the lower one the
        /// same particles on the ground.
        /// </summary>
        public required string TexturePath { get; init; }

        /// <summary>
        /// Number of frames in each row. Every particle gets a random one.
        /// </summary>
        public int FrameCount { get; init; } = 1;

        /// <summary>
        /// When there are this many particles, new ones replace the existing ones.
        /// </summary>
        public required int MaxParticles { get; init; }

        /// <summary>
        /// How fast particles in the air speed up downwards, in world units per second squared.
        /// </summary>
        public float Gravity { get; init; } = 9.81f;

        /// <summary>
        /// Length of a particle divided by its width.
        /// </summary>
        public float AspectRatio { get; init; } = 1f;

        /// <summary>
        /// How fast particles in the air turn over in random directions, in radians per second. Null for particles that point where
        /// they fly.
        /// </summary>
        public (float Min, float Max)? Tumble { get; init; }

        /// <summary>
        /// Part of the speed a particle keeps when it bounces off the ground, less than 1. It stays on the ground when it gets too
        /// slow, at 0 at once.
        /// </summary>
        public float Bounciness { get; init; }

        /// <summary>
        /// How much longer a moving particle is, as the time (in seconds) it needs to fly that far. Tumbling ones don't get longer.
        /// </summary>
        public float StretchTime { get; init; } = 0.03f;

        /// <summary>
        /// Height of the ground (Y) at the given X and Z, or null where there is no ground: particles are removed there.
        /// </summary>
        public required Func<float, float, float?> GetGroundHeight { get; init; }

        /// <summary>
        /// Called with the position and the size of every particle that stays on the ground, e.g. to leave a mark there.
        /// </summary>
        public Action<Vector3, float> OnLanded { get; init; }

        public BlendMode BlendMode { get; init; } = BlendMode.AlphaBlend;

        /// <summary>
        /// False for particles that shine themselves, like sparks: light and shadows don't change them.
        /// </summary>
        public bool IsLit { get; init; } = true;
    }

    private struct Particle
    {
        public Vector3 Position;
        // In the air only.
        public Vector3 Velocity;
        // Direction of the length, a unit vector. In the air only when the particles tumble.
        public Vector3 Axis;
        // Tumbling only: the axis turns around it, a unit vector.
        public Vector3 TumbleAxis;
        public float TumbleSpeed;
        // On the ground only.
        public Vector3 GroundNormal;
        public RgbaColor Color;
        public float Size;
        // To the end of the flight or, on the ground, of the particle.
        public float TimeLeft;
        public float GroundTime;
        public int Frame;
        public bool IsOnGround;
    }

    private const int VerticesPerParticle = 6;

    /// <summary>
    /// The transparent corners of the particles must not be drawn, because they would hide what is behind them.
    /// </summary>
    private const float AlphaCutoff = 0.1f;

    /// <summary>
    /// Particles on the ground are this much above it, so the ground doesn't cover parts of them.
    /// </summary>
    private const float GroundOffset = 0.02f;

    /// <summary>
    /// Distance between the points in which the slope of the ground is measured.
    /// </summary>
    private const float SlopeStep = 0.1f;

    /// <summary>
    /// A particle shrinks to nothing in the last part of its time (seconds).
    /// </summary>
    private const float ShrinkTime = 0.3f;

    /// <summary>
    /// Particles that would bounce slower than this (world units per second) stay on the ground.
    /// </summary>
    private const float MinBounceSpeed = 0.5f;

    private readonly Parameters _parameters;
    private readonly ResourceHandle<ITexture> _texture;
    private readonly IVertexBuffer _vertexBuffer;

    // The first Count elements are used, in no particular order.
    private readonly Particle[] _particles;
    private readonly VertexPcnt[] _vertices;
    private int _nextReplaced;

    /// <summary>
    /// Number of particles that exist now.
    /// </summary>
    public int Count { get; private set; }

    public ParticleSystem3D(Parameters parameters, IContentManager contentManager, IIoCContainer container)
    {
        _parameters = parameters;
        _texture = contentManager.Get<ITexture>(parameters.TexturePath);

        _particles = new Particle[parameters.MaxParticles];
        _vertices = new VertexPcnt[parameters.MaxParticles * VerticesPerParticle];
        _vertexBuffer = container.IoCConstruct<IVertexBuffer>(new CreateVertexBufferParameters
        {
            Count = _vertices.Length,
            Components = VertexPcnt.Components,
            IsDynamic = true
        });
    }

    /// <summary>
    /// Throws out new particles.
    /// </summary>
    /// <param name="burst">Number and look of the particles.</param>
    /// <param name="position">Where all of them start.</param>
    /// <param name="direction">Where they fly, a unit vector.</param>
    public void Emit(ParticleBurst3D burst, Vector3 position, Vector3 direction)
    {
        for (var i = 0; i < burst.Count; i++)
        {
            var turn = Matrix4x4.CreateRotationY(GetRandom((-burst.Spread, burst.Spread)));
            var velocity = Vector3.TransformNormal(direction, turn) * GetRandom(burst.Speed);
            var axis = GetRandomDirection();

            Add() = new Particle
            {
                Position = position,
                Velocity = velocity + Vector3.UnitY * GetRandom(burst.UpSpeed),
                Color = burst.Color,
                Size = GetRandom(burst.Size),
                Axis = axis,
                TumbleAxis = Vector3.Normalize(Vector3.Cross(axis, GetRandomDirection())),
                TumbleSpeed = GetRandom(_parameters.Tumble ?? default),
                TimeLeft = burst.AirTime is { } airTime ? GetRandom(airTime) : float.PositiveInfinity,
                GroundTime = GetRandom(burst.GroundTime),
                Frame = Random.Shared.Next(_parameters.FrameCount)
            };
        }
    }

    /// <summary>
    /// Moves the particles. Call it once per frame, when the game is not paused.
    /// </summary>
    public void Update(float dt)
    {
        for (var i = 0; i < Count;)
        {
            if (Update(ref _particles[i], dt))
            {
                i++;
                continue;
            }

            // The last one takes the free place.
            _particles[i] = _particles[--Count];
        }
    }

    /// <summary>
    /// Draws the particles in 3D mode. They are transparent at the edges, so draw them after the opaque scene.
    /// </summary>
    /// <param name="renderer">Renderer to draw with.</param>
    /// <param name="cameraPosition">Particles in the air always face it.</param>
    public void Render(IRenderer renderer, Vector3 cameraPosition)
    {
        // They cast no shadows, and in the glow pass they would only darken what is behind them.
        if (Count == 0 || renderer.RenderStateProvider.ShadowPass || renderer.CurrentPass == RenderPass.Glow) return;

        for (var i = 0; i < Count; i++)
        {
            AddVertices(_particles[i], cameraPosition, _vertices.AsSpan(i * VerticesPerParticle, VerticesPerParticle));
        }

        var vertexCount = Count * VerticesPerParticle;
        _vertexBuffer.SetData(_vertices, vertexCount);

        var isLightingEnabled = renderer.LightingManager.LightingEnabled;

        renderer.LightingManager.EnableLighting(isLightingEnabled && _parameters.IsLit);
        renderer.StateManager.SaveState();
        renderer.StateManager.SetBlendMode(_parameters.BlendMode);
        renderer.StateManager.SetAlphaCutoff(AlphaCutoff);
        renderer.StateManager.SetTextureFilter(TextureFilter.Linear);
        renderer.StateManager.SetShadowMode(_parameters.IsLit ? ShadowMode.Receive : ShadowMode.None);
        renderer.PrimitiveRenderer.RenderVertices(PrimitiveType.Triangles, _vertexBuffer, 0, vertexCount, _texture.Resource);
        renderer.StateManager.RestoreState();
        renderer.LightingManager.EnableLighting(isLightingEnabled);
    }

    public void Dispose()
    {
        _vertexBuffer?.Dispose();
        _texture?.Dispose();
    }

    /// <summary>
    /// Place for a new particle. When all are taken, it is the place of an existing one.
    /// </summary>
    private ref Particle Add()
    {
        if (Count < _particles.Length) return ref _particles[Count++];

        _nextReplaced = (_nextReplaced + 1) % _particles.Length;
        return ref _particles[_nextReplaced];
    }

    /// <returns>False when the particle has to be removed.</returns>
    private bool Update(ref Particle particle, float dt)
    {
        particle.TimeLeft -= dt;
        if (particle.TimeLeft <= 0) return false;
        if (particle.IsOnGround) return true;

        particle.Velocity.Y -= _parameters.Gravity * dt;
        particle.Position += particle.Velocity * dt;
        particle.Axis = Vector3.Transform(particle.Axis, Quaternion.CreateFromAxisAngle(particle.TumbleAxis, particle.TumbleSpeed * dt));

        if (_parameters.GetGroundHeight(particle.Position.X, particle.Position.Z) is not { } groundHeight) return false;
        if (particle.Position.Y > groundHeight) return true;

        particle.Position.Y = groundHeight;
        var normal = GetGroundNormal(particle.Position);
        var bounceSpeed = -Vector3.Dot(particle.Velocity, normal) * _parameters.Bounciness;

        if (bounceSpeed > MinBounceSpeed)
        {
            particle.Velocity = Vector3.Reflect(particle.Velocity, normal) * _parameters.Bounciness;
            return true;
        }

        particle.IsOnGround = true;
        particle.GroundNormal = normal;
        particle.TimeLeft = particle.GroundTime;
        _parameters.OnLanded?.Invoke(particle.Position, particle.Size);

        // It falls over on its side. One that stands exactly upright falls in any direction.
        var lyingAxis = particle.Axis - normal * Vector3.Dot(particle.Axis, normal);
        particle.Axis = Vector3.Normalize(lyingAxis.LengthSquared() > 0.0001f ? lyingAxis : Vector3.Cross(normal, Vector3.UnitX));

        return particle.TimeLeft > 0;
    }

    private Vector3 GetGroundNormal(Vector3 position)
    {
        // Next to the edge of the ground only one of the two points can be missing.
        var nextX = _parameters.GetGroundHeight(position.X + SlopeStep, position.Z) ?? position.Y;
        var nextZ = _parameters.GetGroundHeight(position.X, position.Z + SlopeStep) ?? position.Y;

        return Vector3.Normalize(new Vector3(position.Y - nextX, SlopeStep, position.Y - nextZ));
    }

    private void AddVertices(in Particle particle, Vector3 cameraPosition, Span<VertexPcnt> vertices)
    {
        var center = particle.Position;
        var size = particle.Size * MathF.Min(particle.TimeLeft / ShrinkTime, 1);
        var length = size * _parameters.AspectRatio;

        // The quad lies in the plane of forward and side, its front is where facing points to.
        Vector3 forward, facing;

        if (particle.IsOnGround)
        {
            facing = particle.GroundNormal;
            center += facing * GroundOffset;
            forward = particle.Axis;
        }
        else
        {
            facing = Vector3.Normalize(cameraPosition - center);

            var isTumbling = _parameters.Tumble.HasValue;
            var direction = isTumbling ? particle.Axis : particle.Velocity;

            // The part of it the camera sees.
            var visible = direction - facing * Vector3.Dot(direction, facing);
            var visibleLength = visible.Length();

            forward = visibleLength > 0.001f ? visible / visibleLength : Vector3.Normalize(Vector3.Cross(facing, Vector3.UnitX));
            // Seen from its end, a tumbling particle is as long as it is wide.
            length = isTumbling ? MathF.Max(size, length * visibleLength) : length + visibleLength * _parameters.StretchTime;
        }

        var side = Vector3.Cross(facing, forward) * (size / 2);
        forward *= length / 2;

        var left = (float)particle.Frame / _parameters.FrameCount;
        var right = (particle.Frame + 1f) / _parameters.FrameCount;
        var top = particle.IsOnGround ? 0.5f : 0f;
        var bottom = top + 0.5f;

        // In the air it is lit like flat ground, so its brightness doesn't depend on the camera.
        var normal = particle.IsOnGround ? particle.GroundNormal : Vector3.UnitY;

        var backRight = new VertexPcnt(center - forward - side, particle.Color, normal, new Vector2(left, bottom));
        var frontRight = new VertexPcnt(center + forward - side, particle.Color, normal, new Vector2(right, bottom));
        var frontLeft = new VertexPcnt(center + forward + side, particle.Color, normal, new Vector2(right, top));
        var backLeft = new VertexPcnt(center - forward + side, particle.Color, normal, new Vector2(left, top));

        // Counter-clockwise when viewed from the front.
        vertices[0] = backRight;
        vertices[1] = frontRight;
        vertices[2] = frontLeft;
        vertices[3] = backRight;
        vertices[4] = frontLeft;
        vertices[5] = backLeft;
    }

    /// <summary>
    /// A unit vector, every direction is equally likely.
    /// </summary>
    private static Vector3 GetRandomDirection()
    {
        var y = GetRandom((-1, 1));
        var (sin, cos) = MathF.SinCos(GetRandom((0, MathF.Tau)));
        var radius = MathF.Sqrt(1 - y * y);

        return new Vector3(cos * radius, y, sin * radius);
    }

    private static float GetRandom((float Min, float Max) range) => float.Lerp(range.Min, range.Max, Random.Shared.NextSingle());
}
