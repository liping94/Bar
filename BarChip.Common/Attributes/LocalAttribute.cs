namespace BarChip.Common.Attributes;

/// <summary>
/// 是否参与参数序列化
/// </summary>
/// <param name="name">用于属性匹配，相同的name才进行属性拷贝</param>
[AttributeUsage(AttributeTargets.Property)]
public class LocalAttribute(string name) : Attribute
{
   public string? Name { get; set; } = name;
}   