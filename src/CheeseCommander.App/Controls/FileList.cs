using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CheeseCommander.Core.Files;
using CheeseCommander.Core.Listing;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App.Controls;

/// <summary>
/// The rows of a <see cref="FolderView"/> in columns, drawn directly: the cost depends on the rows on the screen, not on
/// the folder's size. The view holds all state; this draws it and turns keys and the mouse into calls on it.
/// </summary>
public sealed class FileList : Control
{
    public const double RowHeight = 22;
    public const double HeaderHeight = 24;
    private const double Gap = 8;
    private const double IconSize = 15;
    private const double TextSize = 13;
    private const int WheelRows = 3;
    private const double DragDistance = 5;

    private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(1);

    private readonly ScrollBar _scroll = new() { Orientation = Orientation.Vertical, AllowAutoHide = false, SmallChange = 1 };
    private FolderView? _view;
    private int _cursor;
    private string _typed = "";
    private long _typedAt;
    private (PointerPressedEventArgs Event, int Row)? _pressed;

    static FileList()
    {
        FocusableProperty.OverrideDefaultValue<FileList>(true);
        ClipToBoundsProperty.OverrideDefaultValue<FileList>(true);
        AffectsRender<FileList>(IsKeyboardFocusWithinProperty);
    }

    public FileList()
    {
        LogicalChildren.Add(_scroll);
        VisualChildren.Add(_scroll);
        _scroll.ValueChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>Enter or a double click on a row.</summary>
    public event Action<FileEntry>? Opened;

    /// <summary>A folder was marked with Space, which also asks for its size.</summary>
    public event Action<FileEntry>? SizeRequested;

    /// <summary>The mouse drags these rows away: the marked ones when it took one of them, otherwise the one it took.</summary>
    public event Action<PointerPressedEventArgs, IReadOnlyList<FileEntry>>? DragStarted;

    /// <summary>Where files over the list would go: a folder's row, -1 for the folder that is shown, null for none.</summary>
    public int? DropRow
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateVisual();
        }
    }

    public FolderView? View
    {
        get => _view;
        set
        {
            if (_view is not null) _view.Changed -= OnViewChanged;
            _view = value;
            if (_view is not null) _view.Changed += OnViewChanged;
            OnViewChanged();
        }
    }

    /// <summary>The first row on the screen.</summary>
    public int Top => (int)Math.Round(_scroll.Value);

    /// <summary>How many rows are wholly on the screen.</summary>
    public int PageSize => Math.Max(1, (int)((Bounds.Height - HeaderHeight) / RowHeight));

    public override void Render(DrawingContext context)
    {
        // Without a background the empty part would not take clicks.
        context.FillRectangle(Brush(ThemeKeys.Background), new Rect(Bounds.Size));
        var columns = Columns();
        if (_view is { } view)
        {
            var last = Math.Min(view.Rows.Count, Top + PageSize + 1);
            for (var row = Top; row < last; row++) DrawRow(context, view, row, columns);
        }
        DrawHeader(context, columns);
        if (DropRow is { } drop)
        {
            var area = drop >= 0 ? RowArea(drop, columns) : new Rect(0, HeaderHeight, Bounds.Width, Math.Max(0, Bounds.Height - HeaderHeight));
            context.DrawRectangle(null, new Pen(Brush(ThemeKeys.Accent), 2), area.Deflate(1));
        }
    }

    /// <summary>The row at a point, -1 when there is none.</summary>
    public int RowAt(Point point)
    {
        if (point.Y < HeaderHeight) return -1;
        var row = Top + (int)((point.Y - HeaderHeight) / RowHeight);
        return row < (_view?.Rows.Count ?? 0) ? row : -1;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _scroll.Measure(availableSize);
        return new Size(
            double.IsFinite(availableSize.Width) ? availableSize.Width : 400,
            double.IsFinite(availableSize.Height) ? availableSize.Height : 300);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = _scroll.DesiredSize.Width;
        _scroll.Arrange(new Rect(finalSize.Width - width, HeaderHeight, width, Math.Max(0, finalSize.Height - HeaderHeight)));
        return finalSize;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateScroll();
        ScrollToCursor();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _view is not { } view) return;
        var shift = e.KeyModifiers == KeyModifiers.Shift;
        if (e.KeyModifiers != KeyModifiers.None && !shift) return;

        int? target = e.Key switch
        {
            Key.Up => view.Cursor - 1,
            Key.Down => view.Cursor + 1,
            Key.PageUp => view.Cursor - PageSize,
            Key.PageDown => view.Cursor + PageSize,
            Key.Home => 0,
            Key.End => view.Rows.Count - 1,
            _ => null,
        };
        if (target is { } row)
        {
            if (shift && e.Key is (Key.Up or Key.Down))
            {
                view.ToggleMark(view.Cursor);
            }
            else if (shift)
            {
                view.MarkRange(view.Cursor, row);
            }
            view.MoveTo(row);
        }
        else if (e.Key == Key.Insert && !shift)
        {
            view.ToggleMark(view.Cursor);
            view.MoveTo(view.Cursor + 1);
        }
        else if (e.Key == Key.Space && !shift && !IsTyping)
        {
            view.ToggleMark(view.Cursor);
            if (view.Current is { IsFolder: true } folder && view.IsMarked(folder)) SizeRequested?.Invoke(folder);
        }
        else if (e.Key == Key.Enter && !shift && view.Current is { } current)
        {
            Opened?.Invoke(current);
        }
        else
        {
            return;
        }
        if (e.Key != Key.Space) _typed = "";
        e.Handled = true;
    }

    /// <summary>Typing jumps to the name that starts so.</summary>
    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || _view is null || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
        var text = IsTyping ? _typed + e.Text : e.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        // A letter that leads nowhere is dropped, so the next one still can.
        if (_view.JumpTo(text)) _typed = text;
        _typedAt = Stopwatch.GetTimestamp();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        var isRight = point.Properties.IsRightButtonPressed;
        if (e.Handled || _view is not { } view || !(isRight || point.Properties.IsLeftButtonPressed)) return;
        Focus(NavigationMethod.Pointer);
        e.Handled = true;

        if (point.Position.Y < HeaderHeight)
        {
            if (!isRight) view.SortBy(Columns().At(point.Position.X));
            return;
        }
        var row = RowAt(point.Position);
        if (row < 0) return;
        if (isRight)
        {
            // The menu that follows works on this row, or on the marked ones.
            view.MoveTo(row);
            return;
        }
        if (e.KeyModifiers == KeyModifiers.Shift) view.MarkRange(view.Cursor, row);
        if (e.KeyModifiers == KeyModifiers.Control) view.ToggleMark(row);
        view.MoveTo(row);
        if (e.ClickCount == 1 && e.KeyModifiers != KeyModifiers.Shift && view.Rows[row] != FolderView.Up) _pressed = (e, row);
        if (e.ClickCount == 2 && e.KeyModifiers == KeyModifiers.None) Opened?.Invoke(view.Rows[row]);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pressed is not { } pressed || _view is not { } view) return;
        if (Point.Distance(e.GetPosition(this), pressed.Event.GetPosition(this)) < DragDistance) return;
        _pressed = null;
        // The list may have changed under the pointer.
        if (view.Cursor != pressed.Row || view.Current is not { } entry || entry == FolderView.Up) return;
        DragStarted?.Invoke(pressed.Event, view.IsMarked(entry) ? view.Targets : [entry]);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressed = null;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _scroll.Value = Math.Clamp(_scroll.Value - (e.Delta.Y * WheelRows), 0, _scroll.Maximum);
        e.Handled = true;
    }

    private bool IsTyping => _typed.Length > 0 && Stopwatch.GetElapsedTime(_typedAt) < TypingPause;

    private void OnViewChanged()
    {
        UpdateScroll();
        // Only when it moved: marking or a refresh must not undo the user's scrolling.
        if (_view is not null && _view.Cursor != _cursor) ScrollToCursor();
        InvalidateVisual();
    }

    private void UpdateScroll()
    {
        _scroll.ViewportSize = PageSize;
        _scroll.LargeChange = PageSize;
        _scroll.Maximum = Math.Max(0, (_view?.Rows.Count ?? 0) - PageSize);
        _scroll.IsVisible = _scroll.Maximum > 0;
    }

    private void ScrollToCursor()
    {
        _cursor = _view?.Cursor ?? 0;
        if (_cursor < Top)
        {
            _scroll.Value = Math.Max(0, _cursor);
        }
        else if (_cursor >= Top + PageSize)
        {
            _scroll.Value = _cursor - PageSize + 1;
        }
    }

    private void DrawRow(DrawingContext context, FolderView view, int row, ColumnLayout columns)
    {
        var entry = view.Rows[row];
        var marked = view.IsMarked(entry);
        var area = RowArea(row, columns);
        if (marked) context.FillRectangle(Brush(ThemeKeys.AccentSoft), area);
        if (row == view.Cursor)
        {
            var outline = new Pen(Brush(IsKeyboardFocusWithin ? ThemeKeys.Accent : ThemeKeys.BorderStrong));
            context.DrawRectangle(null, outline, area.Deflate(0.5));
        }

        var text = Brush(marked ? ThemeKeys.Accent : entry.IsHidden ? ThemeKeys.TextFaint : ThemeKeys.Text);
        var muted = Brush(marked ? ThemeKeys.Accent : entry.IsHidden ? ThemeKeys.TextFaint : ThemeKeys.TextMuted);
        // The mark is a glyph too, not only a colour.
        var glyph = marked ? Icons.Check : EntryIcons.For(entry);
        DrawIcon(context, glyph, marked || (entry.IsHidden && !entry.IsFolder && !entry.IsBroken) ? muted : Brush(EntryIcons.ColourOf(entry)), area);

        var extension = columns.Extension > 0 ? entry.Extension : "";
        var name = extension.Length > 0 ? entry.Name[..^(extension.Length + 1)] : entry.Name;
        var nameStart = Gap + IconSize + Gap;
        DrawText(context, name, text, nameStart, columns.Name - nameStart, area);
        DrawText(context, extension, muted, columns.Name, columns.Extension, area);
        if (entry == FolderView.Up) return;
        DrawText(context, view.IsMeasuring(entry) ? "…" : entry.Size is { } size ? SizeText.Format(size) : "", muted, columns.Name + columns.Extension, columns.Size, area, right: true);
        DrawText(
            context,
            entry.Modified.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            muted,
            columns.Name + columns.Extension + columns.Size,
            columns.Modified,
            area);
    }

    private Rect RowArea(int row, ColumnLayout columns) => new(0, HeaderHeight + ((row - Top) * RowHeight), columns.Width, RowHeight);

    private void DrawHeader(DrawingContext context, ColumnLayout columns)
    {
        var area = new Rect(0, 0, Bounds.Width, HeaderHeight);
        context.FillRectangle(Brush(ThemeKeys.Surface), area);
        context.FillRectangle(Brush(ThemeKeys.Border), new Rect(0, HeaderHeight - 1, Bounds.Width, 1));
        Title("Name", SortColumn.Name, Gap, columns.Name - Gap);
        Title("Ext", SortColumn.Extension, columns.Name, columns.Extension);
        Title("Size", SortColumn.Size, columns.Name + columns.Extension, columns.Size, right: true);
        Title("Modified", SortColumn.Modified, columns.Name + columns.Extension + columns.Size, columns.Modified);

        void Title(string title, SortColumn column, double left, double width, bool right = false)
        {
            var sorted = _view?.Order.Column == column;
            if (sorted) title += _view!.Order.Descending ? " ▾" : " ▴";
            DrawText(context, title, Brush(sorted ? ThemeKeys.Text : ThemeKeys.TextMuted), left, width, area, right);
        }
    }

    private void DrawText(DrawingContext context, string text, IBrush brush, double left, double width, Rect area, bool right = false)
    {
        width -= Gap;
        if (text.Length == 0 || width <= 0) return;
        var line = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this)), TextSize, brush)
        {
            MaxTextWidth = width,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = right ? TextAlignment.Right : TextAlignment.Left,
        };
        context.DrawText(line, new Point(left, area.Y + ((area.Height - line.Height) / 2)));
    }

    private static void DrawIcon(DrawingContext context, Geometry glyph, IBrush brush, Rect area)
    {
        const double Scale = IconSize / Icon.GridSize;
        using (context.PushTransform(Matrix.CreateScale(Scale, Scale) * Matrix.CreateTranslation(Gap, area.Y + ((area.Height - IconSize) / 2))))
        {
            context.DrawGeometry(null, new Pen(brush, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), glyph);
        }
    }

    /// <summary>The theme's brushes change their colour in place, so what is drawn with them follows a theme switch.</summary>
    private IBrush Brush(string key) => this.TryFindResource(key, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    /// <summary>A narrow list drops the date first, then the extension.</summary>
    private ColumnLayout Columns()
    {
        var width = Bounds.Width - (_scroll.IsVisible ? _scroll.Bounds.Width : 0);
        var modified = width >= 380 ? 134d : 0;
        var extension = width >= 280 ? 64d : 0;
        const double Size = 76;
        return new ColumnLayout(Math.Max(0, width - modified - extension - Size), extension, Size, modified);
    }

    private readonly record struct ColumnLayout(double Name, double Extension, double Size, double Modified)
    {
        public double Width => Name + Extension + Size + Modified;

        public SortColumn At(double x) =>
            x < Name ? SortColumn.Name
            : x < Name + Extension ? SortColumn.Extension
            : x < Name + Extension + Size ? SortColumn.Size
            : SortColumn.Modified;
    }
}
