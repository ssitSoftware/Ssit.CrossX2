namespace Ssit.CrossX2.Framework.Log;

internal class Logger(ILogManager logManager, string tag): ILogger
{
    public Logger(ILogManager logManager, Type type) : this(logManager, type.FullName ?? type.Name)
    {
    }

    public void LogError(Exception exception) => logManager.LogError(exception);
    public void LogInfo(string info) => logManager.LogInfo(info, tag);
    public void LogWarning(string info) => logManager.LogWarning(info, tag);
    public void LogTrace(string info) => logManager.LogTrace(info, tag);
    public void LogDebug(string info) => logManager.LogDebug(info, tag);
}