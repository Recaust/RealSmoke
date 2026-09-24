using System;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeEmissionPlan
{
    public const int SingleVentTransferLimit = SmokeParcelLimits.MaximumAmount / 4;
    private readonly int[] createdAmounts;

    private SmokeEmissionPlan(int offeredAmount, int transferAmount, int[] createdAmounts, int acceptedAmount)
    {
        TransferAmount = transferAmount;
        this.createdAmounts = createdAmounts;
        AcceptedAmount = acceptedAmount;
        RemainingAmount = offeredAmount - acceptedAmount;
    }

    public int TransferAmount { get; }
    public int AcceptedAmount { get; }
    public int RemainingAmount { get; }
    public int CreatedParcelCount => createdAmounts.Length;

    public int GetCreatedAmount(int index)
    {
        return createdAmounts[index];
    }

    public static SmokeEmissionPlan Calculate(
        int offeredAmount,
        int? nearbyParcelAmount,
        bool isMultiVent,
        int eachVentAmount,
        int availableParcelSlots)
    {
        if (offeredAmount < 0) throw new ArgumentOutOfRangeException(nameof(offeredAmount));
        if (eachVentAmount < SmokeUtils.MinimumVentAmount) throw new ArgumentOutOfRangeException(nameof(eachVentAmount));
        if (availableParcelSlots < 0) throw new ArgumentOutOfRangeException(nameof(availableParcelSlots));

        if (!isMultiVent && nearbyParcelAmount > SingleVentTransferLimit)
        {
            return new SmokeEmissionPlan(offeredAmount, 0, Array.Empty<int>(), 0);
        }

        int transferAmount = nearbyParcelAmount.HasValue
            ? Math.Min(offeredAmount, Math.Max(0, SmokeParcelLimits.MaximumAmount - nearbyParcelAmount.Value))
            : 0;
        int remainingAmount = offeredAmount - transferAmount;
        int maximumCreatedParcels = isMultiVent ? availableParcelSlots : Math.Min(availableParcelSlots, 1);
        int createdParcelCount = Math.Min(maximumCreatedParcels, remainingAmount / eachVentAmount);
        if (createdParcelCount < maximumCreatedParcels
            && remainingAmount - createdParcelCount * eachVentAmount >= SmokeUtils.MinimumVentAmount)
        {
            createdParcelCount++;
        }

        int[] createdAmounts = new int[createdParcelCount];
        int createdAmount = 0;
        for (int index = 0; index < createdParcelCount; index++)
        {
            createdAmounts[index] = Math.Min(eachVentAmount, remainingAmount - createdAmount);
            createdAmount += createdAmounts[index];
        }

        return new SmokeEmissionPlan(offeredAmount, transferAmount, createdAmounts, transferAmount + createdAmount);
    }
}
