using System.Numerics;
using Ssit.CrossX2.Framework.Audio;
using Ssit.CrossX2.Framework.Games2D.Template;
using Ssit.CrossX2.Framework.Input;
using Ssit.CrossX2.Framework.IoC;
using Ssit.CrossX2.Framework.Log;
using Ssit.CrossX2.Framework.Utils;

namespace Ssit.CrossX2.Framework.Games2D.Logic;

internal class Camera(IGameTemplate template, IInputMappings inputMappings, IIoCContainer container): ICamera, ISoundListener
{
    /// <summary>How often a shake picks a new offset (per second) - stable steps instead of a per-frame jitter.</summary>
    private const float ShakeRate = 30f;

    private Vector2 _lookAt;

    // Shake: max offset (map units) and the time left; the current offset and the time to the next one.
    private float _shakeAmplitude;
    private float _shakeTimeLeft;
    private float _shakeStepTimeLeft;
    private Vector2 _shakeOffset;

    private IPositionObject _primaryTarget;
    private Vector2 _primaryOffset;
    private float _primaryFollowFactor;
    
    private IPositionObject _temporaryTarget;
    private Vector2 _temporaryOffset;
    private float _temporaryReturnTime;
    private float _temporaryFollowFactor;

    private readonly ILogger _logger = container.IoCConstruct<ILogger>(nameof(Camera));
    
    private IPositionObject PositionObject => _temporaryTarget ?? _primaryTarget;
    private Vector2 BaseOffset => _temporaryTarget != null ? _temporaryOffset : _primaryOffset;
    private Vector2 StickOffset => _temporaryTarget != null ? Vector2.Zero : _cameraMove * 6;
    private float FollowFactor => _temporaryTarget != null ? _temporaryFollowFactor : _primaryFollowFactor;
    
    private Action _onTemporaryTargetFocused;

    /// <summary>Where the camera looks, with the current shake offset (<see cref="Shake"/>).</summary>
    public Vector2 LookAt => GetLookAt() + _shakeOffset;

    private RectangleF? _visibleBounds;

    /// <summary>
    /// Set by the game instance on every render. Until the first frame is rendered it is approximated
    /// from the template target size centered at <see cref="LookAt"/>.
    /// </summary>
    public RectangleF VisibleBounds
    {
        get
        {
            if (_visibleBounds.HasValue)
                return _visibleBounds.Value;

            var size = new Vector2(template.TargetSize.Width, template.TargetSize.Height) / template.TileSize;
            var lookAt = LookAt;
            return new RectangleF(lookAt.X - size.X / 2, lookAt.Y - size.Y / 2, size.X, size.Y);
        }
        internal set => _visibleBounds = value;
    }

    private readonly List<Vector2> _lastTargetPositions = new();
    private Vector2 _cameraMove;
    
    // The sound listener doesn't shake.
    public Vector2 Position => GetLookAt();
    public float MaxDistance => VisibleArea * 2;
    public float PanDistance { get; } = (float)template.TargetSize.Width / template.TileSize / 2;
    public float VisibleArea { get; set; } = MathF.Max(template.TargetSize.Width, template.TargetSize.Height) / template.TileSize;

    private int? _cameraWindowWidth;
    private int? _cameraWindowHeight;

    private Vector2? _mapSize;
    private Vector2 _viewSize;

    // Render pixels per map unit and the slowest parallax layer speed per axis (SetPixelGrid). 0 = not rendered yet.
    private float _pixelsPerUnit;
    private Vector2 _slowestLayerSpeed = Vector2.One;

    /// <summary>
    /// Lowest speed (render pixels per second) at which the slowest parallax layer moves on the screen while the camera
    /// eases into its target. The camera never moves slower than that (it reaches the target at a steady pace instead of
    /// crawling towards it), so at a low render scale the far layers keep stepping evenly rather than one lone pixel
    /// every now and then. With a 0.25 layer and 15 px/s the main layer moves 60 px/s (1 px a frame at 60 FPS).
    /// 0 turns it off.
    /// </summary>
    public float MinParallaxPixelSpeed { get; set; } = 15f;

    /// <summary>
    /// Distance (render pixels) under which the camera stops easing towards its target. Closer than that it either
    /// snaps onto the target (when it keeps moving the same way, so a slowly moving player stays on the same screen
    /// pixel) or holds still (when the target turns back - no bouncing around the target point). Once the target has
    /// stood still for <see cref="SettleTime"/> the camera snaps onto it and stays there until the target moves
    /// farther than this distance. 0 turns it off.
    /// </summary>
    public float MinFollowPixelDistance { get; set; } = 1f;

    /// <summary>
    /// Radial dead zone of the camera stick (0-1). The raw stick value is never exactly 0 at rest, and each 1 %
    /// of deflection moves the target by 0.06 tile (about 1 px), so without it the camera keeps chasing the
    /// stick noise around the player and the parallax layers twitch with it.
    /// </summary>
    public float StickDeadZone { get; set; } = 0.2f;

    /// <summary>How long (seconds) the target has to stand still before the camera settles on it.</summary>
    private const float SettleTime = 0.1f;

    /// <summary>A target moving less than this part of <see cref="MinFollowPixelDistance"/> counts as standing still.</summary>
    private const float StillTolerance = 0.25f;

    /// <summary>Per-axis state of the final approach (<see cref="ApproachAxis"/>).</summary>
    private struct AxisApproach
    {
        /// <summary>Stopped on the target - held until the target leaves the minimal follow distance.</summary>
        public bool Settled;

        /// <summary>Sign of the last camera move on this axis (0 = none yet).</summary>
        public int Direction;

        /// <summary>The target position the still time is measured from (NaN = not set).</summary>
        public float StillAnchor;

        /// <summary>How long the target stayed within the still tolerance of <see cref="StillAnchor"/>.</summary>
        public float StillTime;

        public static AxisApproach Reset => new() { StillAnchor = float.NaN };
    }

    private AxisApproach _approachX = AxisApproach.Reset;
    private AxisApproach _approachY = AxisApproach.Reset;

    private float PixelsPerUnit => _pixelsPerUnit > 0 ? _pixelsPerUnit : template.TileSize;

    private void ResetApproach()
    {
        _approachX = AxisApproach.Reset;
        _approachY = AxisApproach.Reset;
    }

    /// <summary>
    /// Set by the game instance on every render: render pixels per map unit (tile size × render scale) and the slowest
    /// parallax layer speed per axis (<see cref="Rendering.Map.MapRenderer.GetSlowestParallaxSpeed"/>).
    /// </summary>
    internal void SetPixelGrid(float pixelsPerUnit, Vector2 slowestLayerSpeed)
    {
        _pixelsPerUnit = pixelsPerUnit;
        _slowestLayerSpeed = slowestLayerSpeed;
    }

    /// <summary>
    /// Makes the step from <see cref="_lookAt"/> to <paramref name="newLookAt"/> at least the minimal step on each axis
    /// (<see cref="MinParallaxPixelSpeed"/>), without passing <paramref name="target"/>.
    /// </summary>
    private Vector2 ApplyMinStep(Vector2 newLookAt, Vector2 target, float dt)
    {
        if (_pixelsPerUnit <= 0 || MinParallaxPixelSpeed <= 0)
            return newLookAt;

        // Camera speed (map units per second) at which the slowest layer moves MinParallaxPixelSpeed on the screen.
        var minSpeed = new Vector2(MinParallaxPixelSpeed) / (_slowestLayerSpeed * _pixelsPerUnit);

        newLookAt.X = ApplyMinStep(_lookAt.X, newLookAt.X, target.X, minSpeed.X * dt);
        newLookAt.Y = ApplyMinStep(_lookAt.Y, newLookAt.Y, target.Y, minSpeed.Y * dt);
        return newLookAt;
    }

    /// <summary>
    /// Zero inside <see cref="StickDeadZone"/>; outside it the deflection is rescaled to start from 0 at the dead
    /// zone edge (no jump) and still reach full at full tilt. Values beyond the unit circle (both keyboard keys
    /// of a diagonal, a stick's corners) are kept as they are.
    /// </summary>
    private Vector2 ApplyStickDeadZone(Vector2 stick)
    {
        var length = stick.Length();
        if (length <= StickDeadZone)
            return Vector2.Zero;

        var scaled = MathF.Min(1, (length - StickDeadZone) / (1 - StickDeadZone));
        return stick * (scaled / MathF.Min(1, length));
    }

    private static float ApplyMinStep(float current, float next, float target, float minStep)
    {
        if (MathF.Abs(next - current) >= minStep)
            return next;

        var remaining = target - current;
        return current + MathF.Sign(remaining) * MathF.Min(minStep, MathF.Abs(remaining));
    }

    /// <summary>
    /// The final approach: within <see cref="MinFollowPixelDistance"/> of the target the camera snaps or holds instead
    /// of easing (<see cref="ApproachAxis"/>). Without it, the camera snaps once it is closer than 0.1 map pixel.
    /// </summary>
    private Vector2 ApplyMinFollowDistance(Vector2 newLookAt, Vector2 target, float dt)
    {
        if (MinFollowPixelDistance <= 0)
        {
            var diff = newLookAt - target;
            var epsilon = 0.1f / template.TileSize;

            return MathF.Abs(diff.X) < epsilon && MathF.Abs(diff.Y) < epsilon ? target : newLookAt;
        }

        var minDistance = MinFollowPixelDistance / PixelsPerUnit;
        newLookAt.X = ApproachAxis(ref _approachX, _lookAt.X, newLookAt.X, target.X, minDistance, dt);
        newLookAt.Y = ApproachAxis(ref _approachY, _lookAt.Y, newLookAt.Y, target.Y, minDistance, dt);
        return newLookAt;
    }

    private static float ApproachAxis(ref AxisApproach state, float current, float followed, float target, float minDistance, float dt)
    {
        // Still time: the target stays within the tolerance of the anchor (written so a NaN anchor restarts it).
        if (!(MathF.Abs(target - state.StillAnchor) <= minDistance * StillTolerance))
        {
            state.StillAnchor = target;
            state.StillTime = 0;
        }
        else
        {
            state.StillTime += dt;
        }

        var distance = target - current;
        float next;

        if (state.Settled && MathF.Abs(distance) <= minDistance)
        {
            // Settled: the target wiggles within the minimal distance - the camera doesn't move at all.
            return current;
        }

        state.Settled = false;

        if (MathF.Abs(distance) > minDistance)
        {
            // Far enough: the normal easing (with the minimal step).
            next = followed;
        }
        else if (state.StillTime >= SettleTime)
        {
            // The target stopped: snap onto it and stay there.
            next = target;
            state.Settled = true;
        }
        else if (state.Direction == 0 || MathF.Sign(distance) == state.Direction)
        {
            // Catching up in the same direction: snap. With a slowly moving target this is lock-step following -
            // the camera and the target change on the same fixed update, so the target keeps its screen pixel.
            next = target;
        }
        else
        {
            // The target turned back by less than the minimal distance: hold instead of reversing.
            next = current;
        }

        if (next != current)
        {
            state.Direction = MathF.Sign(next - current);
        }

        return next;
    }

    /// <summary>
    /// Set by the game instance on every render. Lets the camera clamp its target to the map edges
    /// the same way <see cref="Rendering.Map.MapRenderer"/> does, before the right-stick offset is applied.
    /// </summary>
    internal void SetMapClampArea(Vector2 mapSize, Vector2 viewSize)
    {
        _mapSize = mapSize;
        _viewSize = viewSize;
    }

    private Vector2 ClampToMap(Vector2 lookAt)
    {
        if (!_mapSize.HasValue)
            return lookAt;

        var map = _mapSize.Value;
        var half = _viewSize / 2;

        // Mirrors MapRenderer.GetLayerRenderParameters (X: [half, mapW - half], Y: [half, mapH - half]).
        lookAt.X = MathF.Min(MathF.Max(half.X, lookAt.X), map.X - half.X);
        lookAt.Y = MathF.Min(MathF.Max(half.Y, lookAt.Y), map.Y - half.Y);
        return lookAt;
    }
    
    private Vector2 GetLookAt()
    {
        var lookAt = _lookAt;
        
        if (_cameraWindowWidth.HasValue)
        {
            var index = (int)(lookAt.X / _cameraWindowWidth.Value);
            lookAt.X = index * _cameraWindowWidth.Value + _cameraWindowWidth.Value / 2f;
        }
        
        if (_cameraWindowHeight.HasValue)
        {
            var index = (int)(lookAt.Y / _cameraWindowHeight.Value);
            lookAt.Y = index * _cameraWindowHeight.Value / 2f;
        }

        return lookAt;
    }
    
    public void SetPrimaryTarget(IPositionObject positionObject, Vector2 offset, float followFactor)
    {
        _primaryTarget = positionObject;
        _primaryOffset = offset;
        _primaryFollowFactor = followFactor;
        
        _lookAt = _primaryTarget.Position + _primaryOffset;
        ResetApproach();
        
        _logger.LogInfo($"SetPrimaryTarget: {positionObject.GetType().Name}");
    }

    public void SnapToPrimaryTarget()
    {
        _logger.LogTrace();
        if (_primaryTarget is null)
            return;
        
        _lastTargetPositions.Clear();
        _lookAt = _primaryTarget.Position + _primaryOffset;
        ResetApproach();
    }

    public void SetTemporaryTarget(IPositionObject positionObject, Vector2 offset, float followFactor, Action onFocused, TimeSpan returnAfter)
    {
        _temporaryTarget = positionObject;
        _temporaryOffset = offset;
        _temporaryReturnTime = (float)returnAfter.TotalSeconds;
        _onTemporaryTargetFocused = onFocused;
        _temporaryFollowFactor = followFactor;
        ResetApproach();
        
        _logger.LogInfo($"SetTemporaryTarget: {positionObject.GetType().Name}");
    }

    public void RemoveTemporaryTarget()
    {
        _temporaryTarget = null;
        _temporaryOffset = Vector2.Zero;
        _temporaryReturnTime = 0f;
        ResetApproach();
    }

    public void SetCameraWindow(int? width, int? height)
    {
        _cameraWindowWidth = width;
        _cameraWindowHeight = height;
    }
    
    public void Shake(float amplitude, float duration)
    {
        if (amplitude <= 0 || duration <= 0)
            return;

        // During another shake: the stronger one and the longer remaining time.
        var shaking = _shakeTimeLeft > 0;
        _shakeAmplitude = shaking ? MathF.Max(_shakeAmplitude, amplitude) : amplitude;
        _shakeTimeLeft = MathF.Max(_shakeTimeLeft, duration);

        if (!shaking)
        {
            // The first offset right away.
            _shakeStepTimeLeft = 0;
        }
    }

    private void UpdateShake(float dt)
    {
        if (_shakeTimeLeft <= 0)
            return;

        _shakeTimeLeft -= dt;
        if (_shakeTimeLeft <= 0)
        {
            _shakeTimeLeft = 0;
            _shakeAmplitude = 0;
            _shakeOffset = Vector2.Zero;
            return;
        }

        _shakeStepTimeLeft -= dt;
        if (_shakeStepTimeLeft > 0)
            return;

        // Keeps the 30 steps a second also with uneven frame times (at most one new offset per update).
        _shakeStepTimeLeft = MathF.Max(0, _shakeStepTimeLeft + 1f / ShakeRate);

        var random = MersenneTwister.Shared;
        _shakeOffset = new Vector2(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1) * _shakeAmplitude;
    }

    public void Update(float dt)
    {
        // Before the target checks - the shake runs out also without a target.
        UpdateShake(dt);

        if (PositionObject is null)
            return;

        var moveX = inputMappings[0].GetAxis("CameraX");
        var moveY = inputMappings[0].GetAxis("CameraY");

        var dir = ApplyStickDeadZone(new Vector2(moveX, moveY));
        _cameraMove = dir;

        // Clamp the followed position first, then add the stick offset and clamp again.
        // Otherwise, near a map edge the unclamped target lies far outside the visible range
        // and a stick offset pointing back into the map is swallowed by the render clamp.
        var target = ClampToMap(PositionObject.Position + BaseOffset);
        target = ClampToMap(target + StickOffset);
        _lastTargetPositions.Add(target);

        while (_lastTargetPositions.Count > 10)
        {
            _lastTargetPositions.RemoveAt(0);
        }

        var lastTarget = Vector2.Zero;
        foreach (var positions in _lastTargetPositions)
        {
            lastTarget += positions;
        }
        lastTarget /= _lastTargetPositions.Count;

        var targetDiff = target - lastTarget;
        var factorMul = 4 - targetDiff.Length();
        factorMul = MathF.Sqrt(MathF.Max(1, factorMul));

        if ((target - _lookAt).Length() <= 1)
        {
            factorMul *= factorMul;
        }
        factorMul /= 2;
        factorMul = MathF.Max(1, factorMul);
        
        if (targetDiff != Vector2.Zero)
        {
            factorMul = 1;
        }
        
        if (_primaryFollowFactor == 0)
        {
            _lookAt = target;
            return;
        }
        
        var factor = MathF.Min(1, FollowFactor * dt * factorMul);
        var newLookAt = factor * target + (1 - factor) * _lookAt;
        newLookAt = ApplyMinStep(newLookAt, target, dt);
        newLookAt = ApplyMinFollowDistance(newLookAt, target, dt);

        _lookAt = newLookAt;
        
        if (_temporaryTarget != null && (_lookAt - target).Length() < 0.5f)
        {
            _onTemporaryTargetFocused?.Invoke();
            _onTemporaryTargetFocused = null;
            
            _temporaryReturnTime -= dt;
            if (_temporaryReturnTime <= 0)
            {
                _temporaryTarget = null;
                _temporaryOffset = Vector2.Zero;
                _temporaryReturnTime = 0f;
            }
        }
    }
}