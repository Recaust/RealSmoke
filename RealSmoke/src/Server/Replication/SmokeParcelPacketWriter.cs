using System;
using System.Collections.Generic;
using System.IO;
using ProtoBuf;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelPacketWriter
{
    public const int DefaultPartRecordByteBudget = 32 * 1024;
    private const long NoPhysicsStep = long.MinValue;
    private const int LengthDelimitedWireType = 2;
    private const int VarintPayloadBits = 7;
    private const int VarintContinuationBit = 0x80;
    private const byte PackedRecordsTag = (SmokeParcelRecordCodec.PackedRecordsFieldNumber << 3) | LengthDelimitedWireType;

    private readonly int partRecordByteBudget;
    private readonly MemoryStream encodedRecords = new MemoryStream();
    private readonly byte[] recordScratch = new byte[SmokeParcelRecordCodec.RecordLength];
    private readonly Dictionary<SmokeParcelHandle, int> encodedOffsetByParcel = new Dictionary<SmokeParcelHandle, int>();
    private readonly List<int> revisionRecordOffsets = new List<int>();
    private readonly MemoryStream encodedHeader = new MemoryStream();
    private readonly SmokeParcelReplicationBatch header = new SmokeParcelReplicationBatch();
    private long cachedSimulationSlice = NoPhysicsStep;

    public SmokeParcelPacketWriter(int partRecordByteBudget = DefaultPartRecordByteBudget)
    {
        if (partRecordByteBudget < 1) throw new ArgumentOutOfRangeException(nameof(partRecordByteBudget));
        this.partRecordByteBudget = partRecordByteBudget;
    }

    public long EncodedRecordCount { get; private set; }

    public void SyncToSimulationSlice(long simulationSlice)
    {
        if (simulationSlice == cachedSimulationSlice) return;
        cachedSimulationSlice = simulationSlice;
        encodedOffsetByParcel.Clear();
        encodedRecords.SetLength(0);
    }

    public void Write(
        uint revision,
        float effectiveDistance,
        List<SmokeParcelHandle> parcels,
        List<SmokeParcelReplicationSource> sources,
        List<byte[]> packets)
    {
        if (parcels.Count != sources.Count)
        {
            throw new ArgumentException("Parcel handles and sources must have matching counts.");
        }

        packets.Clear();
        revisionRecordOffsets.Clear();
        for (int parcelIndex = 0; parcelIndex < parcels.Count; parcelIndex++)
        {
            revisionRecordOffsets.Add(GetOrEncode(parcels[parcelIndex], sources[parcelIndex]));
        }

        int recordsPerPart = Math.Max(1, partRecordByteBudget / SmokeParcelRecordCodec.RecordLength);
        int partCount = Math.Max(1, (revisionRecordOffsets.Count + recordsPerPart - 1) / recordsPerPart);
        for (int partIndex = 0; partIndex < partCount; partIndex++)
        {
            int startIndex = partIndex * recordsPerPart;
            int endIndex = Math.Min(startIndex + recordsPerPart, revisionRecordOffsets.Count);
            packets.Add(AssemblePart(revision, effectiveDistance, partIndex, partCount, startIndex, endIndex));
        }
    }

    private int GetOrEncode(SmokeParcelHandle parcel, in SmokeParcelReplicationSource source)
    {
        if (encodedOffsetByParcel.TryGetValue(parcel, out int offset)) return offset;

        offset = (int)encodedRecords.Length;
        SmokeParcelRecordCodec.Write(recordScratch, parcel, source);
        encodedRecords.Position = offset;
        encodedRecords.Write(recordScratch, 0, recordScratch.Length);
        encodedOffsetByParcel.Add(parcel, offset);
        EncodedRecordCount++;
        return offset;
    }

    private byte[] AssemblePart(uint revision, float effectiveDistance, int partIndex, int partCount, int startIndex, int endIndex)
    {
        header.Revision = revision;
        header.PartIndex = partIndex;
        header.PartCount = partCount;
        header.EffectiveDistance = effectiveDistance;
        encodedHeader.SetLength(0);
        Serializer.Serialize(encodedHeader, header);

        int headerLength = (int)encodedHeader.Length;
        int recordBytes = (endIndex - startIndex) * SmokeParcelRecordCodec.RecordLength;
        int fieldPrefixLength = recordBytes == 0 ? 0 : sizeof(byte) + VarintLength(recordBytes);
        byte[] packet = new byte[headerLength + fieldPrefixLength + recordBytes];
        Buffer.BlockCopy(encodedHeader.GetBuffer(), 0, packet, 0, headerLength);
        if (recordBytes == 0) return packet;

        int cursor = headerLength;
        packet[cursor++] = PackedRecordsTag;
        cursor = WriteVarint(packet, cursor, recordBytes);
        byte[] encodedBytes = encodedRecords.GetBuffer();
        for (int recordIndex = startIndex; recordIndex < endIndex; recordIndex++)
        {
            Buffer.BlockCopy(encodedBytes, revisionRecordOffsets[recordIndex], packet, cursor, SmokeParcelRecordCodec.RecordLength);
            cursor += SmokeParcelRecordCodec.RecordLength;
        }

        return packet;
    }

    private static int VarintLength(int value)
    {
        int length = 1;
        while ((value >>= VarintPayloadBits) != 0) length++;
        return length;
    }

    private static int WriteVarint(byte[] destination, int cursor, int value)
    {
        uint remaining = (uint)value;
        while (remaining >= VarintContinuationBit)
        {
            destination[cursor++] = (byte)(remaining | VarintContinuationBit);
            remaining >>= VarintPayloadBits;
        }

        destination[cursor++] = (byte)remaining;
        return cursor;
    }
}
