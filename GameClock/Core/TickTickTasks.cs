using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GameClock.Core;

/// <summary>Open API의 Task 중 쓰는 항목. 시각은 "2026-12-08T05:00:00+0000" 모양의 문자열이다.</summary>
public sealed record TickTickTaskDto
{
    public string? Id { get; init; }
    public string? ProjectId { get; init; }
    public string? Title { get; init; }
    public string? StartDate { get; init; }
    public string? DueDate { get; init; }
    public bool IsAllDay { get; init; }
    public int Status { get; init; }
    public string? TimeZone { get; init; }
}

/// <summary>Open API의 Project 중 쓰는 항목.</summary>
public sealed record TickTickProjectDto
{
    public string? Id { get; init; }

    /// <summary>보관한 프로젝트면 true.</summary>
    public bool? Closed { get; init; }
}

/// <summary>시작·끝 시각이 있는 할일. 시각은 이 PC의 시각이다.</summary>
/// <param name="IsOverdue">기한 지난 할일 목록에서 온 것. 시각의 뜻은 OverdueTasks를 따른다.</param>
public sealed record TimedTask(
    string Id, string ProjectId, string Title, DateTime Start, DateTime End,
    bool IsOverdue = false, bool IsAllDay = false);

public static class TodayTasks
{
    /// <summary>오늘과 겹치는 시간 지정 할일을 시작 시각 순으로. 시각은 절대 시점이므로 zone으로만 바꾼다.</summary>
    public static IReadOnlyList<TimedTask> Select(IEnumerable<TickTickTaskDto> tasks, DateTime now, TimeZoneInfo zone)
        => tasks
            .Select(task => ToTimed(task, zone))
            .OfType<TimedTask>()
            .Where(task => IsOn(task, now.Date))
            .DistinctBy(task => (task.Id, task.Start, task.End)) // 두 조회에 겹쳐 온 것
            .OrderBy(task => task.Start)
            .ThenBy(task => task.End)
            .ToList();

    /// <summary>조회 범위. 어느 날짜 칸에 걸리는지 문서에 없어 넓게(한도 14일 안) 받고 앱에서 거른다.</summary>
    public static (DateTimeOffset From, DateTimeOffset To) QueryRange(DateTime now, TimeZoneInfo zone)
        => (At(now.Date.AddDays(-7), zone), At(now.Date.AddDays(6), zone));

    private static DateTimeOffset At(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified));
    }

    private static bool IsOn(TimedTask task, DateTime today)
        => task.Start < today.AddDays(1) && (task.End > today || task.Start >= today);

    private static TimedTask? ToTimed(TickTickTaskDto task, TimeZoneInfo zone)
    {
        if (task.IsAllDay || task.Status != 0) return null;
        if (string.IsNullOrEmpty(task.Id) || string.IsNullOrEmpty(task.ProjectId)) return null;
        if (Parse(task.StartDate, zone) is not { } start || Parse(task.DueDate, zone) is not { } end || end < start) return null;

        return new TimedTask(task.Id, task.ProjectId, task.Title ?? "(제목 없음)", start, end);
    }

    internal static DateTime? Parse(string? text, TimeZoneInfo zone)
        => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? TimeZoneInfo.ConvertTime(value, zone).DateTime
            : null;
}

/// <summary>선택창과 알림창에 쓰는 문구.</summary>
public static class TaskText
{
    public static string Row(TimedTask task, DateTime now) => $"{Period(task, now)}  {task.Title}";

    public static string Period(TimedTask task, DateTime now) => $"{Moment(task.Start, now)} ~ {Moment(task.End, now)}";

    public static string Duration(TimeSpan duration)
    {
        var hours = (int)duration.TotalHours;
        if (hours == 0) return $"{duration.Minutes}분";
        return duration.Minutes == 0 ? $"{hours}시간" : $"{hours}시간 {duration.Minutes}분";
    }

    public static string Remaining(TimedTask task, DateTime now)
        => task.End <= now ? "지남" : ShutdownDisplay.FormatRemaining(ShutdownSchedule.RemainingSeconds(now, task.End));

    /// <summary>총 집중시간: H:MM:SS.</summary>
    public static string Total(TimeSpan total) => $"{(int)total.TotalHours}:{total:mm\\:ss}";

    public static string OverdueRow(TimedTask task) => $"{Deadline(task)} {task.Title}";

    /// <summary>기한 지난 할일의 마감. 하루 종일이면 날짜만.</summary>
    public static string Deadline(TimedTask task) => task.IsAllDay
        ? task.Start.ToString("MM'/'dd", CultureInfo.InvariantCulture)
        : task.End.ToString("MM'/'dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>하루 종일은 지난 날 수, 시각이 있으면 일·시간·분 중 가장 큰 단위.</summary>
    public static string Elapsed(TimedTask task, DateTime now)
    {
        var passed = task.IsAllDay ? now.Date - task.Start : now - task.End;
        if (passed.TotalDays >= 1) return $"기한 지남 {(int)passed.TotalDays}일";
        return passed.TotalHours >= 1 ? $"기한 지남 {(int)passed.TotalHours}시간" : $"기한 지남 {(int)passed.TotalMinutes}분";
    }

    private static string Moment(DateTime time, DateTime now)
        => time.ToString(time.Date == now.Date ? "HH:mm" : "MM'/'dd HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>집중 기록 한 건의 구간.</summary>
public sealed record FocusSpan(DateTime Start, DateTime End, bool IsTrimmed);

public static class FocusRules
{
    /// <summary>TickTick 타이밍 기록 한 건의 한도.</summary>
    public const int MaxMinutes = 12 * 60;

    /// <summary>측정한 구간. 1분 미만이면 null, 12시간을 넘으면 앞 12시간만.</summary>
    public static FocusSpan? Plan(DateTime start, DateTime stop)
    {
        var length = stop - start;
        if (length < TimeSpan.FromMinutes(1)) return null;

        return length > TimeSpan.FromMinutes(MaxMinutes)
            ? new FocusSpan(start, start.AddMinutes(MaxMinutes), true)
            : new FocusSpan(start, stop, false);
    }

    /// <summary>사용자가 고친 분: 끝은 정지 시각이고 시작은 거기서 뺀 시각.</summary>
    public static FocusSpan Edited(DateTime stop, int minutes) => new(stop.AddMinutes(-minutes), stop, false);

    /// <summary>수정 입력칸에 처음 채울 값.</summary>
    public static int DefaultMinutes(DateTime start, DateTime stop)
        => (int)Math.Clamp((stop - start).TotalMinutes, 1, MaxMinutes);

    /// <returns>1 이상 12시간 이하의 정수가 아니면 null.</returns>
    public static int? ParseMinutes(string text)
        => int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
           && minutes is >= 1 and <= MaxMinutes
            ? minutes
            : null;
}
