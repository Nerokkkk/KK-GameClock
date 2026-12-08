using System;
using System.Linq;

using GameClock.Core;
using GameClock.Models;
using GameClock.Views;

namespace GameClock.Services;

/// <summary>
/// 맨 앞 창 정보 · 설정 · 사용자 숨김 · 설정창 미리보기를 종합해 오버레이를 보이거나 숨긴다.
/// 미리보기 중에는 게임 감지를 무시하고 선택한 프로필(또는 종료 표시 견본)을 편집 모드로 띄운다.
/// </summary>
public sealed class ClockController
{
    private readonly ConfigService _config;
    private readonly OverlayWindow _overlay;
    private ForegroundInfo? _foreground;
    private string? _previewExe;
    private PxRect? _previewMonitor;
    private bool _isWarningPreview;
    private ClockVisibility _visibility = new();
    private ClockOverride? _shutdownOverride;

    public ClockController(ConfigService config, OverlayWindow overlay)
    {
        _config = config;
        _overlay = overlay;
        _config.Changed += Refresh;
        _overlay.PositionDragged += OnPositionDragged;
    }

    public bool IsHidden => _visibility.IsHidden;

    public event Action? VisibilityChanged;

    public void OnForeground(ForegroundInfo? foreground)
    {
        _foreground = foreground;
        Refresh();
    }

    public void ToggleHidden()
    {
        _visibility = _visibility.Toggle();
        VisibilityChanged?.Invoke();
        Refresh();
    }

    /// <summary>종료 임박 구간이면 덮어쓸 값, 아니면 null.</summary>
    public void SetShutdownOverride(ClockOverride? shutdownOverride)
    {
        if (Equals(shutdownOverride, _shutdownOverride)) return;

        _shutdownOverride = shutdownOverride;
        var wasHidden = _visibility.IsHidden;
        _visibility = _visibility.WithWarning(shutdownOverride is not null);
        if (wasHidden != _visibility.IsHidden) VisibilityChanged?.Invoke();
        Refresh();
    }

    /// <summary>알림창을 띄울 모니터: 맨 앞 창이 있는 곳, 없으면 주 모니터.</summary>
    public PxRect ActiveMonitor
        => _foreground is null ? NativeMethods.GetPrimaryMonitor() : NativeMethods.GetMonitorOfWindow(_foreground.Hwnd);

    /// <param name="exeName">미리보기할 프로필의 exe("" = 기본 프로필). null이면 미리보기 종료.</param>
    public void SetPreview(string? exeName)
    {
        _previewExe = exeName is null ? null : ProfileNormalizer.NormalizeExe(exeName);
        if (exeName is null)
        {
            // 설정창이 떠 있던 동안의 맨 앞 창 정보는 낡았으므로 버리고 다음 감지를 기다린다.
            _previewMonitor = null;
            _foreground = null;
        }

        ApplyEditMode();
        Refresh();
    }

    /// <summary>종료 표시 위치를 드래그로 정하는 미리보기. 게임 미리보기보다 우선한다.</summary>
    public void SetWarningPreview(bool isOn)
    {
        if (isOn == _isWarningPreview) return;

        _isWarningPreview = isOn;
        ApplyEditMode();
        Refresh();
    }

    private void ApplyEditMode() => _overlay.SetEditMode(_isWarningPreview || _previewExe is not null);

    private void Refresh()
    {
        if (_isWarningPreview)
        {
            PresentWarningPreview();
            return;
        }

        if (_previewExe is not null)
        {
            var preview = FindProfile(_previewExe);
            if (preview is null) _overlay.HideOverlay();
            else _overlay.Present(preview, _previewMonitor ?? NativeMethods.GetPrimaryMonitor(), _shutdownOverride);
            return;
        }

        // 종료 임박 구간은 맨 앞 창과 무관하게 보여준다. 평소에 숨겨 두었어도 표시가 시작되면 다시 보인다.
        if (_shutdownOverride is not null && !_visibility.IsHidden)
        {
            var game = _foreground is null ? null : FindProfile(_foreground.ExeName);
            var basis = game ?? _config.Current.DefaultProfile;
            _overlay.Present(At(basis, _shutdownOverride.Position), ActiveMonitor, _shutdownOverride);
            return;
        }

        if (_visibility.IsHidden || _foreground is null)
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

    private void PresentWarningPreview()
    {
        var settings = _config.Current.Shutdown;
        var sample = new ShutdownState(ShutdownPhase.Countdown, DateTime.MaxValue, ShutdownSchedule.CountdownSeconds, false);
        var look = _shutdownOverride ?? ShutdownDisplay.Override(sample, settings) ?? new ClockOverride(null, null, null, 1.0);
        _overlay.Present(
            At(_config.Current.DefaultProfile, settings.Position),
            _previewMonitor ?? NativeMethods.GetPrimaryMonitor(), look);
    }

    private static GameProfile At(GameProfile profile, OverlayPosition? position) => position is null
        ? profile
        : profile with { Anchor = position.Anchor, OffsetX = position.OffsetX, OffsetY = position.OffsetY };

    private GameProfile? FindProfile(string exeName)
    {
        var normalized = ProfileNormalizer.NormalizeExe(exeName);
        if (normalized.Length == 0) return _config.Current.DefaultProfile;
        return _config.Current.Games.FirstOrDefault(g => g.ExeName == normalized);
    }

    private void OnPositionDragged(Anchor anchor, int offsetX, int offsetY, PxRect monitor)
    {
        if (_isWarningPreview)
        {
            _previewMonitor = monitor;
            var position = new OverlayPosition { Anchor = anchor, OffsetX = offsetX, OffsetY = offsetY };
            _config.Update(c => c with { Shutdown = c.Shutdown with { Position = position } });
            return;
        }

        var exe = _previewExe;
        if (exe is null) return;

        _previewMonitor = monitor;
        if (exe.Length == 0)
        {
            _config.Update(c => c with
            {
                DefaultProfile = c.DefaultProfile with { Anchor = anchor, OffsetX = offsetX, OffsetY = offsetY },
            });
            return;
        }

        _config.Update(c => c with
        {
            Games = c.Games
                .Select(g => g.ExeName == exe ? g with { Anchor = anchor, OffsetX = offsetX, OffsetY = offsetY } : g)
                .ToList(),
        });
    }
}
