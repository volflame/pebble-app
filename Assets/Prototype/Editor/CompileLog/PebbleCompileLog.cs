using System;
using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Pebble.EditorLogging
{
    /// <summary>
    /// Mirrors compile results and console errors to Logs/pebble-*.log so they can be read without the Console window.
    /// Lives in its own assembly so it keeps working when game scripts fail to compile.
    /// </summary>
    [InitializeOnLoad]
    static class PebbleCompileLog
    {
        const string CompilePath = "Logs/pebble-compile.log";
        const string ConsolePath = "Logs/pebble-console.log";

        static PebbleCompileLog()
        {
            CompilationPipeline.compilationStarted += _ => Write(CompilePath, $"=== compile started {DateTime.Now:HH:mm:ss}\n", append: false);
            CompilationPipeline.assemblyCompilationFinished += (assembly, messages) =>
            {
                var errors = 0;
                foreach (var m in messages)
                {
                    if (m.type == CompilerMessageType.Error) errors++;
                    Write(CompilePath, $"{m.type}: {m.message}\n", append: true);
                }
                Write(CompilePath, $"--- {Path.GetFileName(assembly)}: {errors} error(s)\n", append: true);
            };
            Application.logMessageReceivedThreaded -= OnLog;
            Application.logMessageReceivedThreaded += OnLog;
        }

        static void OnLog(string message, string stackTrace, LogType type)
        {
            var interesting = type == LogType.Error || type == LogType.Exception || type == LogType.Assert || message.StartsWith("[pebble]");
            if (!interesting) return;
            var trace = type == LogType.Exception ? "\n" + stackTrace : string.Empty;
            Write(ConsolePath, $"{DateTime.Now:HH:mm:ss} {type}: {message}{trace}\n", append: true);
        }

        static readonly object Gate = new object();

        static void Write(string path, string text, bool append)
        {
            try
            {
                lock (Gate)
                {
                    if (append) File.AppendAllText(path, text);
                    else File.WriteAllText(path, text);
                }
            }
            catch (Exception) { }
        }
    }
}
