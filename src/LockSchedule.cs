using System;
using System.Linq;

namespace FocusMode;

internal readonly record struct LockSchedule(int Days, int StartMinute, int EndMinute)
{
    public bool IsDaySelected(int day) => (Days & (1 << day)) != 0;

    public LockSchedule Normalize() => new(Days & 0x7f, Math.Clamp(StartMinute, 0, 1439), Math.Clamp(EndMinute, 0, 1440));

    public (DateTime Start, DateTime End)? ActiveSlot(DateTime now)
    {
        for (int daysAgo = 0; daysAgo <= 1; daysAgo++)
        {
            if (SlotStartingOn(now.Date.AddDays(-daysAgo)) is { } slot && slot.Start <= now && now < slot.End)
            {
                return slot;
            }
        }
        return null;
    }

    public DateTime? NextChange(DateTime now)
    {
        DateTime? next = ActiveSlot(now)?.End;
        for (int daysAhead = 0; daysAhead <= 7; daysAhead++)
        {
            if (SlotStartingOn(now.Date.AddDays(daysAhead)) is { } slot && slot.Start > now)
            {
                return next is null || slot.Start < next ? slot.Start : next;
            }
        }
        return next;
    }

    public string Describe()
    {
        if (Days == 0)
        {
            return "자동 잠금 일정 없음";
        }
        var labels = new[] { "월", "화", "수", "목", "금", "토", "일" };
        int selected = Days;
        string days = string.Join("·", labels.Where((_, day) => (selected & (1 << day)) != 0));
        string overnight = EndMinute <= StartMinute ? "다음 날 " : "";
        return $"{days}  {Settings.FormatMinute(StartMinute)} – {overnight}{Settings.FormatMinute(EndMinute)}";
    }

    private (DateTime Start, DateTime End)? SlotStartingOn(DateTime date)
    {
        int day = ((int)date.DayOfWeek + 6) % 7;
        if (!IsDaySelected(day))
        {
            return null;
        }

        DateTime end = date.AddMinutes(EndMinute);
        return (date.AddMinutes(StartMinute), EndMinute <= StartMinute ? end.AddDays(1) : end);
    }
}

internal readonly record struct SchedulePause(LockSchedule Schedule, DateTime Until);
