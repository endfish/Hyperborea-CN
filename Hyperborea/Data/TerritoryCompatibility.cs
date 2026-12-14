using System.Collections.Generic;

namespace Hyperborea.Data;

public sealed record TerritoryCrashWarning(string Description, string SourceUrl, bool ReproducedLocally, uint? AlternativeTerritory = null);

public static class TerritoryCompatibility
{
    // These are specific reports, not a blanket ban on quest areas. Historical
    // reports are deliberately distinguished from crashes reproduced locally.
    private static readonly IReadOnlyDictionary<uint, TerritoryCrashWarning> Warnings = new Dictionary<uint, TerritoryCrashWarning>
    {
        [863] = new("任务版游末邦在初始化单人任务副本时发生过原生崩溃，本机已复现。普通游末邦为 820，使用同套地图素材，但不代表它已通过实测。",
            "https://github.com/kawaii/Hyperborea/issues/7", true, 820),
        [659] = new("任务版神拳痕有上游历史加载崩溃报告，本机尚未复现验证。",
            "https://github.com/kawaii/Hyperborea/issues/9", false),
        [456] = new("此任务场景有上游历史加载崩溃报告，本机尚未复现验证。",
            "https://github.com/kawaii/Hyperborea/issues/13", false),
        [459] = new("此任务场景有上游历史加载崩溃报告，本机尚未复现验证。",
            "https://github.com/kawaii/Hyperborea/issues/13", false),
    };

    public static TerritoryCrashWarning GetWarning(uint territory) => Warnings.TryGetValue(territory, out var warning) ? warning : null;

    public static string GetCategoryLabel(uint intendedUse, bool hasQuestBattle, bool hasContent)
    {
        if (hasQuestBattle || intendedUse is 9 or 29) return "任务场景·单人战斗";
        return intendedUse switch
        {
            7 or 12 or 15 or 54 => "任务／剧情场景",
            6 => "剧情开场场景",
            0 => "普通区域·城市",
            1 => "普通区域·野外",
            2 => "旅馆",
            13 or 14 => "住宅区域",
            18 or 28 or 37 or 39 => "战场／PvP",
            3 or 4 or 8 or 10 or 16 or 17 or 31 or 33 or 34 or 52 or 53 or 57 or 58 => "副本区域",
            _ => hasContent ? "副本／特殊场景" : "特殊区域",
        };
    }

    public static string FormatLabel(string name, uint territory, uint intendedUse, bool hasQuestBattle, bool hasContent)
    {
        var warning = GetWarning(territory);
        var prefix = warning == null ? "" : warning.ReproducedLocally ? "[已复现崩溃] " : "[历史崩溃报告] ";
        return $"{prefix}{name} · {GetCategoryLabel(intendedUse, hasQuestBattle, hasContent)}（ID {territory}）";
    }

    public static bool CanProceedAfterWarning(uint territory, bool acknowledged) => GetWarning(territory) == null || acknowledged;
}
