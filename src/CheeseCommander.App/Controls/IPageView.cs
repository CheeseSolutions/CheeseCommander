using Avalonia.Input;

namespace CheeseCommander.App.Controls;

/// <summary>A view that takes the place of the panes for a while.</summary>
internal interface IPageView
{
    /// <summary>The user is done with it.</summary>
    event Action? Closed;

    /// <summary>It is on the screen, and the focus belongs in it.</summary>
    void TakeFocus();

    /// <summary>Every key pressed in the window while it is open, before anything else sees it.</summary>
    void OnWindowKeyDown(KeyEventArgs e);
}
