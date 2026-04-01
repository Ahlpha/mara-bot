using Discord;
using MG13.Extensions;
using MG13.Enums;
using System.Runtime.CompilerServices;

namespace MG13
{
    public class Logger
    {
        private static int GetCurrentThread() => Environment.CurrentManagedThreadId;

        public static void Log(LogLevel logLevel, string message, [CallerFilePath] string callerClass = "", [CallerMemberName] string callerMethod = "")
        {
            callerClass = callerClass.GetFilenameFromClass();
            Console.WriteLine(string.Format(GetLogTemplate, logLevel, $"{callerClass}:{callerMethod}", message));
        }

        public static void LogDebug(string message, [CallerFilePath] string callerClass = "", [CallerMemberName] string callerMethod = "")
        {
            callerClass = callerClass.GetFilenameFromClass();
            Console.WriteLine(string.Format(GetLogTemplate, LogLevel.Debug, $"{callerClass}:{callerMethod}", message));
        }

        public static void LogInformation(string message, [CallerFilePath] string callerClass = "", [CallerMemberName] string callerMethod = "")
        {
            callerClass = callerClass.GetFilenameFromClass();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(string.Format(GetLogTemplate, LogLevel.Information, $"{callerClass}:{callerMethod}", message));
            Console.ForegroundColor = ConsoleColor.White;
        }

        public static void LogWarning(string message, [CallerFilePath] string callerClass = "", [CallerMemberName] string callerMethod = "")
        {
            callerClass = callerClass.GetFilenameFromClass();
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine(string.Format(GetLogTemplate, LogLevel.Warning, $"{callerClass}:{callerMethod}", message));
            Console.ForegroundColor = ConsoleColor.White;
        }

        public static void LogError(string message, [CallerFilePath] string callerClass = "", [CallerMemberName] string callerMethod = "", Exception? ex = null)
        {
            callerClass = callerClass.GetFilenameFromClass();
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine(string.Format(GetLogTemplate, LogLevel.Error, $"{callerClass}:{callerMethod}", $"{message} \n{ex}"));
            Console.ForegroundColor = ConsoleColor.White;
        }

        private static string GetLogTemplate => $"[Timestamp: {DateTime.Now:HH:mm:ss}] [Level: {{0}}] [Thread: {GetCurrentThread()}] [Invoking Method: {{1}}()] {{2}}";
    }
}
