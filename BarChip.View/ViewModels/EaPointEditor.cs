using System.Globalization;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;

namespace BarChip.View.ViewModels;

public enum EaPointCategory { All, Fixed, Curve, Calculation }

public sealed class EaPointType(EaPointKind kind, EaPointCategory category, string prefix, string labelKey) : LocalizedBindableBase
{
   public EaPointKind Kind { get; } = kind;
   public EaPointCategory Category { get; } = category;
   public string Prefix { get; } = prefix;
   [LocalizedProperty] public string Label => LangService.Instance.GetValue(labelKey);

   internal static IReadOnlyList<EaPointType> All { get; } =
   [
      new(EaPointKind.Po, EaPointCategory.Fixed, "EaPo", "EaPointPo"),
      new(EaPointKind.Ipd, EaPointCategory.Fixed, "EaIpd", "EaPointIpd"),
      new(EaPointKind.Cur, EaPointCategory.Fixed, "EaCur", "EaPointCur"),
      new(EaPointKind.Vm, EaPointCategory.Curve, "EaVm", "EaPointVm"),
      new(EaPointKind.Vx, EaPointCategory.Curve, "EaVx", "EaPointVx"),
      new(EaPointKind.Dem, EaPointCategory.Curve, "Dem", "EaPointDem"),
      new(EaPointKind.Er, EaPointCategory.Calculation, "EaEr", "EaPointEr"),
      new(EaPointKind.Pg, EaPointCategory.Calculation, "EaPg", "EaPointPg"),
      new(EaPointKind.Rs, EaPointCategory.Calculation, "EaRs", "EaPointRs"),
      new(EaPointKind.Dex, EaPointCategory.Calculation, "EaDex", "EaPointDex")
   ];

   internal static EaPointType For(EaPointKind kind) => All.First(type => type.Kind == kind);

   internal EaPointCondition Create() => new()
   {
      Kind = Kind,
      Voltage = Kind == EaPointKind.Ipd ? -1 : -2,
      Target = Kind == EaPointKind.Vx ? 6 : 0.65,
      StartVoltage = -4, EndVoltage = -0.5, DeltaVoltage = 0.2
   };
}

public sealed class EaPointGroup(EaPointCategory category, string titleKey) : LocalizedBindableBase
{
   public EaPointCategory Category { get; } = category;
   [LocalizedProperty] public string Title => LangService.Instance.GetValue(titleKey);
   public int Count { get; internal set => SetProperty(ref field, value); }
}

public sealed class EaPointRow(EaPointListViewModel owner, EaPointCondition point) : LocalizedBindableBase
{
   internal EaPointCondition Model { get; private set; } = point;
   internal EaPointCategory Category => EaPointType.For(Model.Kind).Category;
   public int Index => owner.IndexOf(this);
   public string? Name => Model.Name;
   public bool CanMoveUp { get; internal set => SetProperty(ref field, value); }
   public bool CanMoveDown { get; internal set => SetProperty(ref field, value); }

   [LocalizedProperty]
   public string ConditionText
   {
      get
      {
         var label = EaPointType.For(Model.Kind).Label;
         var statusKey = Model.CanEnable ? (Model.Enabled ? null : "EaPointDisabled") : "EaPointPending";
         return statusKey is null ? label : $"{label} · {LangService.Instance.GetValue(statusKey)}";
      }
   }

   public string SettingText
   {
      get
      {
         var point = Model;
         var reference = owner.PowerName(point.ReferenceId);
         return point.Kind switch
         {
            EaPointKind.Vm => $"{Number(point.Target)} mW",
            EaPointKind.Vx => $"{Number(point.Target)} dB · {reference}",
            EaPointKind.Er => $"{reference} / {owner.PowerName(point.OtherPointId)}",
            EaPointKind.Pg => $"{reference} − {owner.PowerName(point.OtherPointId)}",
            EaPointKind.Dem => $"{Number(point.StartVoltage)} → {Number(point.EndVoltage)} V · Δ {Number(point.DeltaVoltage)} V",
            _ => $"{Number(point.Voltage)} V"
         };
      }
   }

   internal void Update(EaPointCondition model)
   {
      Model = model;
      RaisePropertyChanged(nameof(Name));
      RaisePropertyChanged(nameof(ConditionText));
   }

   internal void RefreshOrderAndReferences()
   {
      RaisePropertyChanged(nameof(Index));
      RefreshSetting();
   }

   internal void RefreshSetting() => RaisePropertyChanged(nameof(SettingText));

   private static string Number(double value) => double.IsFinite(value) ? value.ToString("G") : "—";
}

public sealed class EaPointOption(object value, string label, bool localized = false) : LocalizedBindableBase
{
   public object Value { get; } = value;
   [LocalizedProperty] public string Label => localized ? LangService.Instance.GetValue(label) : label;
}

/// <summary>一种条件仅生成该类型支持的输入项。</summary>
public sealed class EaPointInput(string property, string labelKey, string unit = "") : LocalizedBindableBase
{
   private bool _updatingChoices;

   internal string Property { get; } = property;
   [LocalizedProperty] public string Label => string.IsNullOrEmpty(unit)
      ? LangService.Instance.GetValue(labelKey) : $"{LangService.Instance.GetValue(labelKey)} ({unit})";
   public string Text { get; set { if (SetProperty(ref field, value)) ValueChanged?.Invoke(); } } = "";
   public object? SelectedValue
   {
      get;
      set { if (SetProperty(ref field, value) && !_updatingChoices) ValueChanged?.Invoke(); }
   }
   public IReadOnlyList<EaPointOption>? Choices { get; private set => SetProperty(ref field, value); }
   public string? Error { get; internal set => SetProperty(ref field, value); }
   internal event Action? ValueChanged;
   internal Action<EaPointCondition> WriteValue { get; private set; } = _ => { };

   internal void UpdateChoices(IReadOnlyList<EaPointOption> choices)
   {
      var selected = SelectedValue;
      _updatingChoices = true;
      try
      {
         Choices = choices;
         SelectedValue = selected;
      }
      finally { _updatingChoices = false; }
   }

   internal static EaPointInput Number(string property, string label, string unit, double value, Action<EaPointCondition, double> assign)
   {
      var input = new EaPointInput(property, label, unit)
      {
         Text = double.IsFinite(value) ? value.ToString("R", CultureInfo.CurrentCulture) : ""
      };
      input.WriteValue = point =>
      {
         // 在工位草稿中留下无效值，统一保存时可拦截，避免写回编辑前的旧值。
         var valid = double.TryParse(input.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var number) && double.IsFinite(number);
         assign(point, valid ? number : double.NaN);
      };
      return input;
   }

   internal static EaPointInput Select<T>(string property, string label, IReadOnlyList<EaPointOption> options, T? value,
      Action<EaPointCondition, T?> assign) where T : struct
   {
      var input = new EaPointInput(property, label) { Choices = options, SelectedValue = value };
      input.WriteValue = point => assign(point, input.SelectedValue is T selected ? selected : null);
      return input;
   }
}

public sealed class EaPointEditor : LocalizedBindableBase
{
   private readonly EaPointListViewModel _list;
   private EaPointCondition _values;
   private string _name;

   internal EaPointEditor(EaPointListViewModel list, EaPointRow row)
   {
      _list = list;
      Row = row;
      _values = row.Model;
      _name = _values.Name ?? "";
      BuildInputs();
      Validate();
   }

   internal EaPointRow Row { get; }
   public int LastIndex => Math.Max(0, _list.Count - 1);
   public int Index
   {
      get => Row.Index;
      set { if (value >= 0 && value <= LastIndex) _list.Move(Row, value); }
   }

   public IReadOnlyList<EaPointType> Types => EaPointType.All;
   public EaPointType SelectedType
   {
      get => EaPointType.For(_values.Kind);
      set
      {
         if (value is null || value.Kind == _values.Kind || !CanChangeType) return;
         var previous = _values;
         _values = value.Create();
         _values.PointId = previous.PointId;
         _values.Enabled = previous.Enabled;
         if (previous.UsesVoltage && _values.UsesVoltage) _values.Voltage = previous.Voltage;
         if (previous.UsesTarget && _values.UsesTarget) _values.Crossing = previous.Crossing;
         BuildInputs();
         Commit();
         RaisePropertyChanged(nameof(SelectedType));
         RaisePropertyChanged(nameof(CanEnable));
         RaisePropertyChanged(nameof(Enabled));
         RaisePropertyChanged(nameof(CanChangeType));
         RaisePropertyChanged(nameof(PendingStatus));
      }
   }

   public bool CanEnable => _values.CanEnable;
   public bool CanChangeType => !_list.IsReferenced(_values.PointId);
   [LocalizedProperty] public string? PendingStatus => CanEnable ? null : LangService.Instance.GetValue("EaPointPending");
   public bool Enabled
   {
      get => _values.Enabled;
      set
      {
         if (!CanEnable || _values.Enabled == value) return;
         Commit(value);
         RaisePropertyChanged();
      }
   }
   public string Name
   {
      get => _name;
      set { if (SetProperty(ref _name, value)) Commit(); }
   }
   public string? NameError { get; private set => SetProperty(ref field, value); }
   public string? TypeError { get; private set => SetProperty(ref field, value); }
   public IReadOnlyList<EaPointInput> Inputs { get; private set => SetProperty(ref field, value); } = [];

   internal void RefreshIndex()
   {
      RaisePropertyChanged(nameof(LastIndex));
      RaisePropertyChanged(nameof(Index));
   }

   private IEnumerable<EaPointInput> PowerInputs => Inputs.Where(input =>
      input.Property is nameof(EaPointCondition.ReferenceId) or nameof(EaPointCondition.OtherPointId));

   internal void RefreshAfterRemoval(bool powerRemoved)
   {
      if (powerRemoved && _values.UsesReference)
      {
         var options = _list.PowerOptions(_values.PointId);
         foreach (var input in PowerInputs) input.UpdateChoices(options);
      }
      RaisePropertyChanged(nameof(CanChangeType));
      Validate();
   }

   private void OnInputChanged() => Commit();

   private void Commit(bool? enabled = null)
   {
      var point = _values.Copy(_values.PointId);
      point.Name = Name.Trim();
      point.Enabled = enabled ?? Enabled;
      foreach (var input in Inputs) input.WriteValue(point);
      _values = point;
      _list.UpdatePoint(this, point);
      Validate();
   }

   private void Validate()
   {
      var issue = _list.GetPointIssue(_values);
      var message = issue is { } error ? LangService.Instance.GetValue(error.MessageKey) : null;
      NameError = issue?.Field == nameof(EaPointCondition.Name) ? message : null;
      TypeError = issue?.Field == nameof(EaPointCondition.Kind) ? message : null;
      foreach (var input in Inputs)
      {
         var messageKey = issue?.Field == input.Property ? issue?.MessageKey : null;
         if (messageKey == "EaPointSelectPower" && input.Choices is { Count: 0 })
            messageKey = "EaPointAddPower";
         input.Error = messageKey is null ? null : LangService.Instance.GetValue(messageKey);
      }
   }

   private void BuildInputs()
   {
      var point = _values;
      var inputs = new List<EaPointInput>();
      if (point.UsesVoltage)
         inputs.Add(EaPointInput.Number(nameof(point.Voltage), "EaPointVoltage", "V", point.Voltage, (p, value) => p.Voltage = value));
      if (point.UsesReference)
      {
         var powers = _list.PowerOptions(point.PointId);
         var label = point.Kind switch { EaPointKind.Er => "EaPointHigh", EaPointKind.Pg => "EaPointSignal", _ => "EaPointReference" };
         inputs.Add(EaPointInput.Select(nameof(point.ReferenceId), label, powers, point.ReferenceId, (p, value) => p.ReferenceId = value));
         if (point.UsesPair)
            inputs.Add(EaPointInput.Select(nameof(point.OtherPointId), point.Kind == EaPointKind.Er ? "EaPointLow" : "EaPointDark",
               powers, point.OtherPointId, (p, value) => p.OtherPointId = value));
      }
      if (point.UsesTarget)
      {
         var isPower = point.Kind == EaPointKind.Vm;
         inputs.Add(EaPointInput.Number(nameof(point.Target), isPower ? "EaPointTargetPower" : "EaPointTargetAttenuation",
            isPower ? "mW" : "dB", point.Target, (p, value) => p.Target = value));
         inputs.Add(EaPointInput.Select<EaCrossing>(nameof(point.Crossing), "EaPointCrossing",
            [new(EaCrossing.Unique, "EaPointCrossingUnique", true), new(EaCrossing.First, "EaPointCrossingFirst", true),
             new(EaCrossing.Last, "EaPointCrossingLast", true)], point.Crossing,
            (p, value) => p.Crossing = value ?? EaCrossing.Unique));
      }
      if (point.Kind == EaPointKind.Dem)
      {
         inputs.Add(EaPointInput.Number(nameof(point.StartVoltage), "EaPointSearchMin", "V", point.StartVoltage, (p, value) => p.StartVoltage = value));
         inputs.Add(EaPointInput.Number(nameof(point.EndVoltage), "EaPointSearchMax", "V", point.EndVoltage, (p, value) => p.EndVoltage = value));
         inputs.Add(EaPointInput.Number(nameof(point.DeltaVoltage), "EaPointDelta", "V", point.DeltaVoltage, (p, value) => p.DeltaVoltage = value));
      }
      foreach (var input in Inputs) input.ValueChanged -= OnInputChanged;
      foreach (var input in inputs) input.ValueChanged += OnInputChanged;
      Inputs = inputs;
   }
}
