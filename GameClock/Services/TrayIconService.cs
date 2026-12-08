using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using GameClock.Models;

namespace GameClock.Services;

/// <summary>작업표시줄 트레이 아이콘과 우클릭 메뉴.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _iconImage;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly ToolStripMenuItem _autostartItem;
    private readonly ToolStripMenuItem _shutdownStatusItem;
    private readonly ToolStripMenuItem _cancelItem;
    private readonly ToolStripMenuItem _snoozeItem;
    private readonly ToolStripMenuItem _countdownStatusItem;
    private readonly ToolStripMenuItem _stopCountdownItem;
    private readonly ToolStripMenuItem _snoozeCountdownItem;
    private readonly ToolStripSeparator _shutdownSeparator;

    public TrayIconService()
    {
        _iconImage = DrawClockIcon();

        _toggleItem = new ToolStripMenuItem("시계 숨기기", null, (_, _) => ToggleVisibilityRequested?.Invoke());
        _autostartItem = new ToolStripMenuItem("부팅 시 자동 실행") { CheckOnClick = false };
        _autostartItem.Click += (_, _) => AutostartToggleRequested?.Invoke(!_autostartItem.Checked);

        _shutdownStatusItem = new ToolStripMenuItem { Enabled = false, Available = false };
        _cancelItem = new ToolStripMenuItem("이번 종료 취소", null, (_, _) => CancelShutdownRequested?.Invoke()) { Available = false };
        _snoozeItem = new ToolStripMenuItem("미루기", null, (_, _) => SnoozeShutdownRequested?.Invoke()) { Available = false };
        _countdownStatusItem = new ToolStripMenuItem { Enabled = false, Available = false };
        _stopCountdownItem = new ToolStripMenuItem("카운트다운 정지", null, (_, _) => StopCountdownRequested?.Invoke()) { Available = false };
        _snoozeCountdownItem = new ToolStripMenuItem("카운트다운 미루기", null, (_, _) => SnoozeCountdownRequested?.Invoke()) { Available = false };
        _shutdownSeparator = new ToolStripSeparator { Available = false };

        _menu = new ContextMenuStrip();
        _menu.Items.AddRange(new ToolStripItem[]
        {
            _shutdownStatusItem, _cancelItem, _snoozeItem,
            _countdownStatusItem, _stopCountdownItem, _snoozeCountdownItem,
            _shutdownSeparator,
        });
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
    public event Action? CancelShutdownRequested;
    public event Action? SnoozeShutdownRequested;
    public event Action? StopCountdownRequested;
    public event Action? SnoozeCountdownRequested;

    /// <param name="status">예약 상태 문구. null이면 예약 항목을 숨긴다.</param>
    public void SetShutdownStatus(string? status, bool canCancel, int snoozeMinutes, HotkeySettings hotkeys)
    {
        var hasReservation = status is not null;
        _shutdownStatusItem.Text = status ?? "";
        _shutdownStatusItem.Available = hasReservation;
        _cancelItem.Available = hasReservation && canCancel;
        _snoozeItem.Available = hasReservation && canCancel;
        _snoozeItem.Text = $"{snoozeMinutes}분 미루기  ({hotkeys.Snooze})";
        _cancelItem.Text = $"이번 종료 취소  ({hotkeys.Cancel})";
        UpdateHeader();
    }

    /// <param name="status">카운트다운 상태 문구. null이면 카운트다운 항목을 숨긴다.</param>
    public void SetCountdownStatus(string? status, bool canSnooze, int snoozeMinutes, HotkeySettings hotkeys)
    {
        var hasCountdown = status is not null;
        _countdownStatusItem.Text = status ?? "";
        _countdownStatusItem.Available = hasCountdown;
        _stopCountdownItem.Available = hasCountdown;
        _stopCountdownItem.Text = $"카운트다운 정지  ({hotkeys.Cancel})";
        _snoozeCountdownItem.Available = hasCountdown && canSnooze;
        _snoozeCountdownItem.Text = $"카운트다운 {snoozeMinutes}분 미루기  ({hotkeys.Snooze})";
        UpdateHeader();
    }

    // 아이콘 설명은 종료 예약을 우선해 하나만 보여준다.
    private void UpdateHeader()
    {
        var status = _shutdownStatusItem.Available ? _shutdownStatusItem.Text
            : _countdownStatusItem.Available ? _countdownStatusItem.Text : null;
        _shutdownSeparator.Available = status is not null;
        _icon.Text = status is null ? "GameClock" : $"GameClock - {status}";
    }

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
