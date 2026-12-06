using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GameClock.Views;

/// <summary>외곽선을 지원하는 단일 행 텍스트. 외곽선 → 채우기 순으로 그려 글자 안쪽이 깎이지 않는다.</summary>
public sealed class OutlinedText : FrameworkElement
{
    private FormattedText? _formatted;
    private Geometry? _geometry;
    private Brush _fill = Brushes.White;
    private Pen? _outlinePen;
    private double _padding;

    public void Set(string text, FontFamily family, double size, bool isBold, Brush fill, Brush? outline)
    {
        var typeface = new Typeface(family, FontStyles.Normal, isBold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        _formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, size, fill, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        _fill = fill;
        var thickness = outline is null ? 0 : System.Math.Max(2, size / 7);
        _outlinePen = outline is null ? null : new Pen(outline, thickness) { LineJoin = PenLineJoin.Round };
        _padding = thickness / 2;
        _geometry = outline is null ? null : _formatted.BuildGeometry(new Point(_padding, _padding));

        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_formatted is null) return new Size(0, 0);
        return new Size(_formatted.WidthIncludingTrailingWhitespace + _padding * 2, _formatted.Height + _padding * 2);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_formatted is null) return;

        if (_geometry is not null && _outlinePen is not null)
        {
            drawingContext.DrawGeometry(null, _outlinePen, _geometry);
            drawingContext.DrawGeometry(_fill, null, _geometry);
            return;
        }

        drawingContext.DrawText(_formatted, new Point(_padding, _padding));
    }
}
