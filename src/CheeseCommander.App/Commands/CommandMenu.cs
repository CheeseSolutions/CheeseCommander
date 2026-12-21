using Avalonia.Controls;
using CheeseCommander.Core.Commands;

namespace CheeseCommander.App.Commands;

/// <summary>Menus made from the commands. They follow changes of the keys.</summary>
internal static class CommandMenu
{
    /// <summary>All commands, one submenu per group.</summary>
    /// <param name="run">Runs the chosen one.</param>
    public static MenuFlyout All(Keymap keymap, Action<Command> run) => Create(keymap, menu =>
    {
        foreach (var group in keymap.Commands.GroupBy(c => c.Group))
        {
            var item = new MenuItem { Header = group.Key };
            foreach (var command in group) item.Items.Add(Item(keymap, command, run));
            menu.Items.Add(item);
        }
    });

    /// <summary>What can be done with the rows of a list.</summary>
    public static MenuFlyout ForRows(Keymap keymap, Action<Command> run) => Create(keymap, menu =>
    {
        foreach (var command in keymap.Commands.Where(c => c.Group == "Files")) menu.Items.Add(Item(keymap, command, run));
    });

    private static MenuFlyout Create(Keymap keymap, Action<MenuFlyout> fill)
    {
        var menu = new MenuFlyout();
        fill(menu);
        // Not when it opens: its size is taken before that.
        keymap.Changed += () =>
        {
            menu.Items.Clear();
            fill(menu);
        };
        return menu;
    }

    private static MenuItem Item(Keymap keymap, Command command, Action<Command> run)
    {
        var item = new MenuItem
        {
            Header = command.Name,
            InputGesture = keymap.KeysOf(command) is [var key, ..] ? KeyNames.ToGesture(key) : null,
        };
        item.Click += (_, _) => run(command);
        return item;
    }
}
