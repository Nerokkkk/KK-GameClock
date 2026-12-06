using System.Windows;
using System.Windows.Interop;

using GameClock.Core;

namespace GameClock.Views;

/// <summary>시스템 색상 선택창(WinForms ColorDialog)을 감싼 헬퍼. 결과는 "#RRGGBB".</summary>
public static class ColorPickerDialog
{
    private sealed class WpfOwner : System.Windows.Forms.IWin32Window
    {
        public WpfOwner(Window window) => Handle = new WindowInteropHelper(window).Handle;
        public System.Windows.Forms.IWin32Window Self => this;
        public System.IntPtr Handle { get; }
    }

    /// <returns>선택한 색. 취소하면 null.</returns>
    public static string? Pick(Window owner, string currentHex)
    {
        using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true };

        if (ProfileNormalizer.IsValidColor(currentHex))
        {
            dialog.Color = System.Drawing.ColorTranslator.FromHtml(currentHex);
        }

        if (dialog.ShowDialog(new WpfOwner(owner)) != System.Windows.Forms.DialogResult.OK) return null;

        var c = dialog.Color;
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }
}
