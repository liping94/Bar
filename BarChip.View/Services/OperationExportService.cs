using System.IO;
using System.Text;
using Microsoft.Win32;

namespace BarChip.View.Services;

internal static class OperationExportService
{
   /// <summary>
   /// 让用户选择目标文件并保存生产结果列表的 CSV 文本。
   /// </summary>
   /// <param name="csv">CSV 文本内容。</param>
   public static void Save(string csv)
   {
      var dialog = new SaveFileDialog { Filter = "CSV 文件|*.csv", FileName = $"测试记录-{DateTime.Now:yyyyMMdd-HHmmss}.csv" };
      if (dialog.ShowDialog() == true) File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
   }
}
