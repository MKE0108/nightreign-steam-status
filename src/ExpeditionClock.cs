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
    private const double BannerRearmSeconds = 8;
    private const double BannerConfirmationSeconds = 3;

    internal static readonly StageStatus[] Statuses =
        Enumerable.Range(0, MaximumMinutes).Select(minute => new StageStatus(minute)).ToArray();

    private double? startedAt;
    private double? candidateAt;
    private double? acceptedBannerAt;
    private int lobbyReadings;

    internal bool IsRunning { get { return startedAt.HasValue; } }
    internal bool HasCandidate { get { return candidateAt.HasValue; } }

    internal void ObserveStart(bool visible, double observedAt)
    {
        if (!visible)
        {
            candidateAt = null;
            return;
        }
        if (acceptedBannerAt.HasValue && observedAt - acceptedBannerAt.Value < BannerRearmSeconds)
        {
            acceptedBannerAt = observedAt;
            return;
        }
        if (candidateAt.HasValue && observedAt - candidateAt.Value <= BannerConfirmationSeconds)
        {
            Start(candidateAt.Value);
            acceptedBannerAt = observedAt;
            return;
        }
        candidateAt = observedAt;
    }

    internal void Start(double now)
    {
        startedAt = now;
        candidateAt = null;
        lobbyReadings = 0;
    }

    internal bool ObserveLobby(bool visible)
    {
        lobbyReadings = visible && IsRunning ? lobbyReadings + 1 : 0;
        if (lobbyReadings < 2) return false;
        Clear(gameClosed: false);
        return true;
    }

    internal void Clear(bool gameClosed)
    {
        startedAt = null;
        candidateAt = null;
        lobbyReadings = 0;
        if (gameClosed) acceptedBannerAt = null;
    }

    internal StageStatus Status(double now)
    {
        if (!startedAt.HasValue) return null;
        var status = At(now - startedAt.Value);
        if (status == null) startedAt = null;
        return status;
    }

    internal static StageStatus At(double elapsedSeconds)
    {
        if (elapsedSeconds < 0 || elapsedSeconds >= MaximumMinutes * 60) return null;
        return Statuses[(int)(elapsedSeconds / 60)];
    }
}
