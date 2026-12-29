using System.Runtime.CompilerServices;

namespace Ssit.CrossX2.Framework.Log;

public interface ILogger
{
    void LogError(Exception exception);
    void LogInfo(string info);
    void LogWarning(string info);
    void LogTrace([CallerMemberName] string info = null);
    void LogDebug(string info);
}