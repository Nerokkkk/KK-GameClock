using System;
using System.Collections.Generic;

using GameClock.Models;
using GameClock.Services;

using Xunit;

namespace GameClock.Tests;

public class AlertSoundPlayerTests
{
    private sealed class FakeOutput : IAudioOutput
    {
        public List<string> Played { get; } = new();
        public bool IsFileBroken { get; set; }

        public void PlaySystem(string name) => Played.Add("system:" + name);

        public void PlayFile(string path, double volume, Action<string> onFailed)
        {
            if (IsFileBroken) onFailed("코덱 없음");
            else Played.Add($"file:{path}:{volume}");
        }
    }

    private readonly FakeOutput _output = new();
    private readonly List<string> _logs = new();

    private AlertSoundPlayer Player(bool fileExists = true) => new(_output, _ => fileExists, _logs.Add);

    private static SoundSpec File => new() { Kind = SoundKind.File, Value = @"C:\a.mp3" };

    [Fact]
    public void 시스템_소리를_재생한다()
    {
        Player().Play(new SoundSpec { Value = "Asterisk" }, 80);
        Assert.Equal(new[] { "system:Asterisk" }, _output.Played);
    }

    [Fact]
    public void 파일은_볼륨을_0에서_1로_바꿔_재생한다()
    {
        Player().Play(File, 50);
        Assert.Equal(new[] { @"file:C:\a.mp3:0.5" }, _output.Played);
    }

    [Fact]
    public void 파일이_없으면_로그를_남기고_시스템_소리로_대체한다()
    {
        Player(fileExists: false).Play(File, 80);

        Assert.Equal(new[] { "system:Exclamation" }, _output.Played);
        Assert.Single(_logs);
    }

    [Fact]
    public void 재생에_실패하면_로그를_남기고_시스템_소리로_대체한다()
    {
        _output.IsFileBroken = true;

        Player().Play(File, 80);

        Assert.Equal(new[] { "system:Exclamation" }, _output.Played);
        Assert.Contains("코덱 없음", Assert.Single(_logs));
    }

    [Fact]
    public void 볼륨_0이면_아무것도_재생하지_않는다()
    {
        Player().Play(new SoundSpec(), 0);
        Assert.Empty(_output.Played);
    }
}
