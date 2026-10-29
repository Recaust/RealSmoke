using System;
using Vintagestory.API.MathTools;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Moves a parcel by relocation across block cells rather than by sweeping a collision box. Its
/// velocity decides how far it travels; the flow field decides where travel against a blocked
/// buoyant face goes; closed faces stop it; and the velocity is then rewritten to the travel that
/// actually happened, so the next step's forces and the client both see where it really went.
/// </summary>
public static class SmokeDisplacement
{
    // At least two 1/256-block wire steps, so a quantized position can never round into the wall.
    public const double WallMargin = 0.01;
    private const double VoxelsPerBlock = BlockVoxels.PerBlock;
    public const double SurfaceClearance = 2 / VoxelsPerBlock;
    private const double MaximumTravelPerStep = 8;
    // Fraction of the way out to the clearance, per second, that a parcel is eased off a surface.
    private const double SurfaceClearanceRate = 2;
    // Share of free buoyant travel added sideways along a rising flow, so smoke drifts toward the
    // way out without that drift ever costing it height.
    private const double RisingFlowLean = 0.3;
    public const double BuoyancyToFlowConversion = 0.16;

    private static readonly int[] AxisOrder = { Axis.Y, Axis.X, Axis.Z };

    private static class Axis
    {
        public const int X = 0;
        public const int Y = 1;
        public const int Z = 2;
    }

    /// <returns>whether the parcel is being steered out from under something: sideways along its flow,
    /// or across its block to a column clear of the lip above it</returns>
    public static bool Advance(
        SmokeParcelStore store,
        int denseIndex,
        float deltaTime,
        int buoyancySign,
        SmokeFlow flow,
        SmokeBlockField startField,
        Func<int, int, int, SmokeBlockField> fieldAt,
        double restingDepth = SurfaceClearance,
        double flowConversion = 1)
    {
        store.GetPosition(denseIndex, out double x, out double y, out double z);
        store.GetVelocity(denseIndex, out double velocityX, out double velocityY, out double velocityZ);
        store.SetPreviousPosition(denseIndex, x, y, z);
        if (!float.IsFinite(deltaTime) || deltaTime <= 0) return false;

        double travelX = FiniteComponent(velocityX) * deltaTime;
        double travelY = FiniteComponent(velocityY) * deltaTime;
        double travelZ = FiniteComponent(velocityZ) * deltaTime;
        double localX = x - startField.X, localY = y - startField.Y, localZ = z - startField.Z;
        RedirectBlockedBuoyancy(ref travelX, ref travelY, ref travelZ, out double settleY, buoyancySign, flow,
            localX, localY, localZ, startField, restingDepth, deltaTime, flowConversion);
        DetourAroundBlockedPassage(ref travelX, ref travelY, ref travelZ, out (double X, double Y, double Z) held,
            out (double X, double Y, double Z) detour, localX, localY, localZ, flow.Face, startField);
        KeepClearOfSurfaces(ref travelX, ref travelY, ref travelZ, out double easeX, out double easeY, out double easeZ,
            localX, localY, localZ, deltaTime, startField);

        double startX = x, startY = y, startZ = z;
        bool collided = TravelThroughOpenFaces(ref x, ref y, ref z, travelX, travelY, travelZ, startField, fieldAt);

        store.SetVelocity(denseIndex, (x - startX + held.X) / deltaTime, (y - startY + held.Y) / deltaTime,
            (z - startZ + held.Z) / deltaTime);
        // Layer settling and surface clearance can target the same gap; adding them doubles the correction.
        double clearanceY = easeY * settleY > 0
            ? Math.CopySign(Math.Max(Math.Abs(easeY), Math.Abs(settleY)), settleY)
            : easeY + settleY;
        TravelThroughOpenFaces(ref x, ref y, ref z, easeX + detour.X, clearanceY + detour.Y, easeZ + detour.Z, startField,
            fieldAt);
        PushOutOfCollisionBoxes(ref x, ref y, ref z, startField, fieldAt);
        store.SetPosition(denseIndex, x, y, z);
        store.CollisionStates[denseIndex] = collided;
        return IsEscaping(buoyancySign, flow.Face, detour);
    }

    private static bool IsEscaping(int buoyancySign, int flowFace, (double X, double Y, double Z) detour) =>
        buoyancySign != 0
        && flowFace != SmokeEscapeSearch.NoFlow
        && (flowFace != SmokeCellFaces.AlongBuoyancy(buoyancySign) || detour != default);

    public static bool IsTravelBlocked(double x, double y, double z, double travelX, double travelY, double travelZ,
        Func<int, int, int, SmokeBlockField> fieldAt)
    {
        return TravelThroughOpenFaces(ref x, ref y, ref z, travelX, travelY, travelZ, null, fieldAt);
    }

    private static bool TravelThroughOpenFaces(ref double x, ref double y, ref double z,
        double travelX, double travelY, double travelZ, SmokeBlockField startField,
        Func<int, int, int, SmokeBlockField> fieldAt)
    {
        bool blocked = false;
        foreach (int axis in AxisOrder)
        {
            blocked |= !TryTravelAlong(axis, ref x, ref y, ref z, Select(axis, travelX, travelY, travelZ), startField,
                fieldAt);
        }

        return blocked;
    }

    // Flow is found per cell, so only the buoyant travel that this parcel's cell actually stops is
    // turned; turning all of it would send smoke sideways a block below the ceiling it is fleeing.
    // Under a closed face the parcel stops at its resting depth in the ceiling layer, and one that
    // is above it, because the layer deepened or the parcel cooled, is eased back down to it.
    // Under an open dead end the turned share is added sideways and none is taken from the rise:
    // the velocity is rewritten to the travel each step, so any share taken would compound.
    private static void RedirectBlockedBuoyancy(ref double travelX, ref double travelY, ref double travelZ,
        out double settleY, int buoyancySign, SmokeFlow flow, double localX, double localY, double localZ,
        SmokeBlockField field, double restingDepth, float deltaTime, double flowConversion)
    {
        settleY = 0;
        if (buoyancySign == 0) return;

        int sign = Math.Sign(buoyancySign);
        int buoyantFace = SmokeCellFaces.AlongBuoyancy(sign);
        double travelWithBuoyancy = travelY * sign;
        double conversion = SafeConversion(flowConversion);
        if (flow.Face == buoyantFace)
        {
            if (!(travelWithBuoyancy > 0)) return;

            travelX += flow.X * travelWithBuoyancy * RisingFlowLean * conversion;
            travelZ += flow.Z * travelWithBuoyancy * RisingFlowLean * conversion;
            return;
        }

        if (!TryFindRoomAlongBuoyancy(sign, buoyantFace, flow.Face != SmokeEscapeSearch.NoFlow, localX, localY,
                localZ, field, restingDepth, out double room))
        {
            return;
        }

        if (room < 0) settleY = room * sign * Math.Min(1, SurfaceClearanceRate * deltaTime);
        double blockedTravel = travelWithBuoyancy - Math.Max(0, room);
        if (!(travelWithBuoyancy > 0) || !(blockedTravel > 0)) return;

        double turnedTravel = blockedTravel * conversion;
        if (!field.IsOpen(buoyantFace)) travelY -= blockedTravel * sign;
        travelX += flow.X * turnedTravel;
        travelZ += flow.Z * turnedTravel;
    }

    private static double SafeConversion(double flowConversion) =>
        double.IsNaN(flowConversion) ? 0 : Math.Clamp(flowConversion, 0, 1);

    // An open face overhead with a sideways flow is a dead end the search passed over, so smoke rising
    // into it is drawn toward the flow; with no flow at all, it is free to rise.
    // The resting place never leaves the cell, even when the layer is deeper than the room under a
    // voxel ceiling.
    private static bool TryFindRoomAlongBuoyancy(int sign, int buoyantFace, bool hasFlow, double localX,
        double localY, double localZ, SmokeBlockField field, double restingDepth, out double room)
    {
        room = 0;
        if (field.IsOpen(buoyantFace)) return hasFlow;

        double depth = double.IsFinite(restingDepth) ? Math.Max(restingDepth, SurfaceClearance) : SurfaceClearance;
        FindObstructions(Axis.Y, localX, localY, localZ, field, out double lower, out double upper);
        if (sign > 0)
        {
            double restingY = Math.Max(upper - depth, Math.Max(lower, 0) + SurfaceClearance);
            room = restingY - localY;
        }
        else
        {
            double restingY = Math.Min(lower + depth, Math.Min(upper, 1) - SurfaceClearance);
            room = localY - restingY;
        }

        return true;
    }

    // A parcel under a lip rises into it and is pushed back out every step, so while its voxel column
    // is blocked, its travel out through the flow face is held rather than lost and spent moving it
    // across the face to the nearest clear column. Like the clearance easing, the move is position only.
    private static void DetourAroundBlockedPassage(ref double travelX, ref double travelY, ref double travelZ,
        out (double X, double Y, double Z) held, out (double X, double Y, double Z) detour,
        double localX, double localY, double localZ, int flowFace, SmokeBlockField field)
    {
        held = detour = default;
        if (flowFace == SmokeEscapeSearch.NoFlow) return;

        int axis = AxisOf(flowFace);
        ref double travelOut = ref Select(axis, ref travelX, ref travelY, ref travelZ);
        double outward = travelOut * FaceSign(flowFace);
        if (!(outward > 0)
            || !field.PassageColumns(flowFace).TryFindDetour(localX, localY, localZ,
                out double targetX, out double targetY, out double targetZ))
        {
            return;
        }

        double acrossX = targetX - localX, acrossY = targetY - localY, acrossZ = targetZ - localZ;
        double distance = Math.Sqrt(acrossX * acrossX + acrossY * acrossY + acrossZ * acrossZ);
        if (!(distance > 0)) return;

        double fraction = Math.Min(outward, distance) / distance;
        detour = (acrossX * fraction, acrossY * fraction, acrossZ * fraction);
        held = (axis == Axis.X ? travelOut : 0, axis == Axis.Y ? travelOut : 0, axis == Axis.Z ? travelOut : 0);
        travelOut = 0;
    }

    // Smoke riding a surface catches under every lip and edge it passes, and chiseled voxels put
    // those anywhere in a cell, so on each axis, travel toward a closed face or voxel box within the
    // clearance is dropped and the parcel is eased back out. The easing moves position only: kept
    // as momentum, the weak drag would carry it on across the room.
    private static void KeepClearOfSurfaces(ref double travelX, ref double travelY, ref double travelZ,
        out double easeX, out double easeY, out double easeZ, double localX, double localY, double localZ,
        float deltaTime, SmokeBlockField field)
    {
        easeX = easeY = easeZ = 0;
        if (!field.NeedsClearance) return;

        double blend = Math.Min(1, SurfaceClearanceRate * deltaTime);
        foreach (int axis in AxisOrder)
        {
            FindObstructions(axis, localX, localY, localZ, field, out double lower, out double upper);
            double position = Select(axis, localX, localY, localZ);
            double towardClearance = ClearPosition(position, lower, upper) - position;
            if (towardClearance == 0) continue;

            ref double travel = ref Select(axis, ref travelX, ref travelY, ref travelZ);
            if (Math.Sign(travel) == -Math.Sign(towardClearance)) travel = 0;
            Select(axis, ref easeX, ref easeY, ref easeZ) = towardClearance * blend;
        }
    }

    // A gap narrower than two clearances is still passable; smoke in it is held to its middle.
    private static double ClearPosition(double position, double lower, double upper) =>
        upper - lower < 2 * SurfaceClearance
            ? (lower + upper) / 2
            : Math.Clamp(position, lower + SurfaceClearance, upper - SurfaceClearance);

    // Only boxes straight along the axis count: counting diagonal ones would wall off a crack one
    // voxel wide, since the solid either side of it lies within the clearance.
    private static void FindObstructions(int axis, double localX, double localY, double localZ, SmokeBlockField field,
        out double lower, out double upper)
    {
        double position = Select(axis, localX, localY, localZ);
        lower = field.IsOpen(FaceAlong(axis, false)) ? double.NegativeInfinity : 0;
        upper = field.IsOpen(FaceAlong(axis, true)) ? double.PositiveInfinity : 1;
        if (field.NearBoxes == null) return;

        foreach (Cuboidf box in field.NearBoxes)
        {
            if (!SpansAcross(axis, box, localX, localY, localZ)) continue;

            double nearSide = Select(axis, box.X1, box.Y1, box.Z1);
            double farSide = Select(axis, box.X2, box.Y2, box.Z2);
            if (nearSide >= position) upper = Math.Min(upper, nearSide);
            else if (farSide <= position) lower = Math.Max(lower, farSide);
        }
    }

    private static bool SpansAcross(int axis, Cuboidf box, double localX, double localY, double localZ) =>
        (axis == Axis.X || localX > box.X1 && localX < box.X2)
        && (axis == Axis.Y || localY > box.Y1 && localY < box.Y2)
        && (axis == Axis.Z || localZ > box.Z1 && localZ < box.Z2);

    // Collision boxes stop travel as closed faces do, so a parcel never ends inside a door or a
    // voxel wall, where pushing it out could as easily put it on the far side.
    private static bool TryTravelAlong(int axis, ref double x, ref double y, ref double z, double travel,
        SmokeBlockField startField, Func<int, int, int, SmokeBlockField> fieldAt)
    {
        if (travel == 0) return true;

        travel = Math.Clamp(travel, -MaximumTravelPerStep, MaximumTravelPerStep);
        bool isPositive = travel > 0;
        ref double coordinate = ref Select(axis, ref x, ref y, ref z);
        int face = FaceAlong(axis, isPositive);
        int cellX = (int)Math.Floor(x), cellY = (int)Math.Floor(y), cellZ = (int)Math.Floor(z);
        ref int cell = ref Select(axis, ref cellX, ref cellY, ref cellZ);
        double start = coordinate;
        double target = coordinate + travel;
        while (true)
        {
            SmokeBlockField field = FieldOfCell(cellX, cellY, cellZ, startField, fieldAt);
            double reach = isPositive ? Math.Min(target, cell + 1) : Math.Max(target, cell);
            if (TryFindBoxAhead(field.Cell.CollisionBoxes, axis, isPositive, x - cellX, y - cellY, z - cellZ,
                reach - cell, out double nearSide))
            {
                double stop = cell + nearSide - (isPositive ? WallMargin : -WallMargin);
                coordinate = isPositive ? Math.Max(start, stop) : Math.Min(start, stop);
                return false;
            }

            bool leavesCell = isPositive ? target >= cell + 1 : target < cell;
            if (!leavesCell) break;

            if (!field.IsOpen(face))
            {
                coordinate = isPositive ? Math.Min(target, cell + 1 - WallMargin) : Math.Max(target, cell + WallMargin);
                return false;
            }

            cell += isPositive ? 1 : -1;
            coordinate = isPositive ? cell : cell + 1;
        }

        coordinate = target;
        return true;
    }

    // Spans are half-open so the seam between two stacked boxes is covered by one of them, while a
    // crack between boxes that do not touch stays open. A box the parcel is already inside is behind it.
    private static bool TryFindBoxAhead(Cuboidf[] boxes, int axis, bool isPositive, double localX, double localY,
        double localZ, double localReach, out double nearestSide)
    {
        nearestSide = localReach;
        if (boxes == null) return false;

        double from = Select(axis, localX, localY, localZ);
        bool found = false;
        foreach (Cuboidf box in boxes)
        {
            if (box == null || !SpansHalfOpen(axis, box, localX, localY, localZ)) continue;

            double nearSide = isPositive ? Select(axis, box.X1, box.Y1, box.Z1) : Select(axis, box.X2, box.Y2, box.Z2);
            bool isAhead = isPositive
                ? nearSide >= from && nearSide <= nearestSide
                : nearSide <= from && nearSide >= nearestSide;
            if (!isAhead) continue;

            nearestSide = nearSide;
            found = true;
        }

        return found;
    }

    private static bool SpansHalfOpen(int axis, Cuboidf box, double localX, double localY, double localZ) =>
        (axis == Axis.X || localX >= box.X1 && localX < box.X2)
        && (axis == Axis.Y || localY >= box.Y1 && localY < box.Y2)
        && (axis == Axis.Z || localZ >= box.Z1 && localZ < box.Z2);

    private static SmokeBlockField FieldOfCell(int cellX, int cellY, int cellZ, SmokeBlockField startField,
        Func<int, int, int, SmokeBlockField> fieldAt)
    {
        bool isStartCell = startField != null && cellX == startField.X && cellY == startField.Y && cellZ == startField.Z;
        return isStartCell ? startField : fieldAt(cellX, cellY, cellZ);
    }

    // A cell sealed on every face is solid as far as smoke is concerned, even where its voxels
    // leave a hollow, so a parcel found there is ejected like one buried in geometry.
    private static void PushOutOfCollisionBoxes(ref double x, ref double y, ref double z, SmokeBlockField startField,
        Func<int, int, int, SmokeBlockField> fieldAt)
    {
        int cellX = (int)Math.Floor(x), cellY = (int)Math.Floor(y), cellZ = (int)Math.Floor(z);
        SmokeBlockField field = FieldOfCell(cellX, cellY, cellZ, startField, fieldAt);
        SmokeCell cell = field.Cell;
        if (cell.CollisionBoxes == null) return;

        double localX = x - cellX, localY = y - cellY, localZ = z - cellZ;
        Cuboidf containing = FindContainingBox(cell.CollisionBoxes, localX, localY, localZ);
        bool isSolidForSmoke = cell.SealedFaces == SmokeCellFaces.AllFaces;
        if (containing == null && !isSolidForSmoke) return;

        if (!isSolidForSmoke
            && TryFindFreeExit(containing, cell.CollisionBoxes, localX, localY, localZ, field, out int exitFace))
        {
            int exitAxis = AxisOf(exitFace);
            Select(exitAxis, ref x, ref y, ref z) = Select(exitAxis, cellX, cellY, cellZ)
                + ExitCoordinate(containing, exitFace) + FaceSign(exitFace) * WallMargin;
            return;
        }

        EjectIntoNeighbor(ref x, ref y, ref z, localX, localY, localZ, cellX, cellY, cellZ, fieldAt);
    }

    // An exit must land clear of every box inside the cell, or leave it through an open face;
    // anything else only moves the parcel into the next voxel box, and it would bounce between them.
    private static bool TryFindFreeExit(Cuboidf containing, Cuboidf[] boxes, double localX, double localY,
        double localZ, SmokeBlockField field, out int exitFace)
    {
        exitFace = -1;
        double nearestDistance = double.MaxValue;
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            int axis = AxisOf(face);
            double landing = ExitCoordinate(containing, face) + FaceSign(face) * WallMargin;
            double distance = Math.Abs(landing - Select(axis, localX, localY, localZ));
            bool isFree = landing > 0 && landing < 1
                ? FindContainingBox(boxes, Replace(axis, Axis.X, localX, landing), Replace(axis, Axis.Y, localY, landing),
                    Replace(axis, Axis.Z, localZ, landing)) == null
                : field.IsOpen(face);
            if (!isFree || distance >= nearestDistance) continue;

            nearestDistance = distance;
            exitFace = face;
        }

        return exitFace >= 0;
    }

    // The parcel's own cell is what trapped it, so only the neighbor's side of the face decides
    // whether it may land there; an empty neighbor is preferred to one holding more geometry.
    private static void EjectIntoNeighbor(ref double x, ref double y, ref double z, double localX, double localY,
        double localZ, int cellX, int cellY, int cellZ, Func<int, int, int, SmokeBlockField> fieldAt)
    {
        int bestFace = -1;
        bool bestHasGeometry = true;
        double bestDistance = double.MaxValue;
        for (int face = 0; face < SmokeCellFaces.FaceCount; face++)
        {
            Vec3i normal = BlockFacing.ALLFACES[face].Normali;
            SmokeCell neighbor = fieldAt(cellX + normal.X, cellY + normal.Y, cellZ + normal.Z).Cell;
            if ((neighbor.SealedFaces & SmokeCellFaces.SealedBit(SmokeCellFaces.Opposite(face))) != 0) continue;

            double local = Select(AxisOf(face), localX, localY, localZ);
            double distance = FaceSign(face) > 0 ? 1 - local : local;
            bool hasGeometry = neighbor.CollisionBoxes != null;
            bool isBetter = bestFace < 0
                || bestHasGeometry && !hasGeometry
                || bestHasGeometry == hasGeometry && distance < bestDistance;
            if (!isBetter) continue;

            bestFace = face;
            bestHasGeometry = hasGeometry;
            bestDistance = distance;
        }

        if (bestFace < 0) return;

        int axis = AxisOf(bestFace);
        double cellEdge = FaceSign(bestFace) > 0 ? 1 : 0;
        Select(axis, ref x, ref y, ref z) = Select(axis, cellX, cellY, cellZ) + cellEdge + FaceSign(bestFace) * WallMargin;
    }

    private static Cuboidf FindContainingBox(Cuboidf[] boxes, double localX, double localY, double localZ)
    {
        foreach (Cuboidf box in boxes)
        {
            if (box != null
                && localX > box.X1 && localX < box.X2
                && localY > box.Y1 && localY < box.Y2
                && localZ > box.Z1 && localZ < box.Z2)
            {
                return box;
            }
        }

        return null;
    }

    private static double ExitCoordinate(Cuboidf box, int face) => face switch
    {
        BlockFacing.indexEAST => box.X2,
        BlockFacing.indexWEST => box.X1,
        BlockFacing.indexUP => box.Y2,
        BlockFacing.indexDOWN => box.Y1,
        BlockFacing.indexSOUTH => box.Z2,
        _ => box.Z1
    };

    private static int FaceSign(int face) =>
        face == BlockFacing.indexEAST || face == BlockFacing.indexUP || face == BlockFacing.indexSOUTH ? 1 : -1;

    private static int AxisOf(int face) => face switch
    {
        BlockFacing.indexEAST or BlockFacing.indexWEST => Axis.X,
        BlockFacing.indexUP or BlockFacing.indexDOWN => Axis.Y,
        _ => Axis.Z
    };

    private static int FaceAlong(int axis, bool positive) => axis switch
    {
        Axis.X => positive ? BlockFacing.indexEAST : BlockFacing.indexWEST,
        Axis.Y => positive ? BlockFacing.indexUP : BlockFacing.indexDOWN,
        _ => positive ? BlockFacing.indexSOUTH : BlockFacing.indexNORTH
    };

    private static double Select(int axis, double x, double y, double z) =>
        axis == Axis.X ? x : axis == Axis.Y ? y : z;

    private static double Replace(int replacedAxis, int axis, double original, double replacement) =>
        replacedAxis == axis ? replacement : original;

    private static ref double Select(int axis, ref double x, ref double y, ref double z)
    {
        if (axis == Axis.X) return ref x;
        if (axis == Axis.Y) return ref y;
        return ref z;
    }

    private static ref int Select(int axis, ref int x, ref int y, ref int z)
    {
        if (axis == Axis.X) return ref x;
        if (axis == Axis.Y) return ref y;
        return ref z;
    }

    private static double FiniteComponent(double value) => double.IsFinite(value) ? value : 0;
}
