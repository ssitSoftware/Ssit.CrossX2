namespace Ssit.CrossX2.Framework.Games2D.Rendering;

public interface IShooterRenderer : IGameObjectRenderer
{
    bool GunBehind { get; set; }
    void UpdateAimingAngle(float angle, bool aiming, bool reloading, float recoil);
}