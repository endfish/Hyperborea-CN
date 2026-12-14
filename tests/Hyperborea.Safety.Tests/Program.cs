using System.Buffers.Binary;
using System.Numerics;
using Hyperborea.Data;
using Hyperborea.Gui;
using Hyperborea.Services.OpcodeUpdaterService;

var passed = 0;
var baseline = new PositionAndRotation(new(12.5f, 3.25f, -14.75f), 1.25f);
const ushort heartbeat = 137;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception("FAIL " + description);
    passed++;
    Console.WriteLine("PASS " + description);
}

byte[] Packet(Vector3? position = null, float? rotation = null)
{
    var data = Enumerable.Range(0, HeartbeatPacketGuard.PacketSize).Select(x => (byte)(x + 1)).ToArray();
    BinaryPrimitives.WriteUInt32LittleEndian(data, heartbeat);
    BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(8), HeartbeatPacketGuard.SerializedPacketSize);
    var p = position ?? baseline.Position;
    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(0x2C), p.X);
    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(0x30), p.Y);
    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(0x34), p.Z);
    BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(0x38), rotation ?? baseline.Rotation);
    return data;
}

void RejectWithoutMutation(byte[] packet, string name, PositionAndRotation? original = null)
{
    var guard = new HeartbeatPacketGuard(heartbeat, original ?? baseline);
    var before = packet.ToArray();
    Check(!guard.TryRewrite(packet) && !guard.IsReady && guard.FailureReason.Length > 0
          && packet.SequenceEqual(before), name);
    Check(!guard.TryRewrite(Packet()), name + " remains latched until a new session");
}

// Synthetic fixture using the native sender's layout, not captured player data.
var nativeFixture = Convert.FromHexString(
    "86000000010203043000000000000000" +
    "A0A1A2A3A4A5A6A7A8A9AAABACADAEAF" +
    "40302010110000000000000000004841" +
    "0000504000006CC10000A03FAABBCCDD");
Check(nativeFixture.Length == 64 && BinaryPrimitives.ReadUInt64LittleEndian(nativeFixture.AsSpan(8)) == 48,
      "Native heartbeat descriptor is 64 bytes but declares a 48-byte serialized IPC");
var fixtureGuard = new HeartbeatPacketGuard(134, baseline);
Check(fixtureGuard.TryRewrite(nativeFixture) && fixtureGuard.IsReady,
      "Regression: a valid declared size of 48 must not trigger automatic shutdown");
Check(HeartbeatPacketGuard.NativePayloadOffset + (HeartbeatPacketGuard.SerializedPacketSize - HeartbeatPacketGuard.IpcHeaderSize)
      == HeartbeatPacketGuard.PacketSize, "Sender copy length covers the complete native payload without overrunning the buffer");

var valid = new HeartbeatPacketGuard(heartbeat, baseline);
Check(!valid.IsReady, "Navigation starts blocked before a matching native heartbeat");
Check(valid.TryRewrite(Packet()) && valid.IsReady, "Matching initial heartbeat validates the supported layout");
var moved = Packet(new(100, -500, 321), -2.5f);
var originalMoved = moved.ToArray();
Check(valid.TryRewrite(moved), "Subsequent exploration coordinates can be replaced");
Check(BinaryPrimitives.ReadSingleLittleEndian(moved.AsSpan(0x2C)) == baseline.Position.X
      && BinaryPrimitives.ReadSingleLittleEndian(moved.AsSpan(0x30)) == baseline.Position.Y
      && BinaryPrimitives.ReadSingleLittleEndian(moved.AsSpan(0x34)) == baseline.Position.Z
      && BinaryPrimitives.ReadSingleLittleEndian(moved.AsSpan(0x38)) == baseline.Rotation,
      "All position components and rotation use the original baseline");
Check(Enumerable.Range(0, moved.Length).All(i => i is >= 0x2C and < 0x3C || moved[i] == originalMoved[i]),
      "All bytes outside position and rotation, including timing and latency, are preserved");

foreach (var length in new[] { 0, 2, 8, 16, 32, 48, 63, 65 })
    RejectWithoutMutation(new byte[length], $"Unsupported actual size {length} is rejected before payload access");
foreach (var size in new ulong[] { 0, 32, 47, 49, 63, 64, 65, ulong.MaxValue })
{
    var bad = Packet();
    BinaryPrimitives.WriteUInt64LittleEndian(bad.AsSpan(8), size);
    RejectWithoutMutation(bad, $"Unsupported declared size {size} is rejected");
}
foreach (var opcode in new uint[] { 0, 138, 65535, 0x10000 + heartbeat })
{
    var bad = Packet();
    BinaryPrimitives.WriteUInt32LittleEndian(bad, opcode);
    RejectWithoutMutation(bad, $"Wrong full opcode {opcode} is rejected");
}
RejectWithoutMutation(Packet(new(20, 3, 4)), "First packet must match original position");
RejectWithoutMutation(Packet(rotation: -2), "First packet must match original rotation");
RejectWithoutMutation(Packet(new(float.NaN, 0, 0)), "NaN packet coordinates are rejected");
RejectWithoutMutation(Packet(new(0, float.PositiveInfinity, 0)), "Infinite packet coordinates are rejected");
RejectWithoutMutation(Packet(rotation: float.NaN), "NaN packet rotation is rejected");
RejectWithoutMutation(Packet(), "Invalid baseline is rejected", new(new(float.NaN, 0, 0), 0));
RejectWithoutMutation(Packet(), "Out-of-range baseline is rejected", new(new(100_001, 0, 0), 0));
RejectWithoutMutation(Packet(), "Invalid baseline rotation is rejected", new(Vector3.Zero, float.PositiveInfinity));
Check(new HeartbeatPacketGuard(heartbeat, baseline).TryRewrite(Packet(rotation: baseline.Rotation + MathF.Tau)),
      "Equivalent wrapped rotation is accepted");
Check(new HeartbeatPacketGuard(heartbeat, baseline, false).TryRewrite(Packet(new(100, 20, -300), 0)),
      "Previously validated recovery baseline can restore from another local map");
var failedAfterReady = new HeartbeatPacketGuard(heartbeat, baseline);
failedAfterReady.TryRewrite(Packet());
Check(!failedAfterReady.TryRewrite(new byte[32]) && !failedAfterReady.IsReady,
      "A layout change revokes readiness even after validation");

Check(PacketOpcodePolicy.TrySelectHeartbeat(false, new uint[] { 999 }, heartbeat, out var autoOpcode)
      && autoOpcode == heartbeat, "Automatic mode selects only the detected heartbeat");
Check(PacketOpcodePolicy.TrySelectHeartbeat(true, new uint[] { 215 }, heartbeat, out var manualOpcode)
      && manualOpcode == 215, "Manual mode selects one heartbeat for the same rewrite path");
Check(!PacketOpcodePolicy.TrySelectHeartbeat(true, new uint[] { 215, 216 }, heartbeat, out _),
      "Manual configuration cannot create a multi-packet outgoing allowlist");
foreach (var bad in new uint[] { 0, 65535, 65536, uint.MaxValue })
    Check(!PacketOpcodePolicy.IsValidList(new uint[] { 137, bad })
          && !PacketOpcodePolicy.TrySelectHeartbeat(true, new[] { bad }, heartbeat, out _),
          $"Invalid opcode {bad} invalidates the entire configuration");
Check(!PacketOpcodePolicy.TrySelectHeartbeat(false, Array.Empty<uint>(), 0, out _), "Failed automatic detection cannot enable exploration");
Check(OpcodeFile.TryParse("ZoneUp=0x89\nZoneDown=581, 0x1E6", out var parsed)
      && parsed.ZoneUp.SequenceEqual(new uint[] { 137 }) && parsed.ZoneDown.SequenceEqual(new uint[] { 581, 486 }),
      "Decimal and hexadecimal opcode configuration remains supported");
foreach (var invalid in new[] { "ZoneDown=1,garbage", "ZoneDown=1,0", "ZoneDown=65536", "ZoneDown=1,", "ZoneUp=137", "ZoneDown=1\nZoneDown=2", "ZoneDown=1\nZoneUp=2\nZoneUp=3" })
    Check(!OpcodeFile.TryParse(invalid, out _), "Malformed opcode file is rejected: " + invalid.Replace('\n', ';'));
var repo = args.Length > 0 ? args[0] : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var opcodes = Path.Combine(repo, "opcodes");
foreach (var file in Directory.GetFiles(opcodes, "*.txt"))
    Check(OpcodeFile.TryLoadExact(opcodes, Path.GetFileNameWithoutExtension(file), out _), "Historical opcode file parses: " + Path.GetFileName(file));
Check(!OpcodeFile.TryLoadExact(opcodes, "2099.01.01.0000.0000", out _),
      "Unknown game version does not fall back to any other bundled version");
Check(!OpcodeFile.TryLoadExact(opcodes, "../2026.11.25.0000.0000", out _), "Non-version path is rejected");
var reader = new YamlDotNet.Serialization.DeserializerBuilder().IgnoreUnmatchedProperties().Build();
var writer = new YamlDotNet.Serialization.SerializerBuilder().Build();
var legacyConfig = reader.Deserialize<Hyperborea.Config>("RecoveryRequired: true\nRecoveryTerritory: 177\nRecoveryPosition: { X: 12.5, Y: 3.25, Z: -14.75 }\n");
Check(legacyConfig.RecoveryRequired && legacyConfig.RecoveryTerritory == 177
      && legacyConfig.RecoveryPosition.ToVector3() == baseline.Position && legacyConfig.RecoveryRotation == null,
      "Legacy recovery configuration loads without inventing a missing rotation");
Check(!RecoveryBaseline.TryRestore(legacyConfig.RecoveryPosition.ToVector3(), legacyConfig.RecoveryRotation,
      legacyConfig.RecoveryHeartbeatValidated, legacyConfig.RecoveryGameVersion, "2026.11.25.0000.0000", out _),
      "Legacy recovery record cannot bypass layout validation");
var newConfig = new Hyperborea.Config
{
    RecoveryRequired = true, RecoveryTerritory = 177, RecoveryPosition = new(12.5f, 3.25f, -14.75f),
    RecoveryRotation = baseline.Rotation, RecoveryHeartbeatValidated = true, RecoveryGameVersion = "2026.11.25.0000.0000",
};
var restoredConfig = reader.Deserialize<Hyperborea.Config>(writer.Serialize(newConfig));
Check(RecoveryBaseline.TryRestore(restoredConfig.RecoveryPosition.ToVector3(), restoredConfig.RecoveryRotation,
      restoredConfig.RecoveryHeartbeatValidated, restoredConfig.RecoveryGameVersion, "2026.11.25.0000.0000", out var recovered)
      && recovered == baseline && restoredConfig.RecoveryTerritory == 177,
      "Verified recovery position, rotation and exact game version survive YAML roundtrip");
Check(!RecoveryBaseline.TryRestore(baseline.Position, baseline.Rotation, true, "old", "new", out _),
      "Another game version cannot reuse a validated packet layout");
Check(!RecoveryBaseline.TryRestore(baseline.Position, baseline.Rotation, false, "same", "same", out _),
      "Unfinished arming cannot be treated as a verified recovery session");
Check(!RecoveryBaseline.TryRestore(baseline.Position, baseline.Rotation, true, "", "", out _),
      "Missing game version cannot authenticate a recovery baseline");
Check(!RecoveryBaseline.TryRestore(baseline.Position, float.NaN, true, "same", "same", out _),
      "Invalid saved rotation cannot be used for recovery");
Check(TerritoryCompatibility.GetCategoryLabel(0, false, false) == "普通区域·城市", "Ordinary city territory 820 is labeled as a normal area");
Check(TerritoryCompatibility.GetCategoryLabel(9, true, true) == "任务场景·单人战斗", "Quest battle territory 863 is not labeled as the ordinary city");
Check(TerritoryCompatibility.GetCategoryLabel(29, false, true).StartsWith("任务场景"), "Second quest battle type is recognized");
foreach (var use in new uint[] { 7, 12, 15, 54 })
    Check(TerritoryCompatibility.GetCategoryLabel(use, false, false).StartsWith("任务"), $"Quest/cutscene area type {use} is distinguished");
Check(TerritoryCompatibility.GetCategoryLabel(0, true, true).StartsWith("任务"), "An explicit quest battle reference takes precedence over generic intended use");
Check(TerritoryCompatibility.GetCategoryLabel(3, false, true) == "副本区域", "Normal dungeon is not confused with a single-player quest");
Check(TerritoryCompatibility.GetCategoryLabel(999, false, false) == "特殊区域", "Unknown intended use is not represented as a verified normal area");
var cityLabel = TerritoryCompatibility.FormatLabel("游末邦", 820, 0, false, false);
var questLabel = TerritoryCompatibility.FormatLabel("游末邦", 863, 9, true, true);
Check(cityLabel != questLabel && cityLabel.Contains("ID 820") && questLabel.Contains("ID 863") && questLabel.Contains("已复现崩溃"),
      "Same-name map variants display distinct type, ID, and crash warning");
Check(TerritoryCompatibility.GetWarning(863) is { ReproducedLocally: true, AlternativeTerritory: 820 }, "Confirmed quest crash offers an explicit normal-map alternative");
Check(TerritoryCompatibility.GetWarning(820) == null, "A crash in territory 863 does not blacklist ordinary territory 820");
foreach (var id in new uint[] { 659, 456, 459 })
{
    Check(TerritoryCompatibility.GetWarning(id) is { ReproducedLocally: false }, $"Historical crash {id} is not claimed as locally reproduced");
    Check(!TerritoryCompatibility.CanProceedAfterWarning(id, false), $"Historical crash {id} also requires explicit confirmation");
}
Check(!TerritoryCompatibility.CanProceedAfterWarning(863, false), "Known crashing quest cannot load through an unacknowledged request");
Check(TerritoryCompatibility.CanProceedAfterWarning(863, true), "Warning does not silently remove the maintainer's explicit choice");
Check(!TerritoryCompatibility.CanProceedAfterWarning(659, false), "Acknowledging one request does not globally suppress other crash warnings");
Check(TerritoryCompatibility.CanProceedAfterWarning(820, false), "Ordinary city selection does not need an unrelated crash override");
if (args.Length > 1)
{
    var contract = AssemblyContract.ReadFlightHook(args[1]);
    Check(contract.HookDelegate == "FFXIVClientStructs.FFXIV.Client.Game.Control.Control+Delegates+GetFlightAllowedStatus",
          "Built plugin uses the client-generated flight delegate");
    Check(contract.ReturnType == "FFXIVClientStructs.FFXIV.Client.Game.Control.Control+FlightAllowedStatus" && contract.ParameterCount == 0,
          "Built flight detour exactly matches the enum return and zero-argument contract");
}
Console.WriteLine($"All {passed} safety checks passed.");
