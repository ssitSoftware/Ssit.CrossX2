using Ssit.CrossX2.Framework.Games2D.Physics;
using Ssit.CrossX2.Framework.Games2D.Physics.Attributes;
using Ssit.CrossX2.Framework.Games2D.Physics.Coliders;

namespace Ssit.CrossX2.Framework.Games2D.AabbPhysics;

[SupportedColliders(typeof(RectColliderCreationParameters))]
public class SimulationFactory: ISimulationFactory
{
    public ISimulation CreateSimulation() => new Simulation();
}