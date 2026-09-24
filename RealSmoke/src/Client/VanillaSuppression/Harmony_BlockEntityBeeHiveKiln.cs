using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.GameContent;

namespace RealSmoke;

[HarmonyPatch(typeof(BlockEntityBeeHiveKiln), "OnClientTick50ms")]
public class BlockEntityBeeHiveKiln_Patch
{
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = new List<CodeInstruction>(instructions);
            
        for (int i = 0; i < codes.Count - 1; i++)
        {
            // Look for: ldc.i4.s 9 followed by bne.un
            if (codes[i].opcode == OpCodes.Ldc_I4_S && 
                codes[i].operand is sbyte && 
                (sbyte)codes[i].operand == 9 &&
                codes[i + 1].opcode == OpCodes.Bne_Un)
            {
                // Get the target label from the bne.un instruction
                var skipLabel = codes[i + 1].operand;
                    
                // Insert an unconditional branch right after bne.un
                // This will always jump to IL_0196, skipping the smoke particle code
                codes.Insert(i + 2, new CodeInstruction(OpCodes.Br, skipLabel));
                    
                break;
            }
        }
            
        return codes;
    }
}