namespace Ssit.CrossX2.Framework.Services;

public interface IFixedUpdateTimer
{
    void Update(float dt);
    float TimeDelta { get; }
    float TargetUps { get; }
}