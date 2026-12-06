using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

using GameClock.Core;
using GameClock.Services;

using Microsoft.Win32;

namespace GameClock.Views;

/// <summary>실행 중인 프로그램(또는 직접 고른 exe)에서 게임을 선택한다.</summary>
public partial class ProcessPickerWindow : Window
{
    private sealed record Item(string ExeName, string Title, BitmapSource? Icon);

    public ProcessPickerWindow()
    {
        InitializeComponent();
        Reload();
    }

    /// <summary>선택 결과. 취소하면 null.</summary>
    public (string ExeName, string Name)? Selected { get; private set; }

    private void Reload()
    {
        ProgramList.ItemsSource = RunningProgramLister.List()
            .Select(p => new Item(p.ExeName, p.Title, LoadIcon(p.Path)))
            .ToList();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => Reload();

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ProgramList.SelectedItem is Item) Accept();
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (ProgramList.SelectedItem is not Item)
        {
            MessageBox.Show(this, "목록에서 프로그램을 선택해 주세요.", "GameClock");
            return;
        }
        Accept();
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "실행 파일 (*.exe)|*.exe", Title = "게임 실행 파일 선택" };
        if (dialog.ShowDialog(this) != true) return;

        var exe = ProfileNormalizer.NormalizeExe(dialog.FileName);
        Selected = (exe, Path.GetFileNameWithoutExtension(dialog.FileName));
        DialogResult = true;
    }

    private void Accept()
    {
        if (ProgramList.SelectedItem is not Item item) return;

        Selected = (item.ExeName, item.Title);
        DialogResult = true;
    }

    private static BitmapSource? LoadIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;

            var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null; // 아이콘을 못 읽어도 목록 표시에는 지장이 없으므로 아이콘만 생략한다.
        }
    }
}
