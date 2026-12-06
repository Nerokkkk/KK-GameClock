using GameClock.Models;

namespace GameClock.Core;

public readonly record struct PxPoint(int X, int Y);
public readonly record struct PxSize(int Width, int Height);

public readonly record struct PxRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
}

/// <summary>
/// "모서리 + 여백" 위치 계산 (순수 함수, 모두 물리 픽셀 기준).
/// Left/Top/Right/Bottom 앵커는 해당 모서리에서 안쪽으로의 여백, Center 앵커는 중앙에서의 이동량이다.
/// </summary>
public static class AnchorMath
{
    public static PxPoint ToPosition(PxRect monitor, PxSize window, Anchor anchor, int offsetX, int offsetY)
    {
        var (col, row) = Split(anchor);

        var x = col switch
        {
            0 => monitor.Left + offsetX,
            1 => monitor.Left + (monitor.Width - window.Width) / 2 + offsetX,
            _ => monitor.Right - window.Width - offsetX,
        };
        var y = row switch
        {
            0 => monitor.Top + offsetY,
            1 => monitor.Top + (monitor.Height - window.Height) / 2 + offsetY,
            _ => monitor.Bottom - window.Height - offsetY,
        };
        return new PxPoint(x, y);
    }

    /// <summary>드래그가 끝난 창 위치에서 가장 가까운 앵커와 여백을 역산한다.</summary>
    public static (Anchor Anchor, int OffsetX, int OffsetY) FromPosition(PxRect monitor, PxSize window, PxPoint position)
    {
        var centerX = position.X + window.Width / 2;
        var centerY = position.Y + window.Height / 2;

        var col = Third(centerX - monitor.Left, monitor.Width);
        var row = Third(centerY - monitor.Top, monitor.Height);

        var offsetX = col switch
        {
            0 => position.X - monitor.Left,
            1 => position.X - (monitor.Left + (monitor.Width - window.Width) / 2),
            _ => monitor.Right - window.Width - position.X,
        };
        var offsetY = row switch
        {
            0 => position.Y - monitor.Top,
            1 => position.Y - (monitor.Top + (monitor.Height - window.Height) / 2),
            _ => monitor.Bottom - window.Height - position.Y,
        };
        return ((Anchor)(row * 3 + col), offsetX, offsetY);
    }

    private static (int Col, int Row) Split(Anchor anchor) => ((int)anchor % 3, (int)anchor / 3);

    private static int Third(int value, int total)
    {
        if (total <= 0) return 0;
        if (value < total / 3) return 0;
        return value < total * 2 / 3 ? 1 : 2;
    }
}
