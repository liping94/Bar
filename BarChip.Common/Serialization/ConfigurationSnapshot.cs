using Newtonsoft.Json;

namespace BarChip.Common.Serialization;

/// <summary>
/// 按配置的 JSON 契约复制对象，隔离编辑草稿、型号副本和运行快照。
/// </summary>
public static class ConfigurationSnapshot
{
    /// <summary>
    /// 保留派生配置类型，创建不共享可变参数的副本。
    /// </summary>
    /// <param name="source">当前内存中的配置；不能传入外部 JSON 文本。</param>
    /// <returns>使用相同配置契约创建的独立副本。</returns>
    public static T Capture<T>(T source) where T : class
    {
        ArgumentNullException.ThrowIfNull(source);
        var settings = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto };
        // 工位可能通过接口或基类传入；根对象也按实际类型还原，不能只保留泛型声明类型。
        return (T)(JsonConvert.DeserializeObject(JsonConvert.SerializeObject(source, settings), source.GetType(), settings)
            ?? throw new InvalidOperationException("配置快照不能为空。"));
    }
}
