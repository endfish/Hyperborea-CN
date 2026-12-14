using ECommons.ExcelServices;
using ECommons.ImGuiMethods.TerritorySelection;
using Hyperborea.Data;
using Lumina.Excel.Sheets;

namespace Hyperborea.Gui;

internal static class TerritoryBrowser
{
    public static TerritorySelector Open(uint selected, Action<TerritorySelector, uint> onSelected) =>
        new(selected, onSelected, "选择区域（请核对用途与 ID）")
        {
            HiddenTerritories = TerritoryType.Values.Where(x => x.Bg.ToString().IsNullOrEmpty()).Select(x => x.RowId).ToArray(),
            Mode = TerritorySelector.DisplayMode.PlaceNameAndDuty,
            ExtraColumns = [TerritorySelector.Column.ID],
            ActionDrawPlaceName = DrawName,
        };

    public static void DrawName(TerritoryType row, Vector4? color, string name)
    {
        var label = GetLabel(row, name);
        var warning = TerritoryCompatibility.GetWarning(row.RowId);
        if (warning != null)
        {
            ImGuiEx.Text(EColor.RedBright, label);
            ImGuiEx.Tooltip($"{warning.Description}\n来源：{warning.SourceUrl}\n加载前需要再次确认，选择条目本身不会加载地图。");
        }
        else
        {
            ImGuiEx.Text(color, label);
            ImGuiEx.Tooltip("用途标签只用于区分同名区域，不代表已经验证兼容或安全。");
        }
    }

    public static string GetLabel(TerritoryType row, string name) =>
        TerritoryCompatibility.FormatLabel(name, row.RowId, row.TerritoryIntendedUse.RowId,
            row.QuestBattle.RowId != 0, row.ContentFinderCondition.RowId != 0);
}
