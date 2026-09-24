using System;
using System.Collections.Generic;
using System.IO;
using ProtoBuf;

namespace RealSmoke.Smoke.Simulation;

public sealed class SmokeParcelPacketWriter
{
    public const int DefaultPartRecordByteBudget = 32 * 1024;
    private const int RecordsFieldNumber = 6;
    private const long NoPhysicsStep = long.MinValue;

    private readonly int partRecordByteBudget;
    private readonly MemoryStream encodedRecords = new MemoryStream();
    private readonly Dictionary<SmokeParcelHandle, EncodedRecord> encodedByParcel = new Dictionary<SmokeParcelHandle, EncodedRecord>();
    private readonly List<EncodedRecord> revisionRecords = new List<EncodedRecord>();
    private readonly List<int> partEndIndices = new List<int>();
    private readonly MemoryStream encodedHeader = new MemoryStream();
    private readonly SmokeParcelReplicationBatch header = new SmokeParcelReplicationBatch();
    private long cachedPhysicsStep = NoPhysicsStep;

    public SmokeParcelPacketWriter(int partRecordByteBudget = DefaultPartRecordByteBudget)
    {
        if (partRecordByteBudget < 1) throw new ArgumentOutOfRangeException(nameof(partRecordByteBudget));
        this.partRecordByteBudget = partRecordByteBudget;
    }

    public long EncodedRecordCount { get; private set; }

    public void SyncToPhysicsStep(long physicsStep)
    {
        if (physicsStep == cachedPhysicsStep) return;
        cachedPhysicsStep = physicsStep;
        encodedByParcel.Clear();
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
        revisionRecords.Clear();
        for (int parcelIndex = 0; parcelIndex < parcels.Count; parcelIndex++)
        {
            revisionRecords.Add(GetOrEncode(parcels[parcelIndex], sources[parcelIndex]));
        }

        SplitIntoParts();
        int partStartIndex = 0;
        for (int partIndex = 0; partIndex < partEndIndices.Count; partIndex++)
        {
            packets.Add(AssemblePart(revision, effectiveDistance, partIndex, partStartIndex, partEndIndices[partIndex]));
            partStartIndex = partEndIndices[partIndex];
        }
    }

    private EncodedRecord GetOrEncode(SmokeParcelHandle parcel, in SmokeParcelReplicationSource source)
    {
        if (encodedByParcel.TryGetValue(parcel, out EncodedRecord encoded)) return encoded;

        int offset = (int)encodedRecords.Length;
        encodedRecords.Position = offset;
        SmokeParcelReplicationRecord record = SmokeParcelReplicationRecord.Create(parcel, SmokeParcelReplicationState.From(source));
        Serializer.SerializeWithLengthPrefix(encodedRecords, record, PrefixStyle.Base128, RecordsFieldNumber);
        encoded = new EncodedRecord(offset, (int)encodedRecords.Position - offset);
        encodedByParcel.Add(parcel, encoded);
        EncodedRecordCount++;
        return encoded;
    }

    private void SplitIntoParts()
    {
        partEndIndices.Clear();
        int partBytes = 0;
        for (int recordIndex = 0; recordIndex < revisionRecords.Count; recordIndex++)
        {
            int recordLength = revisionRecords[recordIndex].Length;
            if (partBytes > 0 && partBytes + recordLength > partRecordByteBudget)
            {
                partEndIndices.Add(recordIndex);
                partBytes = 0;
            }

            partBytes += recordLength;
        }

        partEndIndices.Add(revisionRecords.Count);
    }

    private byte[] AssemblePart(uint revision, float effectiveDistance, int partIndex, int startIndex, int endIndex)
    {
        header.Revision = revision;
        header.PartIndex = partIndex;
        header.PartCount = partEndIndices.Count;
        header.EffectiveDistance = effectiveDistance;
        encodedHeader.SetLength(0);
        Serializer.Serialize(encodedHeader, header);

        int packetLength = (int)encodedHeader.Length;
        for (int recordIndex = startIndex; recordIndex < endIndex; recordIndex++)
        {
            packetLength += revisionRecords[recordIndex].Length;
        }

        byte[] packet = new byte[packetLength];
        Buffer.BlockCopy(encodedHeader.GetBuffer(), 0, packet, 0, (int)encodedHeader.Length);
        int cursor = (int)encodedHeader.Length;
        byte[] recordBytes = encodedRecords.GetBuffer();
        for (int recordIndex = startIndex; recordIndex < endIndex; recordIndex++)
        {
            EncodedRecord encoded = revisionRecords[recordIndex];
            Buffer.BlockCopy(recordBytes, encoded.Offset, packet, cursor, encoded.Length);
            cursor += encoded.Length;
        }

        return packet;
    }

    private readonly record struct EncodedRecord(int Offset, int Length);
}
