using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BarChip.Common.Models;

/// <summary>配置的轻量变更通知；共用模型不依赖界面框架。</summary>
public abstract class ObservableConfiguration : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(storage, value)) return false;
        storage = value;
        RaisePropertyChanged(name);
        return true;
    }

    protected void RaisePropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
