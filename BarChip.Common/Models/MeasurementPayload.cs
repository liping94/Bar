using System.Collections;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace BarChip.Common.Models;

/// <summary>全部可扩展结果集合存入固定 JSON 列；键使用集合与指标的稳定 ID。</summary>
public static class MeasurementPayload
{
    // '$' 不在集合 ID 的合法字符中，保留此键保存测试时的判定明细。
    private const string QualificationKey = "$qualification";

    private sealed class Contract : DefaultContractResolver
    {
        protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization serialization)
        {
            var property = base.CreateProperty(member, serialization);
            if (member.GetCustomAttribute<DataFieldAttribute>() is { } field) property.PropertyName = field.Id;
            else if (member.Name == nameof(ResultPointBase.PointId)) property.PropertyName = "pointId";
            return property;
        }
    }
    private static JsonSerializer Serializer() => JsonSerializer.Create(new()
    {
        ContractResolver = new Contract(), TypeNameHandling = TypeNameHandling.None,
        MissingMemberHandling = MissingMemberHandling.Error, ObjectCreationHandling = ObjectCreationHandling.Replace
    });

    public static Dictionary<string, JArray> Capture(ResultItem result)
    {
        var serializer = Serializer();
        var payload = ResultMetadata.Collections(typeof(ResultItem)).ToDictionary(c => c.Id,
            c => c.Read(result) is { } value ? JArray.FromObject(value, serializer) : new JArray());
        if (result.Qualification is { } qualification)
            payload.Add(QualificationKey, JArray.FromObject(qualification.Items, serializer));
        return payload;
    }

    public static void Restore(ResultItem result, Dictionary<string, JArray> payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var collections = ResultMetadata.Collections(typeof(ResultItem));
        if (payload.Keys.Any(id => id != QualificationKey && collections.All(c => c.Id != id)))
            throw new InvalidDataException("测量载荷包含未声明的集合。");
        // 所有集合先解析验证，成功后一次性替换，避免读取失败留下部分结果。
        var values = collections.Select(c =>
        {
            var list = (IList)(payload.GetValueOrDefault(c.Id) ?? new JArray()).ToObject(c.Access[^1].PropertyType, Serializer())!;
            var ids = new HashSet<Guid>();
            foreach (var item in list)
                if (item is not ResultPointBase point || point.PointId == Guid.Empty || !ids.Add(point.PointId))
                    throw new InvalidDataException($"集合 {c.Id} 包含空点或重复身份。");
            return (Collection: c, Value: list);
        }).ToArray();
        var qualification = payload.GetValueOrDefault(QualificationKey) is { } rules
            ? new QualificationEvaluationResult(rules.ToObject<QualificationMatchResult[]>(Serializer())!) : null;
        foreach (var entry in values) entry.Collection.Write(result, entry.Value);
        result.Qualification = qualification;
    }
}
