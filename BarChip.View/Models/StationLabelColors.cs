namespace BarChip.View.Models;

/// <summary>工位标识共用的调色板；只用于名称标签，不改变曲线或运行状态颜色。</summary>
public static class StationLabelColors
{
   public static IReadOnlyList<string> Palette { get; } = Array.AsReadOnly(new[]
   {
      "#60A5FA", "#F59E0B", "#34B88A", "#B18AE8",
      "#E879A9", "#28B4C4", "#C5AD51", "#E58A62"
   });

   /// <summary>未指定颜色时按工位序号提供默认色；保存后颜色随工位信息固定。</summary>
   public static string ForIndex(int index) => Palette[Math.Max(0, index) % Palette.Count];

   /// <summary>新增工位优先使用当前型号中尚未使用的颜色。</summary>
   public static string Next(IEnumerable<string> colors)
   {
      var used = colors.ToArray();
      return Palette.FirstOrDefault(color => !used.Contains(color, StringComparer.OrdinalIgnoreCase)) ?? ForIndex(used.Length);
   }
}
