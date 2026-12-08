using System;
using System.Collections.Generic;
using System.Linq;

namespace GameClock.Core;

/// <summary>
/// 마감이 지난 미완료 할일. 시각 있는 할일은 Start=End=마감 시각,
/// 하루 종일 할일은 Start=마감일 0시, End=다음 날 0시다.
/// </summary>
public static class OverdueTasks
{
    /// <summary>마감이 오래된 순. 오늘 목록에 있는 할일은 뺀다.</summary>
    public static IReadOnlyList<TimedTask> Select(IEnumerable<TickTickTaskDto> tasks, DateTime now, TimeZoneInfo zone)
    {
        var all = tasks.ToList();
        var today = TodayTasks.Select(all, now, zone).Select(task => task.Id).ToHashSet();
        return all
            .Where(task => task.Status == 0)
            .Select(task => ToOverdue(task, now, zone))
            .OfType<TimedTask>()
            .Where(task => !today.Contains(task.Id))
            .DistinctBy(task => task.Id)
            .OrderBy(task => task.End)
            .ToList();
    }

    private static TimedTask? ToOverdue(TickTickTaskDto task, DateTime now, TimeZoneInfo zone)
    {
        if (string.IsNullOrEmpty(task.Id) || string.IsNullOrEmpty(task.ProjectId)) return null;

        // 하루 종일 할일의 날짜는 만든 곳의 타임존으로 읽어야 하루가 밀리지 않는다.
        if (TodayTasks.Parse(task.DueDate, task.IsAllDay ? ZoneOf(task, zone) : zone) is not { } due) return null;

        var start = task.IsAllDay ? due.Date : due;
        var end = task.IsAllDay ? due.Date.AddDays(1) : due;
        var isPast = task.IsAllDay ? end <= now : end < now;
        return isPast
            ? new TimedTask(task.Id, task.ProjectId, task.Title ?? "(제목 없음)", start, end, true, task.IsAllDay)
            : null;
    }

    private static TimeZoneInfo ZoneOf(TickTickTaskDto task, TimeZoneInfo fallback)
        => task.TimeZone is { Length: > 0 } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            ? zone
            : fallback;
}
