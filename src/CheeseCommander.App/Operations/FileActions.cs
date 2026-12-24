using Avalonia.Controls;
using Avalonia.Input.Platform;
using CheeseCommander.App.Dialogs;
using CheeseCommander.Core.Archives;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Native;
using CheeseCommander.Core.Operations;
using CheeseCommander.Core.Workspaces;

namespace CheeseCommander.App.Operations;

/// <summary>What the file commands do: ask what is needed, start the operation, and show its result in the panes.</summary>
internal sealed class FileActions(Workspace workspace, IFileSystem files, FileOperations operations, DialogQueue dialogs, Action<string> notify)
{
    private const int NamesShown = 8;

    private string _mask = "*";

    /// <summary>The window, which has the clipboard; set by it.</summary>
    public TopLevel? Owner { get; set; }

    /// <summary>Files were changed; the free space may be different.</summary>
    public event Action? Changed;

    public Task CopyAsync() => TransferAsync(move: false);

    public Task MoveAsync() => TransferAsync(move: true);

    /// <summary>Puts copies of the files into a new archive.</summary>
    public async Task PackAsync()
    {
        var tab = workspace.Active.Current;
        if (Selected(tab) is not { } sources) return;
        var folder = tab.Folder;
        var target = workspace.Target?.Current.Folder is { Container: null } other ? other : folder.OnDisk;
        var name = sources.Count > 1 ? (folder.Parent is null ? "archive" : folder.Name)
            : tab.Browser.View.Targets[0] is { IsFolder: false, Extension.Length: > 0 } file ? file.Name[..^(file.Extension.Length + 1)]
            : sources[0].Name;
        var text = await AskTextAsync(
            $"Pack {(sources.Count == 1 ? $"'{sources[0].Name}'" : Count(sources.Count))} into",
            "Pack",
            target.Child(name + ".zip").Path,
            t => ReadArchive(t, folder) is null ? "This cannot be the path of an archive: its name has to end with .zip, .tar, .tar.gz or .tar.zst." : null,
            message: "The ending says what kind of archive it is: .zip, .tar, .tar.gz or .tar.zst");
        if (text is null) return;
        var archive = ReadArchive(text, folder)!;
        await RunAsync(tab, OperationRequest.Pack(sources, archive.Parent!, archive.Name));

        static EntryPath? ReadArchive(string text, EntryPath current) =>
            PathInput.Resolve(text, current) is { Container: null, Parent: not null } path && ArchiveKinds.IsArchive(path.Name) ? path : null;
    }

    public async Task RenameAsync()
    {
        var tab = workspace.Active.Current;
        if (IsInArchive(tab.Folder)) return;
        // The one at the cursor, whatever is marked.
        if (tab.Browser.Folder is not { } folder || tab.Browser.View.Current is not { } entry || entry == FolderView.Up) return;
        var stem = entry.IsFolder || entry.Extension.Length == 0 ? entry.Name.Length : entry.Name.Length - entry.Extension.Length - 1;
        var name = await AskTextAsync($"Rename '{entry.Name}'", "Rename", entry.Name, text => NameProblem(folder, text), stem);
        if (name is null || name == entry.Name) return;
        await RunAsync(tab, OperationRequest.MoveAs(folder.Child(entry.Name), folder, name));
        tab.Browser.View.MoveTo(name);
    }

    public async Task NewFolderAsync()
    {
        var tab = workspace.Active.Current;
        if (IsInArchive(tab.Folder)) return;
        if (tab.Browser.Folder is not { } folder) return;
        var text = tab.Browser.View.Current is { } entry && entry != FolderView.Up ? entry.Name : "";
        string? problem = null;
        while (true)
        {
            var name = await AskTextAsync("New folder", "Create", text, t => NameProblem(folder, t), problem: problem);
            if (name is null) return;
            try
            {
                await files.CreateFolderAsync(folder.Child(name));
            }
            catch (UnauthorizedAccessException) when (AdminShell.IsAvailable)
            {
                if (!await AskAdministratorAsync($"You may not make a folder in {folder}", admin => admin.CreateFolder(folder.Child(name).Path, CancellationToken.None))) return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                (text, problem) = (name, e.Message);
                continue;
            }
            await tab.Browser.RefreshAsync();
            if (folder.Equals(tab.Browser.Folder)) tab.Browser.View.MoveTo(name);
            return;
        }
    }

    /// <summary>Makes an empty file, and hands it over to be edited.</summary>
    public async Task NewFileAsync(Func<EntryPath, Task> edit)
    {
        var tab = workspace.Active.Current;
        if (IsInArchive(tab.Folder)) return;
        if (tab.Browser.Folder is not { } folder) return;
        var name = await AskTextAsync("New text file", "Create", "new.txt", text => NameProblem(folder, text) ?? (Path.Exists(folder.Child(text).Path) ? "This name is taken." : null), 3);
        if (name is null) return;
        var file = folder.Child(name);
        try
        {
            await Task.Run(() => File.Open(file.Path, FileMode.CreateNew).Dispose());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await dialogs.TellAsync("The file could not be made", e.Message);
            return;
        }
        await tab.Browser.RefreshAsync();
        if (folder.Equals(tab.Browser.Folder)) tab.Browser.View.MoveTo(name);
        await edit(file);
    }

    public Task TrashAsync() => DeleteAsync("Move to the trash?", "Move to trash", danger: false, OperationRequest.Trash);

    public Task DeleteAsync() => DeleteAsync("Delete permanently?", "Delete", danger: true, OperationRequest.Delete);

    /// <summary>Puts the files on the clipboard; pasting them later copies them, or moves them when they are cut.</summary>
    public async Task ToClipboardAsync(bool cut)
    {
        if (workspace.Active.Current.Folder.Container is not null)
        {
            notify("Files in archives cannot be put on the clipboard. Copy them out (F5).");
            return;
        }
        if (Owner?.Clipboard is not { } clipboard || Selected(workspace.Active.Current) is not { } sources) return;
        var (data, count) = await FileTransfer.CreateAsync(Owner, [.. sources.Select(s => s.Path)], cut);
        if (count == 0)
        {
            notify("Nothing was put on the clipboard: broken links cannot be.");
            return;
        }
        await clipboard.SetDataAsync(data);
        var left = sources.Count - count;
        notify($"{Count(count)} on the clipboard, to {(cut ? "move" : "copy")}{(left > 0 ? $"; {left} left out" : "")}");
    }

    public async Task PasteAsync()
    {
        var tab = workspace.Active.Current;
        if (IsInArchive(tab.Folder)) return;
        if (Owner?.Clipboard is not { } clipboard || tab.Browser.Folder is not { } folder) return;
        var (paths, isCut) = await FileTransfer.ReadAsync(clipboard);
        if (paths.Count == 0)
        {
            notify("There are no files on the clipboard.");
            return;
        }
        // They can be moved only once.
        if (isCut) await clipboard.ClearAsync();
        await PutAsync(paths.Select(EntryPath.Local), folder, isCut);
    }

    /// <summary>The full paths as text, one per line.</summary>
    public async Task CopyPathAsync()
    {
        if (Owner?.Clipboard is not { } clipboard || Selected(workspace.Active.Current) is not { } sources) return;
        await clipboard.SetTextAsync(string.Join(Environment.NewLine, sources.Select(s => s.ToString())));
        notify(sources.Count == 1 ? $"Copied the path {sources[0]}" : $"Copied {sources.Count} paths");
    }

    /// <summary>Copies or moves files that were pasted or dropped here.</summary>
    public async Task PutAsync(IEnumerable<EntryPath> paths, EntryPath folder, bool move)
    {
        var sources = paths.ToList();
        if (move) sources.RemoveAll(s => folder.Equals(s.Parent));
        if (sources.Count > 0) await RunAsync(null, move ? OperationRequest.Move(sources, folder) : OperationRequest.Copy(sources, folder));
    }

    /// <summary>Shows what is known about the files, and changes who may do what with them.</summary>
    public async Task PropertiesAsync()
    {
        var tab = workspace.Active.Current;
        if (Selected(tab) is not { } sources) return;
        var inArchive = tab.Folder.Container is not null;
        // Windows' own window has more, but is for one.
        if (!inArchive && sources.Count == 1 && PropertySheet.Show(sources[0].Path)) return;

        var entries = tab.Browser.View.Targets.ToList();
        var properties = await Task.Run(() => ReadProperties([.. sources.Zip(entries)], inArchive));
        var change = new DialogButton("Change", IsDefault: true);
        using var cancel = new CancellationTokenSource();
        if (properties.HasFolders) _ = MeasureAsync(properties, [.. sources.Zip(entries)], cancel.Token);
        var answer = await dialogs.AskAsync(new Dialog
        {
            Title = sources.Count == 1 ? sources[0].Name : Count(sources.Count),
            Properties = properties,
            Buttons = properties.CanChange ? [change, new DialogButton("Cancel")] : [new DialogButton("Close", IsDefault: true)],
        });
        await cancel.CancelAsync();
        if (answer != change || properties.Change is { IsNothing: true } || properties.Change is not { } wanted) return;

        var problems = await Task.Run(() => Permissions.Change(sources, wanted, properties.EverythingBelow));
        await tab.Browser.RefreshAsync();
        if (problems.Count == 0)
        {
            notify($"Changed the permissions of {(sources.Count == 1 ? $"'{sources[0].Name}'" : Count(sources.Count))}");
            return;
        }
        var title = $"The permissions of {Count(problems.Count)} could not be changed";
        if (AdminShell.IsAvailable)
        {
            await AskAdministratorAsync(title, admin =>
            {
                foreach (var source in sources)
                {
                    admin.ChangePermissions(source.Path, wanted, properties.EverythingBelow && Directory.Exists(source.Path), CancellationToken.None);
                }
            });
            await tab.Browser.RefreshAsync();
            return;
        }
        await dialogs.AskAsync(new Dialog
        {
            Title = title,
            Message = "Only the owner of a file can change them.",
            Details = [.. problems.Take(NamesShown).Select(p => $"{p.Path}: {p.Problem}"), .. problems.Count > NamesShown ? [$"and {problems.Count - NamesShown} more"] : Array.Empty<string>()],
            Buttons = [new DialogButton("OK", IsDefault: true)],
        });
    }

    /// <summary>Offers to do something with the administrator's rights, after the user's were not enough.</summary>
    /// <returns>True when it is done.</returns>
    private async Task<bool> AskAdministratorAsync(string title, Action<AdminShell> action)
    {
        var yes = new DialogButton("As _administrator", IsDefault: true);
        var dialog = new Dialog
        {
            Title = title,
            Message = "The system's administrator can do it. You will be asked for the password.",
            Buttons = [yes, new DialogButton("Cancel")],
        };
        if (await dialogs.AskAsync(dialog) != yes) return false;
        try
        {
            await Task.Run(() =>
            {
                using var admin = AdminShell.Create()!;
                action(admin);
            });
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await dialogs.TellAsync("It could not be done", e.Message);
            return false;
        }
    }

    private static PropertiesViewModel ReadProperties(IReadOnlyList<(EntryPath Path, FileEntry Entry)> found, bool inArchive)
    {
        if (inArchive)
        {
            var known = found.Select(f => f.Entry.Mode).OfType<UnixFileMode>().ToList();
            return new PropertiesViewModel(found, known.Count == found.Count ? known : [], null, null, canChange: false);
        }
        var modes = new List<UnixFileMode>();
        DateTime? created = null;
        try
        {
            if (found.Count == 1 && !found[0].Entry.IsBroken) created = File.GetCreationTime(found[0].Path.Path);
            foreach (var (path, entry) in found)
            {
                // Broken links have none.
                if (!OperatingSystem.IsWindows() && !entry.IsBroken) modes.Add(File.GetUnixFileMode(path.Path));
            }
            if (modes.Count < found.Count) modes.Clear();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            modes.Clear();
        }
        var owners = found.Select(f => Permissions.OwnerOf(f.Path)).Distinct().ToList();
        return new PropertiesViewModel(found, modes, owners.Count == 1 ? owners[0] : null, created, canChange: true);
    }

    private async Task MeasureAsync(PropertiesViewModel properties, IReadOnlyList<(EntryPath Path, FileEntry Entry)> found, CancellationToken cancellationToken)
    {
        try
        {
            var size = 0L;
            foreach (var (path, entry) in found)
            {
                size += entry is { IsFolder: true, IsLink: false } ? await FolderSize.MeasureAsync(files, path, cancellationToken) : entry.Size ?? 0;
            }
            properties.ShowSize(size);
        }
        catch (OperationCanceledException)
        {
            // The properties were closed.
        }
    }

    public async Task MarkAsync(bool mark)
    {
        var view = workspace.Active.Current.Browser.View;
        var masks = await AskTextAsync(mark ? "Mark files" : "Unmark files", mark ? "Mark" : "Unmark", _mask, _ => null, message: "Names such as *.jpg; *.png");
        if (masks is null) return;
        _mask = masks;
        view.MarkFiles(masks, mark);
    }

    /// <summary>With a notice when it is: there is no changing archives yet.</summary>
    private bool IsInArchive(EntryPath folder)
    {
        if (folder.Container is null) return false;
        notify("Archives cannot be changed yet, only copied from (F5).");
        return true;
    }

    private static string? NameProblem(EntryPath folder, string name)
    {
        try
        {
            folder.Child(name);
            return null;
        }
        catch (ArgumentException)
        {
            return "This cannot be a name.";
        }
    }

    private static string Count(int count) => count == 1 ? "1 item" : $"{count} items";

    private async Task TransferAsync(bool move)
    {
        var tab = workspace.Active.Current;
        if ((move && IsInArchive(tab.Folder)) || Selected(tab) is not { } sources) return;
        var folder = tab.Folder;
        var target = workspace.Target?.Current.Folder;
        if (target is not null && IsInArchive(target)) return;
        target ??= folder.OnDisk;
        var title = (move ? "Move " : "Copy ") + (sources.Count == 1 ? $"'{sources[0].Name}'" : Count(sources.Count)) + " to";
        var text = await AskTextAsync(
            title,
            move ? "Move" : "Copy",
            TargetInput.Suggest(sources, target),
            t => TargetInput.Read(t, sources, folder, move) is null ? "This cannot be a path." : null);
        if (text is null) return;
        await RunAsync(tab, TargetInput.Read(text, sources, folder, move)!);
    }

    private async Task DeleteAsync(string title, string action, bool danger, Func<IReadOnlyList<EntryPath>, OperationRequest> request)
    {
        var tab = workspace.Active.Current;
        if (IsInArchive(tab.Folder) || Selected(tab) is not { } sources) return;
        var confirm = new DialogButton(action, IsDefault: true, IsDanger: danger);
        var names = sources.Take(NamesShown).Select(s => s.Name);
        var answer = await dialogs.AskAsync(new Dialog
        {
            Title = title,
            Message = danger ? $"{Count(sources.Count)} in {tab.Folder}. This cannot be undone." : $"{Count(sources.Count)} in {tab.Folder}",
            Details = [.. names, .. sources.Count > NamesShown ? [$"and {sources.Count - NamesShown} more"] : Array.Empty<string>()],
            Buttons = [confirm, new DialogButton("Cancel")],
        });
        if (answer == confirm) await RunAsync(tab, request(sources));
    }

    /// <summary>The marked entries or the one at the cursor; null, with a notice, when there are none.</summary>
    private IReadOnlyList<EntryPath>? Selected(FolderTab tab)
    {
        if (tab.Browser.Folder is { } folder && tab.Browser.View.Targets is { Count: > 0 } targets) return [.. targets.Select(t => folder.Child(t.Name))];
        notify("There is nothing to work on: mark something, or move to it.");
        return null;
    }

    /// <param name="tab">Where the sources were marked; null when they come from elsewhere.</param>
    private async Task RunAsync(FolderTab? tab, OperationRequest request)
    {
        var folder = tab?.Folder;
        var operation = operations.Enqueue(request);
        await operation.Finished;

        // The panes watch their folders, but not every disk can be watched.
        var changed = request.Sources.Select(s => s.Parent).Append(request.TargetFolder).OfType<EntryPath>().ToHashSet();
        await Task.WhenAll(workspace.Panes.Select(p => p.Current.Browser).Where(b => b.Folder is { } shown && changed.Contains(shown)).Select(b => b.RefreshAsync()));
        Changed?.Invoke();

        if (tab is not null && operation.State == OperationState.Done && folder!.Equals(tab.Browser.Folder)) tab.Browser.View.Unmark(request.Sources.Select(s => s.Name));
        notify(Summary(operation));
        if (operation.State == OperationState.Failed) await dialogs.TellAsync("The operation stopped", operation.Errors[^1].Message);
    }

    private static string Summary(Operation operation)
    {
        var request = operation.Request;
        var done = request.Kind switch
        {
            OperationKind.Copy => "copying",
            OperationKind.Move => request.NewName is not null && request.TargetFolder!.Equals(request.Sources[0].Parent) ? "renaming" : "moving",
            OperationKind.Trash => "moving to the trash:",
            OperationKind.Pack => "packing",
            _ => "deleting",
        };
        return operation.State switch
        {
            OperationState.Cancelled => "Cancelled. What was already done stays.",
            OperationState.Failed => "Stopped because of a problem.",
            _ when operation.Errors.Count > 0 => $"Finished, but skipped {Count(operation.Errors.Count)} with problems.",
            _ => $"Finished {done} {(request.Sources.Count == 1 ? $"'{request.Sources[0].Name}'" : Count(request.Sources.Count))}{(operation.Skipped > 0 ? $", {operation.Skipped} skipped" : "")}",
        };
    }

    private async Task<string?> AskTextAsync(
        string title, string action, string text, Func<string, string?> check, int? selected = null, string? message = null, string? problem = null)
    {
        var confirm = new DialogButton(action, IsDefault: true, Checks: true);
        var dialog = new Dialog
        {
            Title = title,
            Message = message,
            HasInput = true,
            Input = text,
            Selected = selected,
            Check = check,
            Problem = problem,
            Buttons = [confirm, new DialogButton("Cancel")],
        };
        return await dialogs.AskAsync(dialog) == confirm ? dialog.Input : null;
    }
}
