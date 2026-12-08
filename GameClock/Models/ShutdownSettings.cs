using System;
using System.Collections.Generic;

namespace GameClock.Models;

/// <summary>예약 방식: 요일 반복 / 1회성 / 지금부터 N분 후.</summary>
public enum ShutdownMode { Daily, Once, Timer }

/// <summary>예약 시 수행할 동작. 지금은 종료만 지원한다.</summary>
public enum ShutdownAction { Shutdown }

public enum SoundKind { System, File }

/// <summary>알림 효과음 하나. System이면 소리 이름, File이면 파일 경로.</summary>
public sealed record SoundSpec
{
    public SoundKind Kind { get; init; } = SoundKind.System;
    public string Value { get; init; } = "Exclamation";
}

/// <summary>알림 단계별 효과음.</summary>
public sealed record ShutdownSounds
{
    public SoundSpec Warn { get; init; } = new();
    public SoundSpec TwoMin { get; init; } = new();
    public SoundSpec Sec60 { get; init; } = new();
    public SoundSpec Sec30 { get; init; } = new();
    public SoundSpec Sec10 { get; init; } = new() { Value = "Asterisk" };
}

/// <summary>화면에서의 위치: 모서리 + 여백(px).</summary>
public sealed record OverlayPosition
{
    public Anchor Anchor { get; init; } = Anchor.TopRight;
    public int OffsetX { get; init; } = 20;
    public int OffsetY { get; init; } = 12;
}

/// <summary>config.json의 "shutdown" 항목.</summary>
public sealed record ShutdownSettings
{
    public const string DefaultTime = "23:30";

    public static IReadOnlyList<string> AllDays { get; } = new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

    public bool IsEnabled { get; init; }
    public ShutdownMode Mode { get; init; } = ShutdownMode.Daily;
    public string Time { get; init; } = DefaultTime;
    public IReadOnlyList<string> Days { get; init; } = AllDays;

    /// <summary>once/timer에서 저장 시점에 확정한 목표 시각.</summary>
    public DateTime? TargetAt { get; init; }

    public int WarnMinutes { get; init; } = 10;
    public ShutdownAction Action { get; init; } = ShutdownAction.Shutdown;
    public bool IsForce { get; init; }
    public bool IsCancelAllowed { get; init; } = true;
    public int SnoozeMinutes { get; init; } = 10;
    public bool IsDryRun { get; init; }
    public bool UseColorCycle { get; init; } = true;

    /// <summary>굵게 표시와 배경색 순환을 시작하는 시점(분 전).</summary>
    public int EmphasisMinutes { get; init; } = 5;

    /// <summary>켜면 RemainingMinutes분 전부터 시계 자리에 남은 시간을 표시한다.</summary>
    public bool ShowRemaining { get; init; }
    public int RemainingMinutes { get; init; } = 10;

    /// <summary>강조·카운트다운 표시 위치. null이면 시계 위치를 그대로 쓴다.</summary>
    public OverlayPosition? Position { get; init; }

    public double CountdownScale { get; init; } = 1.0;
    public bool ShowSecondsSuffix { get; init; }
    public int AlertSeconds { get; init; } = 5;
    public int Volume { get; init; } = 80;
    public ShutdownSounds Sounds { get; init; } = new();
}
