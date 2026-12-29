namespace Ssit.CrossX2.Framework.Log;

internal interface ILogManager
{
    void LogError(Exception exception);
    void LogInfo(string info, string tag = null);
    void LogWarning(string info, string tag);
    void LogTrace(string info, string tag);
    void LogDebug(string info, string tag);
    void Flush();
}