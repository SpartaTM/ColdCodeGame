using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public sealed class BundleLocalGameServer : IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        string runtime;
        switch (report.summary.platform)
        {
            case BuildTarget.StandaloneWindows64:
                runtime = "win-x64";
                break;
            case BuildTarget.StandaloneWindows:
                runtime = "win-x86";
                break;
            default:
                return;
        }

        string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "web_client"));
        string output = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(report.summary.outputPath)), "LocalServer");
        var publish = new ProcessStartInfo("dotnet",
            $"publish GnomeController.csproj -c Release -r {runtime} --self-contained true --nologo -o \"{output}\"")
        {
            WorkingDirectory = project,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        try
        {
            using (Process process = Process.Start(publish))
            {
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                if (process.ExitCode != 0)
                    throw new BuildFailedException($"Не удалось включить локальный сервер в сборку:\n{stdout.Result}\n{stderr.Result}");
            }
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new BuildFailedException($"Не удалось запустить dotnet для сборки локального сервера: {error.Message}");
        }
    }
}
