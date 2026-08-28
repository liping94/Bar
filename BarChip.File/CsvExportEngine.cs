using System.Globalization;
using System.IO;
using System.Text;
using CsvHelper;

namespace FileModule;

public class CsvExportEngine
{
   public static void ExportToCsv<T>(IEnumerable<T> data, IEnumerable<ColumnConfig> configs, string path)
   {
      //指定Encoding.UTF8并带上BOM头，这样Excel打开中文也不会乱码
      using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
      using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
      var map = new DynamicClassMap<T>(configs);
      csv.Context.RegisterClassMap(map);
      csv.WriteRecords(data);
   }
}