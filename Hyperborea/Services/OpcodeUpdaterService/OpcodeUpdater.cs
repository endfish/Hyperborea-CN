using Dalamud.Plugin.Ipc.Exceptions;
using ECommons.Configuration;
using Hyperborea.Data;
using System.Globalization;
using System.IO;
using System.Net.Http;

namespace Hyperborea.Services.OpcodeUpdaterService;
public unsafe class OpcodeUpdater : IDisposable
{
    volatile bool Disposed = false;
    public static string CurrentVersion => $"{CSFramework.Instance()->GameVersionString}_{P.GetType().Assembly.GetName().Version}";
    public static readonly uint[] KnownCnZoneDownFallback = [0x3C9, 0x2D8];

    private OpcodeUpdater()
    {
        if (CurrentVersion == C.GameVersion && PacketOpcodePolicy.IsValidList(C.OpcodesZoneDown))
        {
            PluginLog.Information("No opcode update required");
            P.AllowedOperation = true;
        }
        else
        {
            PluginLog.Information("New game version detected, opcode update required");
            RunForCurrentVersion();
        }
    }

    public void RunForCurrentVersion()
    {
        if (P.Enabled) return;
        var v = CSFramework.Instance()->GameVersionString;
        if (!C.ManualOpcodeManagement)
        {
            S.ThreadPool.Run(() => UpdateOpcodes(v));
        }
    }

    private void UpdateOpcodes(string gameVersion)
    {
        try
        {
            if (Disposed) throw new Exception("Opcode updater was disposed");

            if (TryLoadRemoteOpcodes(gameVersion, out var remoteOpcodes))
            {
                ApplyOpcodes(remoteOpcodes, gameVersion, $"downloaded opcode file for {gameVersion}");
                return;
            }

            if (TryLoadBundledOpcodes(gameVersion, out var bundledOpcodes))
            {
                ApplyOpcodes(bundledOpcodes, gameVersion, $"bundled opcode file for {gameVersion}");
                return;
            }

            PluginLog.Warning($"No exact opcode match for {gameVersion}. Exploration remains disabled; other versions and historical CN values will not be applied automatically.");
        }
        catch (Exception ex)
        {
            PluginLog.Warning("Failed to resolve opcodes for current game version");
            ex.LogWarning();
        }
    }

    public static void Save(bool markCurrentVersion = true)
    {
        if (P.Enabled)
        {
            Notify.Error("请先停用探索会话，再修改 opcode。");
            return;
        }
        if (!PacketOpcodePolicy.IsValidList(C.OpcodesZoneDown)
            || (C.DisableZoneUpAutoDetect && !PacketOpcodePolicy.TrySelectHeartbeat(true, C.OpcodesZoneUp, 0, out _)))
        {
            P.AllowedOperation = false;
            Notify.Error("Opcode 无效：ZoneDown 必须在有效范围内；手动 ZoneUp 只能设置一个已核实的保活 opcode。");
            return;
        }
        C.GameVersion = markCurrentVersion ? CurrentVersion : "";
        P.AllowedOperation = true;
        EzConfig.Save();
        PluginLog.Information("New opcodes received. Plugin operational.");
    }

    public static bool TryParseOpcodeInput(string input, out uint opcode)
    {
        return OpcodeFile.TryParseValue(input, out opcode);
    }

    void ApplyOpcodes(OpcodeData data, string gameVersion, string source)
    {
        if (!PacketOpcodePolicy.IsValidList(data.ZoneDown))
        {
            throw new Exception("No ZoneDown opcodes were parsed");
        }

        PluginLog.Information($"Using {source}. ZoneDown: {Strings.OpcodeValues(data.ZoneDown)}");
        Svc.Framework.RunOnFrameworkThread(() =>
        {
            if (Disposed || P.Enabled || CSFramework.Instance()->GameVersionString != gameVersion)
                return;
            C.OpcodesZoneDown = data.ZoneDown;
            if (data.ZoneUp.Length > 0)
            {
                C.OpcodesZoneUp = data.ZoneUp;
            }
            Save();
        });
    }

    static bool TryLoadRemoteOpcodes(string gameVersion, out OpcodeData data)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            var result = client.GetStringAsync($"https://github.com/kawaii/Hyperborea/raw/main/opcodes/{gameVersion}.txt").Result;
            return OpcodeFile.TryParse(result, out data);
        }
        catch (Exception ex)
        {
            PluginLog.Warning($"Failed to download opcodes for {gameVersion}");
            ex.LogWarning();
            data = default;
            return false;
        }
    }

    static bool TryLoadBundledOpcodes(string gameVersion, out OpcodeData data)
    {
        var dir = Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName!, "opcodes");
        return OpcodeFile.TryLoadExact(dir, gameVersion, out data);
    }

    public void Dispose()
    {
        Disposed = true;
    }
}
