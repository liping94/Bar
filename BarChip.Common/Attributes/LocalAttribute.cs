namespace BarChip.Common.Attributes;

/// <summary>
/// 是否参与参数序列化
/// </summary>
/// <param name="name">名称。</param>
[AttributeUsage(AttributeTargets.Property)]
public class LocalAttribute(string name) : Attribute
{
   /// <summary>
   /// 名称。
   /// </summary>
   public string? Name { get; set; } = name;
}   