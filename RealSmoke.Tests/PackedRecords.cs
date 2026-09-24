using System;
using System.Collections.Generic;
using RealSmoke.Smoke.Simulation;

namespace RealSmoke.Tests;

internal static class PackedRecords
{
    public static byte[] Pack(params (SmokeParcelHandle Handle, SmokeParcelReplicationSource Source)[] records)
    {
        byte[] packed = new byte[records.Length * SmokeParcelRecordCodec.RecordLength];
        for (int index = 0; index < records.Length; index++)
        {
            SmokeParcelRecordCodec.Write(
                packed.AsSpan(index * SmokeParcelRecordCodec.RecordLength, SmokeParcelRecordCodec.RecordLength),
                records[index].Handle,
                records[index].Source);
        }

        return packed;
    }

    public static List<SmokeParcelReplica> Unpack(SmokeParcelReplicationBatch batch)
    {
        List<SmokeParcelReplica> replicas = new List<SmokeParcelReplica>();
        byte[] packed = batch.PackedRecords ?? Array.Empty<byte>();
        for (int offset = 0; offset < packed.Length; offset += SmokeParcelRecordCodec.RecordLength)
        {
            replicas.Add(SmokeParcelRecordCodec.Read(packed.AsSpan(offset, SmokeParcelRecordCodec.RecordLength)));
        }

        return replicas;
    }
}
