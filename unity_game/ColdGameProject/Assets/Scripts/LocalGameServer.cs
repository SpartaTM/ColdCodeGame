using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using UnityEngine;
using Debug = UnityEngine.Debug;

internal sealed class LocalGameServer : IDisposable
{
    private const string ExecutableName = "GnomeController.exe";
    private Process server;
#if UNITY_EDITOR_WIN
    private Process build;
#endif

    public IEnumerator Start(int port)
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        if (IsListening(port)) yield break;

#if UNITY_EDITOR_WIN
        string workingDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "web_client"));
        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "LocalGameServer"));
        if (!File.Exists(Path.Combine(workingDirectory, "GnomeController.csproj")))
        {
            Debug.LogError("[LocalGameServer] Не найден проект web_client/GnomeController.csproj.");
            yield break;
        }

        var buildInfo = new ProcessStartInfo("dotnet", $"build GnomeController.csproj --nologo --output \"{output}\"")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        build = StartProcess(buildInfo);
        if (build == null) yield break;
        var stdout = build.StandardOutput.ReadToEndAsync();
        var stderr = build.StandardError.ReadToEndAsync();
        while (!build.HasExited || !stdout.IsCompleted || !stderr.IsCompleted) yield return null;

        int exitCode = build.ExitCode;
        build.Dispose();
        build = null;
        if (exitCode != 0)
        {
            Debug.LogError($"[LocalGameServer] Не удалось собрать сервер:\n{stdout.Result}\n{stderr.Result}");
            yield break;
        }
#else
        string output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "LocalServer"));
        string workingDirectory = output;
#endif

        if (IsListening(port)) yield break;

        string executable = Path.Combine(output, ExecutableName);
        if (!File.Exists(executable))
        {
            Debug.LogError($"[LocalGameServer] Сервер не найден: {executable}");
            yield break;
        }

        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true
        };
        startInfo.EnvironmentVariables["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        startInfo.EnvironmentVariables["COLDGAME_STOP_ON_STDIN_CLOSE"] = "1";
        server = StartProcess(startInfo);
        if (server != null)
        {
            server.ErrorDataReceived += (_, error) =>
            {
                if (!string.IsNullOrWhiteSpace(error.Data)) Debug.LogWarning("[LocalGameServer] " + error.Data);
            };
            server.BeginErrorReadLine();
        }
#endif
        yield break;
    }

    public void Dispose()
    {
#if UNITY_EDITOR_WIN
        if (build != null)
        {
            try { if (!build.HasExited) build.Kill(); }
            catch (InvalidOperationException) { }
            finally { build.Dispose(); build = null; }
        }
#endif
        if (server == null) return;
        try { server.StandardInput.Close(); }
        catch (IOException) { }
        finally { server.Dispose(); server = null; }
    }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    private static bool IsListening(int port)
    {
        foreach (var endpoint in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
            if (endpoint.Port == port) return true;
        return false;
    }

    private static Process StartProcess(ProcessStartInfo info)
    {
        try { return Process.Start(info); }
        catch (System.ComponentModel.Win32Exception error)
        {
            Debug.LogError($"[LocalGameServer] Не удалось запустить {info.FileName}: {error.Message}");
            return null;
        }
    }
#endif
}
