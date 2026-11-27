using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.ComponentModel;
using System.Runtime.CompilerServices;
namespace BarChip.Common.Models;

/// <summary>配置点的身份、名称和通知约定；新点自动获得独立身份。</summary>
public class PointConditionBase : IGradePoint, INotifyPropertyChanged
{
    private Guid _pointId = Guid.NewGuid();
    private string? _name;
    [Newtonsoft.Json.JsonRequired]
    public Guid PointId { get => _pointId; set => Set(ref _pointId, value); }
    [Display(Name = "名称", Order = -100)]
    public string? Name { get => _name; set => Set(ref _name, value); }
    /// <summary>CSV 和点选择器共用的条件说明；特殊条件可以在自身类型中覆盖。</summary>
    public virtual string Describe() => string.Join(" ", GetType().GetProperties()
        .Where(p => p.Name != nameof(Name) && p.GetIndexParameters().Length == 0 && p.IsDefined(typeof(DisplayAttribute)))
        .OrderBy(p => p.GetCustomAttribute<DisplayAttribute>()!.GetOrder() ?? 0)
        .Select(p => $"{p.GetCustomAttribute<DisplayAttribute>()!.GetName()}={Convert.ToString(p.GetValue(this), CultureInfo.InvariantCulture)}"));

    /// <summary>点的配置可以决定字段显示名称和单位。</summary>
    public virtual (string Name, string DisplayName, string Unit) DescribeCsvField(CsvTemplateConditionMember field) =>
        (field.Name, field.DisplayName, field.Unit);

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new(name));
    }
}
