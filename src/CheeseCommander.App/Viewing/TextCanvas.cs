using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using CheeseCommander.Core.Viewing;
using CheeseSolutions.Avalonia;

namespace CheeseCommander.App.Viewing;

/// <summary>Draws the rows of a <see cref="FileText"/> that are on the screen. The scroll bar is a place in the file.</summary>
public sealed class TextCanvas : Control
{
    private const double TextSize = 13;
    private const double Gap = 12;
    private const int WheelRows = 3;

    private static readonly Typeface Mono = new(Fonts.Mono);

    private readonly ScrollBar _scroll = new() { Orientation = Orientation.Vertical, AllowAutoHide = false };
    private readonly Size _cell;
    private FileText? _content;
    private bool _hex;
    private long _top;
    private IReadOnlyList<TextRow> _rows = [];
    private bool _updating;

    static TextCanvas()
    {
        FocusableProperty.OverrideDefaultValue<TextCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<TextCanvas>(true);
    }

    public TextCanvas()
    {
        var sample = Format(new string('0', 100), Brushes.Black);
        _cell = new Size(sample.Width / 100, Math.Ceiling(sample.Height * 1.15));
        LogicalChildren.Add(_scroll);
        VisualChildren.Add(_scroll);
        _scroll.ValueChanged += (_, _) => OnScrolled();
    }

    /// <summary>The rows on the screen (tests).</summary>
    internal IReadOnlyList<TextRow> Rows => _rows;

    private int RowCount => Math.Max(1, (int)(Bounds.Height / _cell.Height));

    private int Columns => Math.Max(20, (int)((Bounds.Width - (2 * Gap) - _scroll.Bounds.Width) / _cell.Width));

    /// <summary>Starts at the top.</summary>
    internal void Show(FileText? content, bool hex)
    {
        (_content, _hex) = (content, hex);
        MoveTo(content is null ? 0 : FirstPlace);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brush(ThemeKeys.Background), new Rect(Bounds.Size));
        var text = Brush(ThemeKeys.Text);
        for (var i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Text.Length > 0) context.DrawText(Format(_rows[i].Text, text), new Point(Gap, i * _cell.Height));
        }
    }

    /// <returns>True when the key moved the text.</returns>
    internal bool Press(Key key)
    {
        if (_content is not { } content) return false;
        switch (key)
        {
            case Key.Up:
                Move(-1);
                break;
            case Key.Down:
                Move(1);
                break;
            case Key.PageUp:
                Move(-(RowCount - 1));
                break;
            case Key.PageDown or Key.Space:
                Move(RowCount - 1);
                break;
            case Key.Home:
                MoveTo(FirstPlace);
                break;
            case Key.End:
                MoveTo(LastTop(content));
                break;
            default:
                return false;
        }
        return true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _scroll.Measure(availableSize);
        return new Size(
            double.IsFinite(availableSize.Width) ? availableSize.Width : 600,
            double.IsFinite(availableSize.Height) ? availableSize.Height : 400);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = _scroll.DesiredSize.Width;
        _scroll.Arrange(new Rect(finalSize.Width - width, 0, width, finalSize.Height));
        return finalSize;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        MoveTo(_top);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Move((int)Math.Round(-e.Delta.Y * WheelRows));
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(NavigationMethod.Pointer);
    }

    private long FirstPlace => _hex ? 0 : _content?.Start ?? 0;

    private void Move(int rows)
    {
        if (_content is not { } content || rows == 0) return;
        if (rows < 0)
        {
            MoveTo(Back(content, _top, -rows));
            return;
        }
        // Not beyond the last page.
        var target = _hex ? _top + ((long)rows * FileText.HexBytes) : content.TextRows(_top, rows, Columns) is [.., var last] ? last.Next : _top;
        MoveTo(Math.Min(target, LastTop(content)));
    }

    private long LastTop(FileText content) => Back(content, content.Length, RowCount);

    private long Back(FileText content, long place, int rows)
    {
        if (!_hex) return content.TextBack(place, rows, Columns);
        // Rows start at whole multiples; the last one can be short.
        var row = (place + FileText.HexBytes - 1) / FileText.HexBytes;
        return Math.Max(0, row - rows) * FileText.HexBytes;
    }

    private void MoveTo(long place)
    {
        _top = place;
        _updating = true;
        if (_content is { } content && Bounds.Height > 0)
        {
            _rows = _hex ? content.HexRows(place, RowCount + 1) : content.TextRows(place, RowCount + 1, Columns);
            var last = LastTop(content);
            _scroll.Maximum = last;
            _scroll.ViewportSize = Math.Max(1, content.Length - last);
            _scroll.LargeChange = _scroll.ViewportSize;
            _scroll.IsVisible = last > FirstPlace;
            _scroll.Value = place;
        }
        else
        {
            _rows = [];
            _scroll.IsVisible = false;
        }
        _updating = false;
        InvalidateVisual();
    }

    private void OnScrolled()
    {
        if (_updating || _content is not { } content) return;
        var place = (long)_scroll.Value;
        // The bar can point into the middle of a row.
        MoveTo(place >= (long)_scroll.Maximum ? LastTop(content) : Back(content, place, 1));
    }

    private static FormattedText Format(string text, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, TextSize, brush);

    private IBrush Brush(string key) => this.TryFindResource(key, out var value) && value is IBrush brush ? brush : Brushes.Gray;
}
