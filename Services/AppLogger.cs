using System;
using System.IO;
using System.Text;

namespace AthenaTacticalMap.Services
{
    public static class AppLogger
    {
        private static readonly object SyncRoot = new();
        private static readonly string LogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AthenaTacticalMap",
            "Logs");

        public static string LogFilePath => Path.Combine(LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Error(string message, Exception exception)
        {
            Write("ERROR", $"{message}{Environment.NewLine}{exception}");
        }

        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        private static void Write(string level, string message)
        {
            string entry = $"{DateTimeOffset.Now:O} [{level}] {message}{Environment.NewLine}";
            lock (SyncRoot)
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(LogFilePath, entry, Encoding.UTF8);
            }
        }
    }
}
