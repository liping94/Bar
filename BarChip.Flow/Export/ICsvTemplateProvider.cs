using FileOperation.Csv;

namespace BarChip.Flow.Export;

/// <summary>读取当前型号已保存的模板；实现位于应用层，Flow 不依赖 View。</summary>
public interface ICsvTemplateProvider
{
    Task<CsvDocumentTemplate?> LoadAsync(CancellationToken cancellationToken = default);
}
