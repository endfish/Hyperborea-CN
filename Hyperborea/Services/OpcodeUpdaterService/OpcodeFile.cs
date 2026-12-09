using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Hyperborea.Data;

namespace Hyperborea.Services.OpcodeUpdaterService;

public readonly record struct OpcodeData(uint[] ZoneDown, uint[] ZoneUp);

public static class OpcodeFile
{
    public static bool TryParseValue(string input, out uint opcode)
    {
        input = input.Trim();
        if (input.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return uint.TryParse(input[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out opcode);
        return uint.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out opcode)
            || uint.TryParse(input, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out opcode);
    }

    public static bool TryParse(string content, out OpcodeData data)
    {
        uint[] down = [], up = [];
        var seenDown = false;
        var seenUp = false;
        foreach (var line in content.ReplaceLineEndings().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("ZoneDown=", StringComparison.OrdinalIgnoreCase))
            {
                if (seenDown || !TryParseList(line[9..], out down)) { data = default; return false; }
                seenDown = true;
            }
            else if (line.StartsWith("ZoneUp=", StringComparison.OrdinalIgnoreCase))
            {
                if (seenUp || !TryParseList(line[7..], out up)) { data = default; return false; }
                seenUp = true;
            }
        }
        data = new(down, up);
        return seenDown && PacketOpcodePolicy.IsValidList(down);
    }

    public static bool TryLoadExact(string directory, string gameVersion, out OpcodeData data)
    {
        data = default;
        if (string.IsNullOrWhiteSpace(gameVersion) || Path.GetFileName(gameVersion) != gameVersion
            || gameVersion.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;
        var path = Path.Combine(directory, gameVersion + ".txt");
        return File.Exists(path) && TryParse(File.ReadAllText(path), out data);
    }

    private static bool TryParseList(string value, out uint[] values)
    {
        List<uint> parsed = [];
        foreach (var token in value.Split(',', StringSplitOptions.TrimEntries))
        {
            if (!TryParseValue(token, out var opcode) || opcode is 0 or >= ushort.MaxValue)
            {
                values = [];
                return false;
            }
            parsed.Add(opcode);
        }
        values = [.. parsed];
        return values.Length > 0;
    }
}
