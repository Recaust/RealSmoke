using System;
using System.Collections.Generic;
using System.Buffers.Binary;

namespace RealSmoke.Smoke.Simulation;

/// <summary>
/// Keeps each slot's last encoded record and encodes it again only once its parcel's state
/// differs, so every player served before a parcel next moves shares one encoding.
/// The packets <see cref="Write"/> returns are reused by the next call, so they must be sent
/// before it; the engine serializes a custom packet synchronously, which makes that safe.
/// </summary>
public sealed class SmokeParcelPacketWriter
{
    public const int DefaultPartRecordByteBudget = 32 * 1024;
    private const int VarintWireType = 0;
    private const int LengthDelimitedWireType = 2;
    private const int Fixed32WireType = 5;
    private const int VarintPayloadBits = 7;
    private const int VarintContinuationBit = 0x80;
    private const byte RevisionTag = (SmokeParcelRecordCodec.RevisionFieldNumber << 3) | VarintWireType;
    private const byte PartIndexTag = (SmokeParcelRecordCodec.PartIndexFieldNumber << 3) | VarintWireType;
    private const byte PartCountTag = (SmokeParcelRecordCodec.PartCountFieldNumber << 3) | VarintWireType;
    private const byte EffectiveDistanceTag = (SmokeParcelRecordCodec.EffectiveDistanceFieldNumber << 3) | Fixed32WireType;
    private const byte PackedRecordsTag = (SmokeParcelRecordCodec.PackedRecordsFieldNumber << 3) | LengthDelimitedWireType;
    private const int HeaderTagCount = 4;

    private readonly int partRecordByteBudget;
    private byte[] encodedRecords = Array.Empty<byte>();
    private SmokeParcelHandle[] encodedParcels = Array.Empty<SmokeParcelHandle>();
    private SmokeParcelReplicationSource[] encodedSources = Array.Empty<SmokeParcelReplicationSource>();
    private bool[] isSlotEncoded = Array.Empty<bool>();
    private readonly List<int> revisionRecordOffsets = new List<int>();
    private readonly List<byte[]> packetsByPartIndex = new List<byte[]>();

    public SmokeParcelPacketWriter(int partRecordByteBudget = DefaultPartRecordByteBudget)
    {
        if (partRecordByteBudget < 1) throw new ArgumentOutOfRangeException(nameof(partRecordByteBudget));
        this.partRecordByteBudget = partRecordByteBudget;
    }

    public long EncodedRecordCount { get; private set; }
    public int RecordsPerPart => Math.Max(1, partRecordByteBudget / SmokeParcelRecordCodec.RecordLength);

    public void Write(
        uint revision,
        float effectiveDistance,
        List<SmokeParcelHandle> parcels,
        List<SmokeParcelReplicationSource> sources,
        List<byte[]> packets)
    {
        int partCount = PartCount(parcels, sources);
        packets.Clear();
        for (int partIndex = 0; partIndex < partCount; partIndex++)
            packets.Add(WritePart(revision, effectiveDistance, parcels, sources, partIndex));
    }

    public int PartCount(List<SmokeParcelHandle> parcels, List<SmokeParcelReplicationSource> sources)
    {
        if (parcels.Count != sources.Count)
        {
            throw new ArgumentException("Parcel handles and sources must have matching counts.");
        }

        return Math.Max(1, (parcels.Count + RecordsPerPart - 1) / RecordsPerPart);
    }

    public byte[] WritePart(uint revision, float effectiveDistance, List<SmokeParcelHandle> parcels,
        List<SmokeParcelReplicationSource> sources, int partIndex)
    {
        int partCount = PartCount(parcels, sources);
        if (partIndex < 0 || partIndex >= partCount) throw new ArgumentOutOfRangeException(nameof(partIndex));

        int startIndex = partIndex * RecordsPerPart;
        int endIndex = Math.Min(startIndex + RecordsPerPart, parcels.Count);
        revisionRecordOffsets.Clear();
        for (int parcelIndex = startIndex; parcelIndex < endIndex; parcelIndex++)
        {
            revisionRecordOffsets.Add(GetOrEncode(parcels[parcelIndex], sources[parcelIndex]));
        }

        return AssemblePart(revision, effectiveDistance, partIndex, partCount, 0, revisionRecordOffsets.Count);
    }

    private int GetOrEncode(SmokeParcelHandle parcel, in SmokeParcelReplicationSource source)
    {
        int slot = (int)parcel.SlotId;
        EnsureSlotCapacity(slot);
        int offset = slot * SmokeParcelRecordCodec.RecordLength;
        if (isSlotEncoded[slot] && encodedParcels[slot].Equals(parcel) && encodedSources[slot].Equals(source)) return offset;

        SmokeParcelRecordCodec.Write(encodedRecords.AsSpan(offset, SmokeParcelRecordCodec.RecordLength), parcel, source);
        isSlotEncoded[slot] = true;
        encodedParcels[slot] = parcel;
        encodedSources[slot] = source;
        EncodedRecordCount++;
        return offset;
    }

    private void EnsureSlotCapacity(int slot)
    {
        if (slot < isSlotEncoded.Length) return;

        int slotCapacity = Math.Max(slot + 1, 2 * isSlotEncoded.Length);
        Array.Resize(ref isSlotEncoded, slotCapacity);
        Array.Resize(ref encodedParcels, slotCapacity);
        Array.Resize(ref encodedSources, slotCapacity);
        Array.Resize(ref encodedRecords, slotCapacity * SmokeParcelRecordCodec.RecordLength);
    }

    private byte[] AssemblePart(uint revision, float effectiveDistance, int partIndex, int partCount, int startIndex, int endIndex)
    {
        int headerLength = HeaderTagCount * sizeof(byte) + sizeof(float)
            + VarintLength(revision) + VarintLength((uint)partIndex) + VarintLength((uint)partCount);
        int recordBytes = (endIndex - startIndex) * SmokeParcelRecordCodec.RecordLength;
        int fieldPrefixLength = recordBytes == 0 ? 0 : sizeof(byte) + VarintLength((uint)recordBytes);
        byte[] packet = PartBuffer(partIndex, headerLength + fieldPrefixLength + recordBytes);
        int cursor = WriteHeader(packet, revision, effectiveDistance, partIndex, partCount);
        if (recordBytes == 0) return packet;

        packet[cursor++] = PackedRecordsTag;
        cursor = WriteVarint(packet, cursor, (uint)recordBytes);
        byte[] encodedBytes = encodedRecords;
        for (int recordIndex = startIndex; recordIndex < endIndex; recordIndex++)
        {
            Buffer.BlockCopy(encodedBytes, revisionRecordOffsets[recordIndex], packet, cursor, SmokeParcelRecordCodec.RecordLength);
            cursor += SmokeParcelRecordCodec.RecordLength;
        }

        return packet;
    }

    private static int WriteHeader(byte[] packet, uint revision, float effectiveDistance, int partIndex, int partCount)
    {
        int cursor = 0;
        packet[cursor++] = RevisionTag;
        cursor = WriteVarint(packet, cursor, revision);
        packet[cursor++] = PartIndexTag;
        cursor = WriteVarint(packet, cursor, (uint)partIndex);
        packet[cursor++] = PartCountTag;
        cursor = WriteVarint(packet, cursor, (uint)partCount);
        packet[cursor++] = EffectiveDistanceTag;
        BinaryPrimitives.WriteSingleLittleEndian(packet.AsSpan(cursor), effectiveDistance);
        return cursor + sizeof(float);
    }

    private byte[] PartBuffer(int partIndex, int packetLength)
    {
        if (partIndex == packetsByPartIndex.Count) packetsByPartIndex.Add(null);
        byte[] packet = packetsByPartIndex[partIndex];
        if (packet?.Length == packetLength) return packet;

        packet = new byte[packetLength];
        packetsByPartIndex[partIndex] = packet;
        return packet;
    }

    private static int VarintLength(uint value)
    {
        int length = 1;
        while ((value >>= VarintPayloadBits) != 0) length++;
        return length;
    }

    private static int WriteVarint(byte[] destination, int cursor, uint value)
    {
        uint remaining = value;
        while (remaining >= VarintContinuationBit)
        {
            destination[cursor++] = (byte)(remaining | VarintContinuationBit);
            remaining >>= VarintPayloadBits;
        }

        destination[cursor++] = (byte)remaining;
        return cursor;
    }
}
