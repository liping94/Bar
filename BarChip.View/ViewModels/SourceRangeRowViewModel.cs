using Instrument.Models;
using Instrument.Units;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed class SourceRangeRowViewModel : BindableBase
{
    private readonly SourceMeterRangesViewModel _owner;
    /// <summary>
    /// 当前条目。
    /// </summary>
    internal ConfiguredSourceRange Entry { get; private set; }
    /// <summary>
    /// 初始化 SourceRangeRowViewModel 实例。
    /// </summary>
    /// <param name="entry">当前条目。</param>
    /// <param name="owner">所属对象。</param>
    public SourceRangeRowViewModel(ConfiguredSourceRange entry, SourceMeterRangesViewModel owner) => (Entry, _owner) = (entry, owner);
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public string Id => Entry.Id;
    /// <summary>
    /// 档位或数值范围文本。
    /// </summary>
    public string RangeText => UnitCatalog.Format(Entry.Value, Entry.UnitCode);
    /// <summary>
    /// 是否启用。
    /// </summary>
    public bool Enabled { get => Entry.Enabled; set { if (value != Enabled) Update(Entry with { Enabled = value, IsDefault = value && Entry.IsDefault }); } }
    /// <summary>
    /// 是否为默认项。
    /// </summary>
    public bool IsDefault { get => Entry.IsDefault; set { if (value && Enabled && !IsDefault) _owner.MakeDefault(this); } }
    /// <summary>
    /// 用户自定义别名。
    /// </summary>
    public string Alias { get => Entry.Alias; set { if (value != Alias) Update(Entry with { Alias = value }); } }
    /// <summary>
    /// 更新当前对象的显示或运行状态。
    /// </summary>
    /// <param name="entry">当前条目。</param>
    internal void Update(ConfiguredSourceRange entry) { if (!_owner.CanEdit) return; Entry = entry; _owner.Commit(); RaisePropertyChanged(""); }
}
