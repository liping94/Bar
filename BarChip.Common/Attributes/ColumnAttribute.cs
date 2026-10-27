namespace BarChip.Common.Attributes;

[AttributeUsage(AttributeTargets.Property)]
public class ColumnAttribute : Attribute
{
    /// <summary>
    /// 初始化 ColumnAttribute 实例。
    /// </summary>
    /// <param name="name">名称。</param>
    public ColumnAttribute(string name) => Name = name;
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; }
   
}