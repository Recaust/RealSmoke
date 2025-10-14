using BenchmarkDotNet.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Common.Entities;

namespace BenchMark;

public class NonSealedEntityClass : Entity;
public sealed class SealedEntityClass : Entity;

[MemoryDiagnoser]
public class SealingTest
{
    private Entity[] SealedTestEntities;

    private Entity[] NonSealedTestEntities;

    public SealingTest()
    {
        SealedTestEntities = new Entity[100000];
        NonSealedTestEntities = new Entity[100000];
        for (int i = 0; i < 100000; i++)
        {
            SealedTestEntities[i] = new SealedEntityClass();
            NonSealedTestEntities[i] = new NonSealedEntityClass();
        }
    }

    [Benchmark(Baseline = true)]
    public int Sealed()
    {
        int count = 0;
        foreach (var entity in SealedTestEntities)
        {
            if (entity is SealedEntityClass)
            {
                count++;
            }
        }
        return count;
    }

    [Benchmark]
    public int NonSealed()
    {
        int count = 0;
        foreach (var entity in NonSealedTestEntities)
        {
            if (entity is NonSealedEntityClass)
            {
                count++;
            }
        }
        return count;
    }
}
