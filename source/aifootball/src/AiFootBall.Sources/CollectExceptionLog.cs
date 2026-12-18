using System.Diagnostics;

namespace AiFootBall.Sources;

internal static class CollectExceptionLog
{
    public static void Warn(string scope, Exception ex)
        => Trace.TraceWarning("[{0}] {1}: {2}", scope, ex.GetType().Name, ex.Message);

    public static void Warn(string scope, string message)
        => Trace.TraceWarning("[{0}] {1}", scope, message);
}