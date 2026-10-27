namespace BarChip.Data.Abstractions;

/// <summary>
/// 供业务按数据库类型和名称选择固定连接的数据服务工厂。
/// </summary>
public interface IDatabaseServiceFactory
{
    /// <summary>
    /// 按数据库类型和可选名称取得共享服务，其生命周期由工厂管理。
    /// </summary>
    /// <param name="provider">数据库类型。</param>
    /// <param name="connectionName">连接名称。</param>
    /// <returns>固定到所选数据库连接的数据服务。</returns>
    IDataService Create(DatabaseProvider provider, string? connectionName = null);

    /// <summary>
    /// 显式选择配置中的默认数据库连接。
    /// </summary>
    /// <returns>固定到所选数据库连接的数据服务。</returns>
    IDataService CreateDefault();
}
