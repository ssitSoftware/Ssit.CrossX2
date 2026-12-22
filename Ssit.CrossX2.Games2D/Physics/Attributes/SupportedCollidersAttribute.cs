namespace Ssit.CrossX2.Framework.Games2D.Physics.Attributes;

public class SupportedCollidersAttribute(params Type[] types) : Attribute
{
    public Type[] Types { get; } = types;
}