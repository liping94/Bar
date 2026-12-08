using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.Share.Localization;
using Instrument.Implements;
using System.ComponentModel;

namespace BarChip.View.ViewModels;

public sealed class StationSourceAssignmentViewModel(StationSourceRole role, StationSourceAssignment? assignment)
    : LocalizedBindableBase, IDataErrorInfo
{
    private Guid? _bindingId = assignment?.BindingId;
    private int? _channel = assignment?.Channel;
    private StationSourceChoice? _source;
    private bool _refreshing;

    internal StationSourceAssignment? Assignment => _bindingId is { } id ? new(role, id, _channel) : null;
    internal bool NeedsChannel => _bindingId.HasValue && SelectedChannel?.Number is null;

    [LocalizedProperty]
    public string Title => LangService.Instance.GetValue("UiStationSource" + role);

    public IReadOnlyList<StationSourceChoice> Sources { get; private set; } = [];
    public IReadOnlyList<StationSourceChannel> Channels { get; private set; } = [];
    public bool CanSelectSource => Sources.Count > 1;
    public bool CanSelectChannel => Channels.Count > 1;

    string IDataErrorInfo.Error => "";
    string IDataErrorInfo.this[string propertyName] => propertyName == nameof(SelectedChannel) && NeedsChannel
        ? LangService.Instance.Format("UiStationSourceSelectChannelFor", Title) : "";

    public StationSourceChoice? SelectedSource
    {
        get => _source;
        set
        {
            if (_refreshing || value is null || value.BindingId == _bindingId || !Sources.Contains(value)) return;
            _bindingId = value.BindingId;
            _channel = null;
            RefreshSources(Sources);
            RaisePropertyChanged(nameof(Assignment));
        }
    }

    public StationSourceChannel? SelectedChannel
    {
        get => Channels.FirstOrDefault(option => option.Number == _channel);
        set
        {
            if (_refreshing || value is null || value.Number == _channel || !Channels.Contains(value)) return;
            _channel = value.Number;
            RaisePropertyChanged(nameof(SelectedChannel));
            RaisePropertyChanged(nameof(Assignment));
        }
    }

    internal void RefreshSources(IReadOnlyList<StationSourceChoice> sources)
    {
        _refreshing = true;
        try
        {
            var next = sources.FirstOrDefault(option => option.BindingId == _bindingId);
            if (next is null)
            {
                // 从工位摘除源表时，清空所有引用这条绑定的用途。
                _bindingId = null;
                _channel = null;
                next = sources[0];
            }
            else if (_source?.BindingId == next.BindingId && (_source?.DeviceId != next.DeviceId ||
                     (_source?.Model is { } oldModel && next.Model is { } newModel && oldModel.Id != newModel.Id)))
            {
                _channel = null;
            }

            var sourceChanged = !ReferenceEquals(_source, next);
            var count = next.Model?.PhysicalChannelCount ?? 0;
            var useLetters = next.Model?.DriverType == typeof(Keithley2602B);
            var channelsChanged = Channels.Count != count + 1 ||
                (count > 1 && (_source?.Model?.DriverType == typeof(Keithley2602B)) != useLetters);
            _source = next;
            if (!ReferenceEquals(Sources, sources))
            {
                Sources = sources;
                RaisePropertyChanged(nameof(Sources));
            }
            if (sourceChanged) RaisePropertyChanged(nameof(SelectedSource));
            RaisePropertyChanged(nameof(CanSelectSource));
            if (channelsChanged)
            {
                Channels = [new(null), .. Enumerable.Range(1, count).Select(number =>
                    new StationSourceChannel(number, useLetters, count == 1))];
                RaisePropertyChanged(nameof(Channels));
                RaisePropertyChanged(nameof(CanSelectChannel));
            }
            if (sourceChanged || channelsChanged) RaisePropertyChanged(nameof(SelectedChannel));
        }
        finally { _refreshing = false; }
    }
}

public sealed class StationSourceChoice(Guid? bindingId, Guid? deviceId, string? alias, HardwareModelDescriptor? model)
    : LocalizedBindableBase
{
    public Guid? BindingId { get; } = bindingId;
    internal Guid? DeviceId { get; } = deviceId;
    internal string? Alias { get; } = alias;
    internal HardwareModelDescriptor? Model { get; } = model;

    [LocalizedProperty]
    public string DisplayText => Alias ?? LangService.Instance.GetValue("UiNotSelected");
}

public sealed class StationSourceChannel(int? number, bool useLetters = false, bool single = false) : LocalizedBindableBase
{
    public int? Number { get; } = number;

    [LocalizedProperty]
    public string DisplayText => Number switch
    {
        null => LangService.Instance.GetValue("UiNotSelected"),
        _ when single => LangService.Instance.GetValue("UiStationSourceDefaultChannel"),
        _ when useLetters => ((char)('A' + Number.Value - 1)).ToString(),
        _ => LangService.Instance.Format("UiStationSourceChannelNumber", Number.Value)
    };
}
