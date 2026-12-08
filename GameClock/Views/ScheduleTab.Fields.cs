using System;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;

using GameClock.Models;

using ShutdownMode = GameClock.Models.ShutdownMode;

namespace GameClock.Views;

// 설정 값과 입력 칸 사이의 변환.
public partial class ScheduleTab
{
    private void Load(ShutdownSettings s)
    {
        _lastEnabled = s.IsEnabled;
        ChkEnabled.IsChecked = s.IsEnabled;
        CmbMode.SelectedIndex = (int)s.Mode;
        TxtTime.Text = s.Time;
        MarkTime(isValid: true);
        for (var i = 0; i < _days.Count; i++) _days[i].IsChecked = s.Days.Contains(ShutdownSettings.AllDays[i]);

        TxtWarn.Text = s.WarnMinutes.ToString(CultureInfo.InvariantCulture);
        TxtSnooze.Text = s.SnoozeMinutes.ToString(CultureInfo.InvariantCulture);
        ChkCancelAllowed.IsChecked = s.IsCancelAllowed;
        ChkForce.IsChecked = s.IsForce;
        ChkDryRun.IsChecked = s.IsDryRun;
        ChkColorCycle.IsChecked = s.UseColorCycle;
        TxtEmphasis.Text = s.EmphasisMinutes.ToString(CultureInfo.InvariantCulture);
        ChkRemaining.IsChecked = s.ShowRemaining;
        TxtRemaining.Text = s.RemainingMinutes.ToString(CultureInfo.InvariantCulture);
        ChkSuffix.IsChecked = s.ShowSecondsSuffix;
        TxtScale.Text = s.CountdownScale.ToString(CultureInfo.InvariantCulture);
        TxtAlertSeconds.Text = s.AlertSeconds.ToString(CultureInfo.InvariantCulture);
        SldVolume.Value = s.Volume;
        TxtVolume.Text = $"{s.Volume}";

        _warn!.Value = s.Sounds.Warn;
        _twoMin!.Value = s.Sounds.TwoMin;
        _sec60!.Value = s.Sounds.Sec60;
        _sec30!.Value = s.Sounds.Sec30;
        _sec10!.Value = s.Sounds.Sec10;
        if (s is CountdownSettings countdown && _finish is not null) _finish.Value = countdown.FinishSound;
    }

    // with 식은 실제 형식을 유지하므로 카운트다운 설정은 카운트다운 설정으로 남는다.
    private ShutdownSettings ReadDraft(ShutdownSettings current)
    {
        var draft = current with
        {
            IsEnabled = ChkEnabled.IsChecked == true,
            Mode = (ShutdownMode)Math.Max(0, CmbMode.SelectedIndex),
            Time = TxtTime.Text,
            Days = ShutdownSettings.AllDays.Where((_, i) => _days[i].IsChecked == true).ToList(),
            WarnMinutes = ReadInt(TxtWarn, current.WarnMinutes),
            SnoozeMinutes = ReadInt(TxtSnooze, current.SnoozeMinutes),
            IsCancelAllowed = ChkCancelAllowed.IsChecked == true,
            IsForce = ChkForce.IsChecked == true,
            IsDryRun = ChkDryRun.IsChecked == true,
            UseColorCycle = ChkColorCycle.IsChecked == true,
            EmphasisMinutes = ReadInt(TxtEmphasis, current.EmphasisMinutes),
            ShowRemaining = ChkRemaining.IsChecked == true,
            RemainingMinutes = ReadInt(TxtRemaining, current.RemainingMinutes),
            ShowSecondsSuffix = ChkSuffix.IsChecked == true,
            CountdownScale = double.TryParse(TxtScale.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale)
                ? scale : current.CountdownScale,
            AlertSeconds = ReadInt(TxtAlertSeconds, current.AlertSeconds),
            Volume = (int)SldVolume.Value,
            Sounds = new ShutdownSounds
            {
                Warn = _warn!.Value,
                TwoMin = _twoMin!.Value,
                Sec60 = _sec60!.Value,
                Sec30 = _sec30!.Value,
                Sec10 = _sec10!.Value,
            },
        };

        return draft is CountdownSettings countdown && _finish is not null
            ? countdown with { FinishSound = _finish.Value }
            : draft;
    }

    private static int ReadInt(TextBox box, int fallback)
        => int.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : fallback;
}
