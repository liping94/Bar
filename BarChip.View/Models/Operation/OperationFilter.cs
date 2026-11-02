namespace BarChip.View.Models.Operation;

/// <summary>
/// 生产结果筛选项。
/// </summary>
/// <param name="Key">用于查找或绑定的键。</param>
/// <param name="Name">名称。</param>
public sealed record OperationFilter(string Key, string Name);
