using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

using GameClock.Core;
using GameClock.Models;

namespace GameClock.Views;

/// <summary>알림 단계 하나의 효과음 선택 줄: 기본 소리 목록 + 파일 선택 + 미리듣기.</summary>
internal sealed class SoundRow
{
    private readonly ComboBox _combo = new() { Width = 240 };

    public SoundRow(Panel parent, string label, Action<SoundSpec> preview)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        row.Children.Add(new TextBlock { Text = label, Width = 90, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(_combo);
        row.Children.Add(CreateButton("파일 선택…", Browse));
        row.Children.Add(CreateButton("미리듣기", () => preview(Value)));
        parent.Children.Add(row);

        foreach (var name in ShutdownNormalizer.SystemSoundNames)
            _combo.Items.Add(new ComboBoxItem { Content = $"기본 소리: {name}", Tag = new SoundSpec { Value = name } });
    }

    public SoundSpec Value
    {
        get => (_combo.SelectedItem as ComboBoxItem)?.Tag as SoundSpec ?? new SoundSpec();
        set => Select(value);
    }

    private void Select(SoundSpec sound)
    {
        foreach (ComboBoxItem item in _combo.Items)
        {
            if (!Equals(item.Tag, sound)) continue;
            _combo.SelectedItem = item;
            return;
        }

        var added = new ComboBoxItem { Content = Path.GetFileName(sound.Value), Tag = sound, ToolTip = sound.Value };
        _combo.Items.Add(added);
        _combo.SelectedItem = added;
    }

    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "효과음 (*.wav;*.mp3)|*.wav;*.mp3" };
        if (dialog.ShowDialog() != true) return;

        Select(new SoundSpec { Kind = SoundKind.File, Value = dialog.FileName });
    }

    private static Button CreateButton(string text, Action onClick)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(6, 0, 0, 0) };
        button.Click += (_, _) => onClick();
        return button;
    }
}
