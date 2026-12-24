using System.Globalization;
using Avalonia.Threading;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Operations;

namespace CheeseCommander.App.Dialogs;

/// <summary>
/// Shows one question at a time. Those of the file operations come at any moment, and wait until the user is done with
/// the one on the screen.
/// </summary>
internal sealed class DialogQueue : IOperationPrompts
{
    private readonly List<Dialog> _dialogs = [];

    /// <summary><see cref="Current"/> changed.</summary>
    public event Action? Changed;

    public Dialog? Current => _dialogs.FirstOrDefault();

    /// <param name="first">Shows it now, over the current one.</param>
    /// <returns>The chosen button; null after Escape, or when cancelled.</returns>
    public async Task<DialogButton?> AskAsync(Dialog dialog, bool first = false, CancellationToken cancellationToken = default)
    {
        _dialogs.Insert(first ? 0 : _dialogs.Count, dialog);
        if (Current == dialog) Changed?.Invoke();
        await using var _ = cancellationToken.Register(() => Dispatcher.UIThread.Post(() => dialog.Choose(null)));
        var answer = await dialog.Answer;
        var shown = Current == dialog;
        _dialogs.Remove(dialog);
        if (shown) Changed?.Invoke();
        return answer;
    }

    public Task TellAsync(string title, string message) =>
        AskAsync(new Dialog { Title = title, Message = message, Buttons = [new DialogButton("OK", IsDefault: true)] });

    public Task<ConflictAnswer> AskConflictAsync(Conflict conflict, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            // The safe choice is the default: the question can come while the user presses Enter for something else.
            var skip = new DialogButton("_Skip", IsDefault: true);
            var overwrite = new DialogButton("_Overwrite", IsDanger: true);
            var older = new DialogButton("Overwrite o_lder", IsDanger: true);
            var both = new DialogButton("_Keep both");
            var dialog = new Dialog
            {
                Title = $"'{conflict.Target.Name}' already exists",
                Message = conflict.CanOverwrite ? $"In {conflict.Target.Parent}" : $"In {conflict.Target.Parent}. One is a folder and the other a file, so it cannot be overwritten.",
                Details = [$"New: {Facts(conflict.SourceEntry, conflict.TargetEntry)}", $"Existing: {Facts(conflict.TargetEntry, conflict.SourceEntry)}"],
                CheckBoxText = "Do the same for all",
                Buttons = [skip, both, .. conflict.CanOverwrite ? new[] { overwrite, older } : [], new DialogButton("Cancel")],
            };
            var answer = await AskAsync(dialog, cancellationToken: cancellationToken);
            var choice = answer == skip ? ConflictChoice.Skip
                : answer == overwrite ? ConflictChoice.Overwrite
                : answer == older ? ConflictChoice.OverwriteOlder
                : answer == both ? ConflictChoice.KeepBoth
                : ConflictChoice.Cancel;
            return new ConflictAnswer(choice, dialog.IsChecked);
        });

    public Task<ErrorAnswer> AskErrorAsync(OperationError problem, CancellationToken cancellationToken) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var skip = new DialogButton("_Skip", IsDefault: true);
            var retry = new DialogButton("_Try again");
            var administrator = new DialogButton("As _administrator");
            var dialog = new Dialog
            {
                Title = $"Problem with '{problem.Path.Name}'",
                Message = problem.Message,
                Details = [problem.Path.ToString()],
                CheckBoxText = "Skip all further problems",
                Buttons = [skip, retry, .. problem.CanBeAdministrator ? new[] { administrator } : [], new DialogButton("Cancel")],
            };
            var answer = await AskAsync(dialog, cancellationToken: cancellationToken);
            var choice = answer == skip ? ErrorChoice.Skip : answer == retry ? ErrorChoice.Retry
                : answer == administrator ? ErrorChoice.AsAdministrator
                : ErrorChoice.Cancel;
            return new ErrorAnswer(choice, dialog.IsChecked);
        });

    private static string Facts(FileEntry entry, FileEntry other) =>
        (entry.IsFolder ? "folder" : SizeText.Format(entry.Size ?? 0))
        + entry.Modified.ToLocalTime().ToString(", yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
        + (entry.Modified > other.Modified ? " (newer)" : "");
}
