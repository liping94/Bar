using System.IO;
using System.Text;
using Microsoft.Win32;

namespace BarChip.View.Services;

internal static class OperationExportService
{
   public static void Save(string csv)
   {
      var dialog = new SaveFileDialog { Filter = "CSV 文件|*.csv", FileName = $"测试记录-{DateTime.Now:yyyyMMdd-HHmmss}.csv" };
      if (dialog.ShowDialog() == true) File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
   }
}
