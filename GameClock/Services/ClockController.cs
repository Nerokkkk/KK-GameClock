using System;
using System.Linq;

using GameClock.Core;
using GameClock.Models;
using GameClock.Views;

namespace GameClock.Services;

/// <summary>
/// 맨 앞 창 정보 · 설정 · 사용자 숨김 · 설정창 미리보기를 종합해 오버레이를 보이거나 숨긴다.
/// 미리보기 중에는 게임 감지를 무시하고 선택한 프로필을 편집 모드로 띄운다.
/// </summary>
public sealed class ClockController
{
    private readonly ConfigService _config;
    private readonly OverlayWindow _overlay;
    private ForegroundInfo? _foreground;
    private string? _previewExe;
    private PxRect? _previewMonitor;
    private bool _isUserHidden;

    public ClockController(ConfigService config, OverlayWindow overlay)
    {
        _config = config;
        _overlay = overlay;
        _config.Changed += Refresh;
        _overlay.PositionDragged += OnPositionDragged;
    }

    public bool IsUserHidden => _isUserHidden;

    public event Action? VisibilityChanged;

    public void OnForeground(ForegroundInfo? foreground)
    {
        _foreground = foreground;
        Refresh();
    }

    public void ToggleUserHidden()
    {
        _isUserHidden = !_isUserHidden;
        VisibilityChanged?.Invoke();
        Refresh();
    }

    /// <param name="exeName">미리보기할 프로필의 exe. null이면 미리보기 종료.</param>
    public void SetPreview(string? exeName)
    {
        _previewExe = exeName is null ? null : ProfileNormalizer.NormalizeExe(exeName);
        if (exeName is null)
        {
            // 설정창이 떠 있던 동안의 맨 앞 창 정보는 낡았으므로 버리고 다음 감지를 기다린다.
            _previewMonitor = null;
            _foreground = null;
        }

        _overlay.SetEditMode(exeName is not null);
        Refresh();
    }

    private void Refresh()
    {
        if (_previewExe is not null)
        {
            var preview = FindProfile(_previewExe);
            if (preview is null) _overlay.HideOverlay();
            else _overlay.Present(preview, _previewMonitor ?? NativeMethods.GetPrimaryMonitor());
            return;
        }

        if (_isUserHidden || _foreground is null)
        {
            _overlay.HideOverlay();
            return;
        }

        var profile = FindProfile(_foreground.ExeName);
        if (profile is null)
        {
            _overlay.HideOverlay();
            return;
        }

        _overlay.Present(profile, NativeMethods.GetMonitorOfWindow(_foreground.Hwnd));
    }

    private GameProfile? FindProfile(string exeName)
    {
        var normalized = ProfileNormalizer.NormalizeExe(exeName);
        return _config.Current.Games.FirstOrDefault(g => g.ExeName == normalized);
    }

    private void OnPositionDragged(Anchor anchor, int offsetX, int offsetY, PxRect monitor)
    {
        var exe = _previewExe;
        if (exe is null) return;

        _previewMonitor = monitor;
        _config.Update(c => c with
        {
            Games = c.Games
                .Select(g => g.ExeName == exe ? g with { Anchor = anchor, OffsetX = offsetX, OffsetY = offsetY } : g)
                .ToList(),
        });
    }
}
