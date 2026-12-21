using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace CheeseCommander.Core.Programs;

/// <summary>A line of the user's shell, run in a folder with its output captured. It gets no input.</summary>
public static class ShellCommand
{
    /// <summary>How long the last output may take to arrive after the shell has ended.</summary>
    private static readonly TimeSpan OutputGrace = TimeSpan.FromSeconds(1);

    private const string LineVariable = "CHEESECOMMANDER_LINE";

    /// <param name="output">Called for each line, from any thread, but not twice at once.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="IOException">The shell could not be started.</exception>
    /// <exception cref="OperationCanceledException">It was cancelled; the command and what it started are stopped.</exception>
    public static async Task<int> RunAsync(string line, string folder, Action<string> output, CancellationToken cancellationToken)
    {
        var start = Shell(line);
        start.WorkingDirectory = folder;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        start.StandardErrorEncoding = Encoding.UTF8;
        start.CreateNoWindow = true;
        // There is no terminal to colour.
        start.Environment["TERM"] = "dumb";
        start.Environment["NO_COLOR"] = "1";

        var gate = new Lock();
        var done = false;
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += OnLine;
        process.ErrorDataReceived += OnLine;
        process.Exited += (_, _) => exited.TrySetResult();
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            throw new IOException($"'{start.FileName}' could not be started: {e.Message}", e);
        }
        // Otherwise a command that asks something would wait forever.
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        // Right in the call that cancels: when the app quits, nothing runs after it.
        using (cancellationToken.Register(() => Kill(process)))
        {
            await exited.Task;
        }
        var code = process.ExitCode;
        // What the command left running, as with "gedit &", keeps the output open. It must neither be waited for nor lose it.
        var closed = process.WaitForExitAsync(CancellationToken.None);
        await Task.WhenAny(closed, Task.Delay(OutputGrace, CancellationToken.None));
        lock (gate) done = true;
        _ = closed.ContinueWith(_ => process.Dispose(), TaskScheduler.Default);
        cancellationToken.ThrowIfCancellationRequested();
        return code;

        void OnLine(object sender, DataReceivedEventArgs e)
        {
            if (e.Data is null) return;
            lock (gate)
            {
                if (!done) output(e.Data);
            }
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or AggregateException)
        {
            // It ended by itself.
        }
    }

    private static ProcessStartInfo Shell(string line)
    {
        if (OperatingSystem.IsWindows())
        {
            // cmd reads its code page when it starts, so the line needs a second one to come out as UTF-8. The line goes
            // there in a variable, which !...! fills in after the first cmd has looked for quotes and &. With /s only the
            // outer two quotes are taken off.
            var start = new ProcessStartInfo("cmd.exe")
            {
                Arguments = $"/d /v:on /s /c \"chcp 65001>nul & cmd.exe /d /v:off /s /c \"!{LineVariable}!\"\"",
            };
            start.Environment[LineVariable] = line;
            return start;
        }
        var shell = Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } own ? own : "/bin/sh";
        // An app started from the Dock does not have the user's PATH; a login shell reads it.
        return new ProcessStartInfo(shell, OperatingSystem.IsMacOS() ? ["-l", "-c", line] : ["-c", line]);
    }
}
