using System;

namespace RealSmoke.Smoke.Simulation;

public readonly struct SmokeEmissionPlan
{
    public const int SingleVentTransferLimit = SmokeParcelLimits.MaximumAmount / 4;
    private readonly int eachVentAmount;
    private readonly int createdAmount;

    private SmokeEmissionPlan(int offeredAmount, int transferAmount, int eachVentAmount, int createdParcelCount,
        int createdAmount)
    {
        TransferAmount = transferAmount;
        this.eachVentAmount = eachVentAmount;
        CreatedParcelCount = createdParcelCount;
        this.createdAmount = createdAmount;
        AcceptedAmount = transferAmount + createdAmount;
        RemainingAmount = offeredAmount - AcceptedAmount;
    }

    public int TransferAmount { get; }
    public int AcceptedAmount { get; }
    public int RemainingAmount { get; }
    public int CreatedParcelCount { get; }

    public int GetCreatedAmount(int index)
    {
        if (index < 0 || index >= CreatedParcelCount) throw new ArgumentOutOfRangeException(nameof(index));
        return Math.Min(eachVentAmount, createdAmount - index * eachVentAmount);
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
            return new SmokeEmissionPlan(offeredAmount, 0, eachVentAmount, 0, 0);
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

        int createdAmount = Math.Min(remainingAmount, createdParcelCount * eachVentAmount);
        return new SmokeEmissionPlan(offeredAmount, transferAmount, eachVentAmount, createdParcelCount, createdAmount);
    }
}
