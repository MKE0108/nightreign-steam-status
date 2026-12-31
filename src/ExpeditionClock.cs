using System;
using System.Collections.Generic;
using System.Globalization;

internal sealed class StageStatus
{
    internal readonly string Key;
    internal readonly string Text;

    internal StageStatus(int day, int minute)
    {
        Key = String.Format(CultureInfo.InvariantCulture, "day{0}-m{1:D2}", day, minute);
        string minutes = minute == ExpeditionClock.LastMinute ? "60+" : minute.ToString(CultureInfo.InvariantCulture);
        Text = "黑夜君臨・" + ExpeditionClock.DayName(day) + "・" + minutes + " 分鐘";
    }
}

internal sealed class ExpeditionClock
{
    internal const int LastMinute = 60;
    internal static readonly string[] DayLabels = { "第一日", "第二日", "最終日" };

    internal static readonly StageStatus[] Statuses = Build();

    private int candidateDay;
    private double candidateStarted;
    private double dayStarted;

    internal int Day { get; private set; }
    internal bool HasCandidate { get { return candidateDay != 0; } }

    internal static string DayName(int day) { return DayLabels[day - 1]; }

    internal void ObserveBanner(int day, double observedAt)
    {
        if (day == 0 || day == Day || (day < Day && day != 1))
        {
            candidateDay = 0;
            return;
        }
        if (day != candidateDay)
        {
            candidateDay = day;
            candidateStarted = observedAt;
            return;
        }
        Start(day, candidateStarted);
    }

    internal void Start(int day, double observedAt)
    {
        Day = day;
        dayStarted = observedAt;
        candidateDay = 0;
    }

    internal StageStatus Status(double now)
    {
        return At(Day, now - dayStarted);
    }

    internal static StageStatus At(int day, double elapsedSeconds)
    {
        if (day < 1 || day > 3) return null;
        int minutes = (int)Math.Min(LastMinute, Math.Max(0, Math.Floor(elapsedSeconds / 60)));
        return Statuses[(day - 1) * (LastMinute + 1) + minutes];
    }

    private static StageStatus[] Build()
    {
        var statuses = new List<StageStatus>();
        for (int day = 1; day <= 3; day++)
            for (int minute = 0; minute <= LastMinute; minute++)
                statuses.Add(new StageStatus(day, minute));
        return statuses.ToArray();
    }
}
