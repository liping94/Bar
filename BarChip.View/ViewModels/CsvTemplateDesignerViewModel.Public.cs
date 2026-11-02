using BarChip.View.Services.Csv;
using System.Collections.ObjectModel;
using BarChip.Common.Models.Csv;
using BarChip.View.Models;
using BarChip.View.ViewModels.Csv;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel
{
    private readonly Dictionary<string, CsvPublicFieldRowViewModel> _publicRows = new(StringComparer.Ordinal);
    public ObservableCollection<CsvPublicFieldGroupViewModel> PublicGroups { get; } = [];
    public ObservableCollection<CsvCatalogFieldViewModel> CatalogFields { get; } = [];
    public IReadOnlyList<CsvEditorOptionViewModel> CatalogGroups { get; } =
    [new("file", "CsvFieldsFile"), new("chip", "CsvFieldsChip"), new("system", "CsvFieldsSystem")];

    public string CatalogGroup
    {
        get; set
        {
            if (!SetProperty(ref field, value)) return;
            RefreshFieldCatalog();
            PublicAtTop = value != "chip";
            PublicInRows = value == "chip";
            PublicError = "";
            RaisePropertyChanged(nameof(CanPlaceAtTop));
        }
    } = "file";

    public string PublicName { get; set => SetProperty(ref field, value); } = "";
    public string PublicText { get; set => SetProperty(ref field, value); } = "";
    public bool PublicAtTop { get; set => SetProperty(ref field, value); } = true;
    public bool PublicInRows { get; set => SetProperty(ref field, value); }
    public bool IsLiteralSource { get; private set => SetProperty(ref field, value); }
    public bool IsObjectSource => !IsLiteralSource;
    public bool CanPlaceAtTop => IsCatalogOpen ? CatalogGroup != "chip" : _publicId is null || CsvPublicFieldCatalog.Find(_publicId)?.PerChip != true;
    public bool CanRemovePublic => _publicId is not null;
    public string PublicError { get; private set => SetProperty(ref field, value); } = "";
    public string PublicSample { get; private set => SetProperty(ref field, value); } = "";
    [Language.LocalizedProperty] public string PublicDialogTitle => Language.LangService.Instance.GetValue(IsLiteralSource && _publicId is null ? "CsvAddLiteral" : "CsvFieldSettings");
    [Language.LocalizedProperty] public string PublicSubmitText => Language.LangService.Instance.GetValue(_publicId is null ? "UiAdd" : "CsvApply");

    private (string Label, string Source, bool Chip) PublicInfo(string id)
    {
        var custom = _definition.PublicFields.FirstOrDefault(field => field.Id == id);
        var field = CsvPublicFieldCatalog.Find(id);
        return (custom?.Label ?? field?.Label ?? id,
            custom?.IsLiteral == true ? Language.LangService.Instance.GetValue("CsvTemplateLiteral") : field?.SourceLabel ?? "",
            field?.PerChip == true);
    }

    /// <summary>只更新行的显示和选中状态，避免语言切换或撤销触发新的模板修改。</summary>
    private void RefreshPublicFields()
    {
        var ids = CsvPublicFieldCatalog.Fields.Where(field => field.Basic).Select(field => field.Id)
            .Concat(_definition.PublicFields.Select(field => field.Id))
            .Concat(_definition.FileFields).Concat(_definition.Common).Distinct().ToArray();
        var groups = new List<CsvPublicFieldGroupViewModel>();
        foreach (var group in new[] { "file", "chip", "system", "literal" })
        {
            var rows = new List<CsvPublicFieldRowViewModel>();
            foreach (var id in ids.Where(id => (CsvPublicFieldCatalog.Find(id)?.Group ?? "literal") == group))
            {
                if (!_publicRows.TryGetValue(id, out var row))
                    _publicRows[id] = row = new(id, (key, top, data) => Change(definition =>
                    { Select(definition.FileFields, key, top); Select(definition.Common, key, data); }));
                var info = PublicInfo(id);
                row.Update(info.Label, _definition.FileFields.Contains(id), _definition.Common.Contains(id), !info.Chip);
                rows.Add(row);
            }
            if (rows.Count > 0) groups.Add(new(Language.LangService.Instance.GetValue(group switch
            { "chip" => "CsvFieldsChip", "system" => "CsvFieldsSystem", "literal" => "CsvTemplateLiteral", _ => "CsvFieldsFile" }), rows));
        }
        Reconcile(PublicGroups, groups);
    }

    private void RefreshFieldCatalog()
    {
        CatalogFields.Clear();
        var file = CsvTemplateCatalog.SampleFile();
        var chip = new CsvChipInfo { ChipNumber = 1, SlotNumber = 1 };
        foreach (var field in CsvPublicFieldCatalog.Fields.Where(field => field.Group == CatalogGroup))
        {
            var added = field.Basic || _definition.PublicFields.Any(item => item.Id == field.Id)
                || _definition.Common.Contains(field.Id) || _definition.FileFields.Contains(field.Id);
            CatalogFields.Add(new(field, field.Preview(field.PerChip ? chip : file), added, () => ApplyCatalogFieldsCommand.NotifyCanExecuteChanged()));
        }
        ApplyCatalogFieldsCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void AddPublicField()
    {
        if (!CanEdit) return;
        CatalogGroup = "file"; PublicAtTop = true; PublicInRows = false; PublicError = "";
        Overlay = "catalog"; RefreshFieldCatalog(); RaisePropertyChanged(nameof(CanPlaceAtTop));
    }

    private bool CanApplyCatalogFields() => CanEdit && CatalogFields.Any(field => field.CanAdd && field.Selected);

    [RelayCommand(CanExecute = nameof(CanApplyCatalogFields))]
    private void ApplyCatalogFields()
    {
        if (!(PublicAtTop || PublicInRows)) { PublicError = Language.LangService.Instance.GetValue("CsvChoosePlacement"); return; }
        var definition = Definition;
        foreach (var choice in CatalogFields.Where(field => field.CanAdd && field.Selected))
        {
            // 字段身份直接使用目录身份；名称和来源不由用户重复建立。
            definition.PublicFields.Add(new() { Id = choice.Id, Label = choice.Label });
            Select(definition.FileFields, choice.Id, PublicAtTop && CsvPublicFieldCatalog.Find(choice.Id)?.PerChip != true);
            Select(definition.Common, choice.Id, PublicInRows);
        }
        try { UpdateDefinition(definition.Json()); CloseOverlay(); }
        catch (Exception ex) { PublicError = ex.Message; }
    }

    [RelayCommand] private void AddFixedContent() => OpenPublic(null);
    [RelayCommand] private void EditPublicField(string id) => OpenPublic(id);

    private void OpenPublic(string? id)
    {
        _publicId = id;
        var existing = _definition.PublicFields.FirstOrDefault(field => field.Id == id);
        var field = id is null ? null : CsvPublicFieldCatalog.Find(id);
        IsLiteralSource = id is null || existing?.IsLiteral == true;
        PublicName = existing?.Label ?? field?.Label ?? "";
        PublicText = existing?.Text ?? "";
        PublicAtTop = id is null || _definition.FileFields.Contains(id);
        PublicInRows = id is not null && _definition.Common.Contains(id);
        if (field?.PerChip == true) PublicAtTop = false;
        PublicSample = field?.Preview(field.PerChip ? new CsvChipInfo { ChipNumber = 1, SlotNumber = 1 } : CsvTemplateCatalog.SampleFile()) ?? "";
        PublicError = ""; Overlay = "public";
        foreach (var name in new[] { nameof(PublicDialogTitle), nameof(PublicSubmitText), nameof(CanPlaceAtTop), nameof(CanRemovePublic), nameof(IsObjectSource) }) RaisePropertyChanged(name);
    }

    [RelayCommand]
    private void ApplyPublicField()
    {
        if (!CanEdit) return;
        if (string.IsNullOrWhiteSpace(PublicName)) { PublicError = Language.LangService.Instance.GetValue("CsvEnterOutputName"); return; }
        if (PublicAtTop && !CanPlaceAtTop) { PublicError = Language.LangService.Instance.GetValue("UiChipInformationCanOnlyAppearInDataRows"); return; }
        if (_publicId is null && !(PublicAtTop || PublicInRows)) { PublicError = Language.LangService.Instance.GetValue("CsvChoosePlacement"); return; }
        try
        {
            var definition = Definition;
            var id = _publicId ?? "custom-" + Guid.NewGuid();
            var value = new CsvPublicDefinition { Id = id, Label = PublicName.Trim(), IsLiteral = IsLiteralSource, Text = IsLiteralSource ? PublicText : "" };
            var index = definition.PublicFields.FindIndex(field => field.Id == id);
            if (index < 0) definition.PublicFields.Add(value); else definition.PublicFields[index] = value;
            Select(definition.FileFields, id, PublicAtTop); Select(definition.Common, id, PublicInRows);
            if (definition.Overrides.TryGetValue("common|" + id, out var edit)) edit.Header = value.Label;
            UpdateDefinition(definition.Json()); CloseOverlay();
        }
        catch (Exception ex) { PublicError = ex.Message; }
    }

    [RelayCommand]
    private void RemoveEditedPublicField()
    {
        if (_publicId is null) return;
        DeletePublicField(_publicId); CloseOverlay();
    }

    private void DeletePublicField(string id) => Change(definition =>
    {
        definition.PublicFields.RemoveAll(field => field.Id == id);
        definition.Common.Remove(id); definition.FileFields.Remove(id);
        definition.Overrides.Remove("common|" + id); definition.ColumnOrder.Remove("common|" + id);
    });

    /// <summary>按拖放的前后半区插入说明行，避免向后拖动出现偏移。</summary>
    internal void DropHeader(string id, string targetId, bool after = false) => Change(definition =>
    {
        if (id == targetId || !definition.FileFields.Contains(targetId) || !definition.FileFields.Remove(id)) return;
        definition.FileFields.Insert(definition.FileFields.IndexOf(targetId) + (after ? 1 : 0), id);
    });

    internal void DropColumn(string key, string targetKey, bool after = false)
        => Change(definition => definition.MoveColumnRelative(key, targetKey, after));

    internal void DropStation(string id, string targetId, bool after = false)
        => Change(definition => definition.MoveStationGroup(id, targetId, after));
}
