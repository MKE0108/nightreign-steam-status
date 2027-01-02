using System;
using System.Globalization;
using System.Linq;

internal sealed class StageStatus
{
    internal readonly string Key;
    private readonly int minute;

    internal StageStatus(int minute)
    {
        this.minute = minute;
        Key = "run-m" + minute.ToString("D2", CultureInfo.InvariantCulture);
    }

    internal string Title(string language)
    {
        string minutes = minute.ToString(CultureInfo.InvariantCulture);
        return language == UiLanguage.English
            ? "Nightreign · In game (" + minutes + " min)"
            : "黑夜君臨・遊戲內（" + minutes + " 分鐘）";
    }
}

internal sealed class ExpeditionClock
{
    private const int MaximumMinutes = 60;
    private const double ConfirmationSeconds = 3;

    internal static readonly StageStatus[] Statuses =
        Enumerable.Range(0, MaximumMinutes).Select(minute => new StageStatus(minute)).ToArray();

    private double? startedAt;
    private double? candidateAt;
    private int lobbyReadings;
    private bool waitingForEnd;

    internal bool IsRunning { get { return startedAt.HasValue; } }
    internal bool NeedsEndCheck { get { return IsRunning || waitingForEnd; } }

    internal void ObserveRune(bool visible, double observedAt)
    {
        if (NeedsEndCheck) return;
        if (!visible)
        {
            candidateAt = null;
            return;
        }
        if (candidateAt.HasValue && observedAt - candidateAt.Value <= ConfirmationSeconds)
            Start(candidateAt.Value);
        else
            candidateAt = observedAt;
    }

    internal void Start(double now)
    {
        startedAt = now;
        candidateAt = null;
        lobbyReadings = 0;
        waitingForEnd = false;
    }

    internal bool ObserveLobby(bool visible)
    {
        lobbyReadings = visible && NeedsEndCheck ? lobbyReadings + 1 : 0;
        if (lobbyReadings < 2) return false;
        Clear();
        return true;
    }

    internal void Clear()
    {
        startedAt = null;
        candidateAt = null;
        lobbyReadings = 0;
        waitingForEnd = false;
    }

    internal void StopUntilEnd()
    {
        bool wasTracking = NeedsEndCheck;
        Clear();
        waitingForEnd = wasTracking;
    }

    internal StageStatus Status(double now)
    {
        if (!startedAt.HasValue) return null;
        var status = At(now - startedAt.Value);
        if (status == null) StopUntilEnd();
        return status;
    }

    internal static StageStatus At(double elapsedSeconds)
    {
        if (elapsedSeconds < 0 || elapsedSeconds >= MaximumMinutes * 60) return null;
        return Statuses[(int)(elapsedSeconds / 60)];
    }
}
