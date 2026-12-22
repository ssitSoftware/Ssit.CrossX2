namespace Ssit.CrossX2.Framework.Games2D.Physics;

public interface IBodyOwner: IDisposable
{
    IBody Body { get; }
    
    void OnFixedUpdate(out bool cancelUpdate)
    {
        cancelUpdate = false;
    }

    void OnPostFixedUpdate()
    {
    }

    void OnUpdate(float time)
    {
    }

    void Start()
    {
    }

    void OnPostUpdate()
    {
        
    }
}