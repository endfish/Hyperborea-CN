using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Threading;
using Hyperborea.Gui;

namespace Hyperborea.Data;

// This is the one layout supported by upstream, not a claim that every CN
// client uses it. A fresh session must also match its first packet to the
// stationary player's baseline before any map navigation is allowed.
public sealed class HeartbeatPacketGuard(ushort opcode, PositionAndRotation baseline, bool requireBaselineMatch = true)
{
    public const int PacketSize = 0x40;
    public const int NativePayloadOffset = 0x20;
    public const int IpcHeaderSize = 0x10;
    // The sender copies (serialized size - IPC header size) bytes from
    // native +0x20. Its 64-byte native descriptor therefore declares a
    // 48-byte serialized IPC, not a 64-byte serialized IPC.
    public const int SerializedPacketSize = IpcHeaderSize + PacketSize - NativePayloadOffset;
    public const int SizeOffset = 0x08;
    public const int PositionOffset = 0x2C;
    public const int RotationOffset = 0x38;
    private const float CoordinateLimit = 100_000f;
    private readonly object sync = new();
    private int ready;
    private string failureReason = "";

    public ushort Opcode { get; } = opcode;
    public bool IsReady => Volatile.Read(ref ready) != 0 && FailureReason.Length == 0;
    public string FailureReason => Volatile.Read(ref failureReason);

    public static bool IsValidBaseline(PositionAndRotation value) =>
        IsValidPosition(value.Position) && float.IsFinite(value.Rotation);

    public bool Reject(string reason)
    {
        Interlocked.CompareExchange(ref failureReason, reason, "");
        return false;
    }

    public bool TryRewrite(Span<byte> packet)
    {
        lock (sync)
        {
            if (FailureReason.Length != 0)
                return false;
            if (!IsValidBaseline(baseline))
                return Reject("原始坐标或朝向无效。");
            if (packet.Length != PacketSize
                || BinaryPrimitives.ReadUInt64LittleEndian(packet[SizeOffset..]) != SerializedPacketSize)
                return Reject("保活包的内存大小或 IPC 长度与支持的布局不一致；未放行该数据包。");
            if (BinaryPrimitives.ReadUInt32LittleEndian(packet) != Opcode)
                return Reject("保活包标识与本次会话不一致。");

            var position = new Vector3(ReadFloat(packet, PositionOffset), ReadFloat(packet, PositionOffset + 4), ReadFloat(packet, PositionOffset + 8));
            var rotation = ReadFloat(packet, RotationOffset);
            if (!IsValidPosition(position) || !float.IsFinite(rotation))
                return Reject("保活包中的坐标或朝向无效，无法确认布局。");
            if (ready == 0 && requireBaselineMatch
                && (Vector3.DistanceSquared(position, baseline.Position) > 0.01f
                    || MathF.Abs(MathF.IEEERemainder(rotation - baseline.Rotation, MathF.Tau)) > 0.01f))
                return Reject("首个保活包与启用前的位置或朝向不一致，拒绝开始探索。");

            // Only these sixteen bytes may be changed. Timing, latency and
            // all other header/payload fields remain exactly as received.
            WriteFloat(packet, PositionOffset, baseline.Position.X);
            WriteFloat(packet, PositionOffset + 4, baseline.Position.Y);
            WriteFloat(packet, PositionOffset + 8, baseline.Position.Z);
            WriteFloat(packet, RotationOffset, baseline.Rotation);
            Volatile.Write(ref ready, 1);
            return true;
        }
    }

    private static bool IsValidPosition(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z)
        && MathF.Abs(value.X) <= CoordinateLimit && MathF.Abs(value.Y) <= CoordinateLimit && MathF.Abs(value.Z) <= CoordinateLimit;

    private static float ReadFloat(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);

    private static void WriteFloat(Span<byte> data, int offset, float value) =>
        BinaryPrimitives.WriteSingleLittleEndian(data[offset..], value);
}
