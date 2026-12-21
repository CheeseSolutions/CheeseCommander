namespace CheeseCommander.App.Dialogs;

/// <param name="IsDefault">Enter chooses it, and it has the focus when nothing is typed.</param>
internal sealed record DialogButton(string Text, bool IsDefault = false, bool IsDanger = false, bool Checks = false);
