using System.IO;
using System.Windows;
using FileOperation.Csv;
using Newtonsoft.Json;

namespace BarChip.View.Tests;
internal static partial class Program
{
    private static void TestCsvExportPreviewParity()
    {
        WithParameterFile(path =>
        {
            var cfg = path + "-csv-profile.json"; var output = path + "-csv-output.csv";
            try
            {
                var exporter = new CsvExport();
                var profile = new CsvProfile { Prefix = ["H", "N"], Items = [new() { ColumnName = "Bar", PropertyName = "Id" },
                    new() { ColumnName = "Voltage", PropertyName = "Value", Side = true }] };
                File.WriteAllText(cfg, JsonConvert.SerializeObject(profile));
                exporter.ExportAggregateAsync(output, cfg, new { Id = "BAR001" }, [new { Value = 1.2 }, new { Value = 3.4 }]).GetAwaiter().GetResult();
                Assert(File.ReadAllText(output) == "Bar,H_Voltage,N_Voltage\r\nBAR001,1.2,3.4\r\n", "原聚合接口内容变化。");
                Assert(string.Join(",", exporter.PreviewHeaders(profile, 2).Select(c => c.Header)) == File.ReadLines(output).First(), "原表头预览与导出不一致。");
                profile.Items.RemoveAt(1); File.WriteAllText(cfg, JsonConvert.SerializeObject(profile));
                exporter.ExportAsync(output, cfg, [new { Id = "A" }]).GetAwaiter().GetResult();
                exporter.ExportAsync(output, cfg, [new { Id = "B" }], new CsvWriteOptions { Append = true }).GetAwaiter().GetResult();
                Assert(File.ReadAllLines(output).SequenceEqual(new[] { "Bar", "A", "B" }), "原普通和追加接口变化。");
                Assert(File.ReadAllBytes(output).Take(3).SequenceEqual(new byte[] { 239, 187, 191 }), "旧接口 BOM 丢失。");
            }
            finally { File.Delete(cfg); File.Delete(output); }
        });
    }
    private static void CsvPreview(FrameworkElement view, string name)
    {
        var dir = Environment.GetEnvironmentVariable("BAR_CSV_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir); RenderOperation(view, Path.Combine(dir, name));
    }
}
