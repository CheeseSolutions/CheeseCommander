using System.ComponentModel;
using Avalonia.Media.Imaging;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseCommander.Core.Viewing;

namespace CheeseCommander.App.Viewing;

/// <summary>The viewer: one file as text, hex or an image.</summary>
internal sealed class ViewerViewModel(IFileSystem files) : INotifyPropertyChanged, IDisposable
{
    private static readonly HashSet<string> ImageTypes = new(["png", "jpg", "jpeg", "gif", "bmp", "webp", "ico"], StringComparer.OrdinalIgnoreCase);

    /// <summary>A larger one is hardly an image, and its pixels would fill the memory.</summary>
    private const long LargestImage = 200L * 1024 * 1024;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Null until the first file is open.</summary>
    public FileText? Content { get; private set; }

    /// <summary>Null when the file is not an image that can be shown.</summary>
    public Bitmap? Image { get; private set; }

    public string Title { get; private set; } = "";

    public ViewMode Mode { get; private set; }

    public bool IsImage => Mode == ViewMode.Image;

    public bool HasImage => Image is not null;

    public string Info => Content is null ? "" : string.Join(", ", new[]
    {
        SizeText.Format(Content.Length),
        IsImage ? $"{Image!.PixelSize.Width} × {Image.PixelSize.Height}" : Mode == ViewMode.Hex ? "Hex" : KindText(Content.Kind),
    });

    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not read it.</exception>
    public async Task OpenAsync(EntryPath file)
    {
        var stream = await files.OpenReadAsync(file);
        FileText content;
        try
        {
            content = await Task.Run(() => new FileText(stream));
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
        var image = ImageTypes.Contains(Path.GetExtension(file.Name).TrimStart('.')) && content.Length <= LargestImage ? await ReadImageAsync(file) : null;
        Close();
        (Content, Image, Title) = (content, image, file.ToString());
        Show(image is not null ? ViewMode.Image : content.LooksBinary ? ViewMode.Hex : ViewMode.Text);
    }

    public void ShowText() => Show(ViewMode.Text);

    public void ShowHex() => Show(ViewMode.Hex);

    public void ShowImage()
    {
        if (HasImage) Show(ViewMode.Image);
    }

    /// <summary>Lets go of the file, so that others can delete it.</summary>
    public void Close()
    {
        Content?.Dispose();
        var image = Image;
        (Content, Image) = (null, null);
        Mode = ViewMode.Text;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        image?.Dispose();
    }

    public void Dispose() => Close();

    private static string KindText(TextKind kind) => kind switch
    {
        TextKind.Utf8 => "UTF-8",
        TextKind.Latin1 => "Latin-1",
        _ => "UTF-16",
    };

    private void Show(ViewMode mode)
    {
        Mode = mode;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    private async Task<Bitmap?> ReadImageAsync(EntryPath file)
    {
        try
        {
            await using var stream = await files.OpenReadAsync(file);
            return await Task.Run(() => new Bitmap(stream));
        }
#pragma warning disable CA1031 // The decoder has no exception of its own; the bytes are shown instead.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
