using System.Collections.Generic;
using System.Linq;

namespace Hyperborea.Data;

public static class PacketOpcodePolicy
{
    public static bool IsValidList(IEnumerable<uint> values)
    {
        var entries = values?.ToArray();
        return entries is { Length: > 0 } && entries.All(x => x > 0 && x < ushort.MaxValue);
    }

    // Do not turn a manually configured list into a general outgoing allowlist.
    public static bool TrySelectHeartbeat(bool useManual, IEnumerable<uint> configured, ushort detected, out ushort opcode)
    {
        opcode = 0;
        if (!useManual)
        {
            if (detected is 0 or ushort.MaxValue) return false;
            opcode = detected;
            return true;
        }

        var entries = configured?.Distinct().ToArray();
        if (entries is not { Length: 1 } || !IsValidList(entries)) return false;
        opcode = (ushort)entries[0];
        return true;
    }
}
