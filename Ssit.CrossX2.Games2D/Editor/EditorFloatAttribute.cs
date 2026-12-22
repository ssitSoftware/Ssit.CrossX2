namespace Ssit.CrossX2.Framework.Games2D.Editor;

public class EditorFloatAttribute: EditorAttribute
{
    public float Min { get; }
    public float Max { get; }
    public float Step { get; }

    public EditorFloatAttribute(float min, float max, float step = 1, Type handlerType = null, string conditionPropertyName = null): base(handlerType, conditionPropertyName)
    {
        Min = min;
        Max = max;
        Step = step;
    }
}