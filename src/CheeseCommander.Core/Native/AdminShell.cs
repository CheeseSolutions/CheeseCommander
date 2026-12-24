using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using CheeseCommander.Core.Files;

namespace CheeseCommander.Core.Native;

/// <summary>
/// Does things as the system's administrator, on Linux. The desktop asks for the password once, and one shell of the
/// administrator does the work until this is disposed. The app itself stays the user's.
/// </summary>
/// <param name="start">Starts a shell that reads commands from its input.</param>
public sealed class AdminShell(ProcessStartInfo start) : IDisposable
{
    private const string Umask = "umask 022";

    /// <summary>Ends the answer to a command. Nobody can guess it, so no file name can pretend to be it.</summary>
    private readonly string _mark = Guid.NewGuid().ToString("N");
    private Process? _shell;

    /// <summary>There is a way to ask, and a need for it.</summary>
    public static bool IsAvailable { get; } =
        OperatingSystem.IsLinux() && !Environment.IsPrivilegedProcess
        && (Flatpak.Inside ? Flatpak.Installed("pkexec").Count > 0
            : (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries).Any(p => File.Exists(Path.Join(p, "pkexec"))));

    /// <returns>Null when the system has no way to ask.</returns>
    public static AdminShell? Create() => !IsAvailable ? null
        : new AdminShell(Flatpak.Inside ? Flatpak.Outside("/", ["pkexec", "/bin/sh", "-s"]) : new ProcessStartInfo("pkexec", ["/bin/sh", "-s"]));

    public void CreateFolder(string path, CancellationToken cancellationToken) => Run($"mkdir -- {Quote(path)}", cancellationToken);

    /// <summary>With the folders above it that do not exist.</summary>
    public void CreateFolders(string path, CancellationToken cancellationToken) => Run($"mkdir -p -- {Quote(path)}", cancellationToken);

    /// <summary>Also to another disk.</summary>
    public void Move(string source, string target, bool replace, CancellationToken cancellationToken) =>
        Run($"{Free(target, replace)}mv -f -T -- {Quote(source)} {Quote(target)}", cancellationToken);

    /// <summary>Copies a file or a link. The copy belongs to the administrator, with the dates and permissions of the source.</summary>
    public void Copy(string source, string target, bool replace, CancellationToken cancellationToken)
    {
        // As in FileCopier: complete, or not at all.
        var temporary = Path.Join(Path.GetDirectoryName(target), $".{Guid.NewGuid():N}.cheesecommander-part");
        try
        {
            Run($"cp -P -T --preserve=mode,timestamps -- {Quote(source)} {Quote(temporary)}", cancellationToken);
            Move(temporary, target, replace, cancellationToken);
        }
        catch (OperationCanceledException) when (_shell is not null)
        {
            // The shell does this once the copy is over, and then ends. The answers to both are not waited for.
            Send($"rm -f -- {Quote(temporary)}");
            Dispose();
            throw;
        }
        catch (IOException) when (_shell is not null)
        {
            Run($"rm -f -- {Quote(temporary)}", CancellationToken.None);
            throw;
        }
    }

    public void Delete(string path, bool isFolder, CancellationToken cancellationToken) =>
        Run($"{(isFolder ? "rmdir" : "rm -f")} -- {Quote(path)}", cancellationToken);

    /// <summary>The permissions and the date of a folder that is filled.</summary>
    public void SetFacts(string path, UnixFileMode mode, DateTimeOffset modified, CancellationToken cancellationToken)
    {
        var date = modified.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        Run($"chmod -- {Convert.ToString((int)mode & 0b111_111_111, 8)} {Quote(path)} && touch -c -d @{date} -- {Quote(path)}", cancellationToken);
    }

    public void ChangePermissions(string path, PermissionChange change, bool everythingBelow, CancellationToken cancellationToken) =>
        Run($"chmod {(everythingBelow ? "-R " : "")}{Symbols(change, everythingBelow)} -- {Quote(path)}", cancellationToken);

    /// <summary>Lets the shell finish what it does, and end.</summary>
    public void Dispose()
    {
        if (_shell is null) return;
        try
        {
            _shell.StandardInput.Close();
        }
        catch (IOException)
        {
            // It ended before.
        }
        _shell.Dispose();
        _shell = null;
    }

    /// <summary>For <c>chmod</c>. For everything in a folder, X is x only for folders and what is a program already.</summary>
    internal static string Symbols(PermissionChange change, bool everythingBelow)
    {
        return string.Join(',', new[] { ('+', change.Add), ('-', change.Remove) }.SelectMany(c => "ugo".Select((who, i) =>
        {
            var bits = ((int)c.Item2 >> (6 - (3 * i))) & 7;
            var letters = ((bits & 4) != 0 ? "r" : "") + ((bits & 2) != 0 ? "w" : "") + ((bits & 1) != 0 ? (everythingBelow && c.Item1 == '+' ? "X" : "x") : "");
            return letters.Length == 0 ? "" : $"{who}{c.Item1}{letters}";
        })).Where(s => s.Length > 0));
    }

    /// <summary>In single quotes a shell takes everything as it is.</summary>
    internal static string Quote(string path) => $"'{Flatpak.OutsidePath(path).Replace("'", @"'\''", StringComparison.Ordinal)}'";

    private static string Free(string target, bool replace) =>
        replace ? "" : $"if [ -e {Quote(target)} ] || [ -L {Quote(target)} ]; then echo 'It exists already.'; exit 1; fi; ";

    /// <exception cref="IOException">It failed, or the user may not or did not want to be the administrator.</exception>
    private void Run(string command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_shell is null or { HasExited: true }) Start(cancellationToken);
        Send(command);
        var (code, output) = Read(cancellationToken);
        if (code != 0) throw new IOException(output.Length > 0 ? output : "The administrator could not do it either.");
    }

    private void Start(CancellationToken cancellationToken)
    {
        _shell?.Dispose();
        _shell = null;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        try
        {
            _shell = Process.Start(start)!;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            throw new IOException($"The system could not ask for the administrator: {e.Message}", e);
        }
        // Nobody reads it, but a full pipe would stop the shell.
        _shell.ErrorDataReceived += (_, _) => { };
        _shell.BeginErrorReadLine();
        Send(Umask);
        // Waits for the password.
        Read(cancellationToken);
    }

    private void Send(string command)
    {
        try
        {
            _shell!.StandardInput.Write($"( {command}\n) </dev/null 2>&1; printf '\\n%s %d\\n' {_mark} $?\n");
            _shell.StandardInput.Flush();
        }
        catch (IOException)
        {
            // It ended: reading the answer says so.
        }
    }

    private (int Code, string Output) Read(CancellationToken cancellationToken)
    {
        var output = new List<string>();
        while (_shell!.StandardOutput.ReadLineAsync(cancellationToken).AsTask().GetAwaiter().GetResult() is { } line)
        {
            if (line.StartsWith(_mark, StringComparison.Ordinal)) return (int.Parse(line.AsSpan(_mark.Length), CultureInfo.InvariantCulture), string.Join('\n', output).Trim());
            output.Add(line);
        }
        _shell.Dispose();
        _shell = null;
        throw new IOException("It was not allowed: the administrator's password was not given.");
    }
}
