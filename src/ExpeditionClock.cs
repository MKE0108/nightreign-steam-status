using System;
using System.Globalization;
using System.Linq;

internal sealed class StageStatus
{
    internal readonly string Key;
    internal readonly string Text;

    internal StageStatus(int minute)
    {
        Key = "run-m" + minute.ToString("D2", CultureInfo.InvariantCulture);
        Text = "黑夜君臨・遊戲內（" + minute.ToString(CultureInfo.InvariantCulture) + " 分鐘）";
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
    }

    internal void Clear(bool gameClosed)
    {
        startedAt = null;
        candidateAt = null;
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
