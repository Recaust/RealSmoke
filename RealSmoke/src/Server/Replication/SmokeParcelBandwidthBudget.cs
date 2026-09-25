using System;
using System.Collections.Generic;

namespace RealSmoke.Smoke.Simulation;

public static class SmokeParcelBandwidthBudget
{
    public const int Uncapped = 0;
    private const double BytesPerMegabit = 1_000_000d / 8d;
    private const int SmallestUsefulCap = 1;

    public static int RecordsPerInterval(float megabitsPerSecond, float intervalSeconds, int recordLength)
    {
        if (!(megabitsPerSecond > 0f)) return Uncapped;

        double bytesPerInterval = megabitsPerSecond * BytesPerMegabit * intervalSeconds;
        double records = Math.Floor(bytesPerInterval / recordLength);
        return (int)Math.Clamp(records, SmallestUsefulCap, int.MaxValue);
    }

    public static int FairShareCap(List<int> demandsSortedInPlace, int recordBudget)
    {
        if (recordBudget <= 0) return Uncapped;

        demandsSortedInPlace.Sort();
        long remainingRecords = recordBudget;
        int playerCount = demandsSortedInPlace.Count;
        for (int playerIndex = 0; playerIndex < playerCount; playerIndex++)
        {
            long equalShare = remainingRecords / (playerCount - playerIndex);
            int demand = demandsSortedInPlace[playerIndex];
            if (demand > equalShare) return (int)Math.Max(equalShare, SmallestUsefulCap);
            remainingRecords -= demand;
        }

        return Uncapped;
    }
}
