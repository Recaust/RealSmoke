using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.GameContent;

namespace RealSmoke;

[HarmonyPatch(typeof(BlockEntityStoneCoffin))]
[HarmonyPatch("OnAsyncParticleTick", MethodType.Normal)]
public class BlockEntityStoneCoffin_Patch
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = new List<CodeInstruction>(instructions);

        for (int i = 0; i < codes.Count - 1; i++)
        {
            if (codes[i].opcode == OpCodes.Ldc_I4_6 &&
                (codes[i + 1].opcode == OpCodes.Blt || codes[i + 1].opcode == OpCodes.Blt_S))
            {
                var skipLabel = codes[i + 1].operand;

                // Always jumps past the smoke particle code.
                codes.Insert(i + 2, new CodeInstruction(OpCodes.Br, skipLabel));

                break;
            }
        }

        return codes;
    }
}
