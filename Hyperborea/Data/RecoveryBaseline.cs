using System.Numerics;
using Hyperborea.Gui;

namespace Hyperborea.Data;

public static class RecoveryBaseline
{
    public static bool TryRestore(Vector3 position, float? rotation, bool wasValidated,
        string savedGameVersion, string currentGameVersion, out PositionAndRotation baseline)
    {
        baseline = default;
        if (!wasValidated || rotation is not { } value || string.IsNullOrWhiteSpace(currentGameVersion)
            || savedGameVersion != currentGameVersion)
            return false;
        var restored = new PositionAndRotation(position, value);
        if (!HeartbeatPacketGuard.IsValidBaseline(restored)) return false;
        baseline = restored;
        return true;
    }
}
