using System;
using System.IO;
using System.Media;
using System.Windows.Media;

using GameClock.Models;

namespace GameClock.Services;

public interface IAudioOutput
{
    void PlaySystem(string name);

    /// <param name="volume">0.0 ~ 1.0</param>
    void PlayFile(string path, double volume, Action<string> onFailed);
}

/// <summary>알림 효과음 재생. 파일을 쓸 수 없으면 조용히 넘어가지 않고 시스템 소리로 대체한다.</summary>
public sealed class AlertSoundPlayer
{
    private const string FallbackSound = "Exclamation";

    private readonly IAudioOutput _output;
    private readonly Func<string, bool> _fileExists;
    private readonly Action<string> _log;

    public AlertSoundPlayer(IAudioOutput output, Func<string, bool> fileExists, Action<string> log)
    {
        _output = output;
        _fileExists = fileExists;
        _log = log;
    }

    public static AlertSoundPlayer CreateReal() => new(new WindowsAudioOutput(), File.Exists, ErrorLog.Write);

    /// <param name="volume">0 ~ 100. 시스템 소리는 Windows 볼륨을 따르며 0일 때만 음소거한다.</param>
    public void Play(SoundSpec sound, int volume)
    {
        if (volume <= 0) return;

        if (sound.Kind == SoundKind.System)
        {
            _output.PlaySystem(sound.Value);
            return;
        }

        if (!_fileExists(sound.Value))
        {
            FallBack($"효과음 파일이 없습니다: {sound.Value}");
            return;
        }

        _output.PlayFile(sound.Value, Math.Min(volume, 100) / 100.0,
            reason => FallBack($"효과음을 재생하지 못했습니다: {sound.Value} ({reason})"));
    }

    private void FallBack(string reason)
    {
        _log(reason);
        _output.PlaySystem(FallbackSound);
    }
}

/// <summary>시스템 소리와 WAV/MP3(MediaPlayer) 재생. UI 스레드에서 사용한다.</summary>
public sealed class WindowsAudioOutput : IAudioOutput
{
    private MediaPlayer? _player; // 재생 중 GC되지 않게 붙잡아 둔다.

    public void PlaySystem(string name)
    {
        var sound = name switch
        {
            "Asterisk" => SystemSounds.Asterisk,
            "Beep" => SystemSounds.Beep,
            "Hand" => SystemSounds.Hand,
            "Question" => SystemSounds.Question,
            _ => SystemSounds.Exclamation,
        };
        sound.Play();
    }

    public void PlayFile(string path, double volume, Action<string> onFailed)
    {
        try
        {
            var source = new Uri(Path.GetFullPath(path));
            _player?.Close();
            _player = new MediaPlayer { Volume = volume };
            _player.MediaFailed += (_, e) => onFailed(e.ErrorException?.Message ?? "알 수 없는 오류");
            _player.Open(source);
            _player.Play();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or UriFormatException
            or IOException or InvalidOperationException or System.Security.SecurityException)
        {
            onFailed(ex.Message);
        }
    }
}
