using System.Runtime.InteropServices;
using System.Windows;
using LLama.Native;

namespace ImageDescriber;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Before anything reads settings or models: bring data over from the pre-0.0.2 folder.
        AppPaths.MoveOldData();

        // Some Vulkan drivers (seen on the AMD Radeon 780M) advertise the cooperative-matrix extension
        // but refuse it when llama.cpp creates the device, so every model fails to load with
        // "ErrorExtensionNotPresent", even with the GPU option off. Turning that feature off fixes it.
        SetNativeEnvironment("GGML_VK_DISABLE_COOPMAT", "1");

        // Send llama.cpp warnings and errors to last-run.log, so a failed load says why.
        // This must happen before the native library is loaded.
        NativeLibraryConfig.All.WithLogCallback((level, message) =>
        {
            if (level is LLamaLogLevel.Warning or LLamaLogLevel.Error)
                DiagnosticLog.Write($"llama.cpp {level}: {message.TrimEnd()}");
        });

        base.OnStartup(e);
    }

    /// <summary>
    /// Sets a variable that native code reading getenv() will see. Environment.SetEnvironmentVariable alone
    /// is not enough: the C runtime keeps its own copy of the environment.
    /// </summary>
    private static void SetNativeEnvironment(string name, string value)
    {
        if (Environment.GetEnvironmentVariable(name) is not null)
            return; // respect a value the user set themselves

        Environment.SetEnvironmentVariable(name, value);
        try
        {
            _putenv_s(name, value);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }

    [DllImport("ucrtbase.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    private static extern int _putenv_s(string name, string value);
}
