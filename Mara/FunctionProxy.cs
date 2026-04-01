using MG13;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace MG13
{
    public class FunctionProxy
    {
        public static void Run(Action method, [CallerFilePath] string callerClass = "", [CallerMemberName] string callerMethod = "")
        {
            var stopwatch = Stopwatch.StartNew();
            stopwatch.Start();
            try
            {
                method();
            }
            catch (Exception ex)
            {
                Logger.LogError("", callerClass, callerMethod, ex);
            }
            finally
            {
                stopwatch.Stop();
                Logger.LogDebug($"Duration: {stopwatch.ElapsedMilliseconds}ms", callerClass, callerMethod);
            }
        }

        public static async Task RunAsync(Func<Task> task, [CallerFilePath] string callerClass = "", [CallerMemberName] string callerMethod = "", Func<Task>? errorHandler = null)
        {
            var stopwatch = Stopwatch.StartNew();
            stopwatch.Start();
            try
            {
                await task();
            }
            catch (Exception ex)
            {
                Logger.LogError("", callerClass, callerMethod, ex);
                if (errorHandler is not null)
                {
                    await errorHandler();
                }
            }
            finally
            {
                stopwatch.Stop();
                Logger.LogDebug($"Duration: {stopwatch.ElapsedMilliseconds}ms", callerClass, callerMethod);
            }
        }
    }
}
