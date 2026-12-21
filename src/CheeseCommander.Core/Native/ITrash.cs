namespace CheeseCommander.Core.Native;

/// <summary>The system's trash or recycle bin.</summary>
internal interface ITrash
{
    /// <summary>Moves a file, link or folder there. Never deletes instead: without a trash it is an error.</summary>
    void Put(string path);
}

internal static class SystemTrash
{
    public static ITrash Create() =>
        OperatingSystem.IsWindows() ? new WindowsTrash()
        : OperatingSystem.IsMacOS() ? new MacTrash()
        : new LinuxTrash(LinuxTrash.HomeTrash);
}
