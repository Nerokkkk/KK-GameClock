using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameClock.Services;

/// <summary>작업표시줄 트레이 아이콘과 우클릭 메뉴.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _iconImage;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly ToolStripMenuItem _autostartItem;

    public TrayIconService()
    {
        _iconImage = DrawClockIcon();

        _toggleItem = new ToolStripMenuItem("시계 숨기기", null, (_, _) => ToggleVisibilityRequested?.Invoke());
        _autostartItem = new ToolStripMenuItem("부팅 시 자동 실행") { CheckOnClick = false };
        _autostartItem.Click += (_, _) => AutostartToggleRequested?.Invoke(!_autostartItem.Checked);

        _menu = new ContextMenuStrip();
        _menu.Items.Add("설정 열기", null, (_, _) => OpenSettingsRequested?.Invoke());
        _menu.Items.Add(_toggleItem);
        _menu.Items.Add(_autostartItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("종료", null, (_, _) => ExitRequested?.Invoke());

        _icon = new NotifyIcon { Icon = _iconImage, Text = "GameClock", ContextMenuStrip = _menu, Visible = true };
        _icon.DoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
    }

    public event Action? OpenSettingsRequested;
    public event Action? ToggleVisibilityRequested;
    public event Action<bool>? AutostartToggleRequested;
    public event Action? ExitRequested;

    public void SetAutostartChecked(bool isChecked) => _autostartItem.Checked = isChecked;

    public void SetHiddenState(bool isHidden) => _toggleItem.Text = isHidden ? "시계 보이기" : "시계 숨기기";

    public void ShowBalloon(string message)
        => _icon.ShowBalloonTip(4000, "GameClock", message, ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _iconImage.Dispose();
    }

    private static Icon DrawClockIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var face = new SolidBrush(Color.FromArgb(30, 41, 59));
            using var ring = new Pen(Color.White, 2.5f);
            using var hands = new Pen(Color.White, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.FillEllipse(face, 2, 2, 28, 28);
            g.DrawEllipse(ring, 2, 2, 28, 28);
            g.DrawLine(hands, 16, 16, 16, 7);
            g.DrawLine(hands, 16, 16, 22, 19);
        }

        // GetHicon으로 만든 핸들을 복제해 관리되는 Icon으로 바꾸고 원본 핸들은 해제한다.
        var handle = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
