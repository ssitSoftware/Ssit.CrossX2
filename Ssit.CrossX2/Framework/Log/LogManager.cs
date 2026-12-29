
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Ssit.CrossX2.Framework.IO;

namespace Ssit.CrossX2.Framework.Log;

internal class LogManager: ILogManager
{
    private readonly IFileStorage _storage;
    private readonly ConcurrentQueue<string> _logs = new();
    
    private string CurrentTime => $"[{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}]";
    
    public LogManager(IFileStorage storage = null)
    {
        _storage = storage;
        // Add the event handler for handling non-UI thread exceptions to the event.
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskSchedulerOnUnobservedTaskException;
    }

    private void TaskSchedulerOnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
    {
        if (e.Observed)
            return;
        
        LogExceptions(CurrentTime, e.Exception);
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.IsTerminating)
        {
            LogError(e.ExceptionObject as Exception);
            Flush();
        }
    }

    private void LogExceptions(string time, AggregateException aggregateException)
    {
        aggregateException.Handle(ex =>
        {
            LogException(time, ex);
            return false;
        });
    }
    
    private void LogException(string time, Exception ex)
    {
        if (ex is null) return;
        _logs.Enqueue(time + " EXCEPTION: " + ex);
    }

    public void LogDebug(string info, string tag)
    {
#if DEBUG
        LogLine(info, " DEBUG ", tag);
#endif
    }

    public void Flush()
    {
        if (_logs.IsEmpty) return;
        
        var sb = new StringBuilder();
        while (_logs.TryDequeue(out var text))
        {
            sb.Append(text);
            sb.AppendLine();
        }

        var log = sb.ToString();

        if (_storage is null)
        {
            Console.Write(log);
        }
        else
        {
            _storage.WriteText("Log.txt", log, true);
        }
    }

    public void LogError(Exception exception)
    {
        if (exception is AggregateException aggregateException)
        {
            LogExceptions(CurrentTime, aggregateException);
        }
        else
        {
            LogException(CurrentTime, exception);
        }
    }

    private void LogLine(string info, string level, string tag)
    {
        if (info is null) return;
        tag = tag == null ? "" : tag + ": ";
        _logs.Enqueue(CurrentTime + level + tag + info);
    }

    public void LogInfo(string info, string tag = null) => LogLine(info, " INFO: ", tag);
    public void LogWarning(string info, string tag) => LogLine(info, " WARNING: ", tag);
    public void LogTrace(string info, string tag) => LogLine(info, " TRACE: ", tag);
}