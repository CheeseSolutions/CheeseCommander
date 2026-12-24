using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;

namespace CheeseCommander.App.Tests;

/// <summary>Archives as folders in the real window. <c>a.zip</c> has <c>docs/b.txt</c>.</summary>
public sealed class ArchiveTests : IDisposable
{
    private readonly TestWindow _app = new();

    public ArchiveTests()
    {
        using var zip = ZipFile.Open(_app.In("a.zip"), ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("docs/b.txt").Open());
        writer.Write("from the archive");
    }

    private FolderBrowser Browser => _app.ViewModel.Workspace.Active.Current.Browser;

    [AvaloniaFact]
    public async Task Enter_goes_into_an_archive_and_backspace_out_again()
    {
        await EnterAsync();
        Assert.Equal("docs", Browser.View.Rows[^1].Name);

        _app.Press(PhysicalKey.Backspace);
        await TestWindow.UntilAsync(() => Browser.Folder is { Container: null });
        Assert.Equal("a.zip", Browser.View.Current!.Name);
    }

    [AvaloniaFact]
    public async Task F5_copies_out_and_enter_views()
    {
        await EnterAsync();
        Assert.True(await Browser.OpenAsync(Browser.Folder!.Child("docs"), "b.txt"));

        _app.Press(PhysicalKey.F5);
        Assert.Equal(_app.In("b.txt"), _app.Dialog.Input);
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => _app.ViewModel.Status == "Finished copying 'b.txt'");
        Assert.Equal("from the archive", File.ReadAllText(_app.In("b.txt")));

        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => _app.ViewModel.Page == Page.Viewer);
        Assert.Equal(16, _app.ViewModel.Viewer.Content!.Length);
    }

    [AvaloniaFact]
    public async Task What_would_change_an_archive_says_that_it_cannot()
    {
        await EnterAsync();
        foreach (var (key, shift) in new[]
        {
            (PhysicalKey.F4, false), (PhysicalKey.F4, true), (PhysicalKey.F6, false), (PhysicalKey.F6, true),
            (PhysicalKey.F7, false), (PhysicalKey.F8, false), (PhysicalKey.F8, true),
        })
        {
            _app.ViewModel.Notify("");
            _app.Press(key, shift ? RawInputModifiers.Shift : RawInputModifiers.None);
            Assert.Contains("rchives", _app.ViewModel.Status, StringComparison.Ordinal);
            Assert.Null(_app.ViewModel.Dialogs.Current);
        }

        // The other way round: files cannot be copied into it.
        _app.ViewModel.Workspace.Cycle(1);
        await _app.OpenAsync("", "dir");
        _app.ViewModel.Notify("");
        _app.Press(PhysicalKey.F5);
        Assert.Contains("rchives", _app.ViewModel.Status, StringComparison.Ordinal);
        Assert.Null(_app.ViewModel.Dialogs.Current);
    }

    [AvaloniaFact]
    public async Task Alt_f5_packs_what_is_marked()
    {
        await _app.OpenAsync("", "dir");
        _app.Press(PhysicalKey.F5, RawInputModifiers.Alt);
        Assert.Equal(_app.In("dir.zip"), _app.Dialog.Input);
        _app.Dialog.Input = _app.In("dir.txt");
        _app.Dialog.ChooseDefault();
        Assert.NotNull(_app.Dialog.Problem);
        _app.Dialog.Input = "dir.tar.gz";
        _app.Dialog.ChooseDefault();
        await TestWindow.UntilAsync(() => _app.ViewModel.Status == "Finished packing 'dir'");
        Assert.Contains(Browser.View.Rows, r => r.Name == "dir.tar.gz");
    }

    public void Dispose() => _app.Dispose();

    private async Task EnterAsync()
    {
        await _app.OpenAsync("", "a.zip");
        _app.Press(PhysicalKey.Enter);
        await TestWindow.UntilAsync(() => Browser.Folder is { Container: not null });
        Assert.Equal(EntryPath.RootOf(EntryPath.Local(_app.In("a.zip"))), Browser.Folder);
    }
}
