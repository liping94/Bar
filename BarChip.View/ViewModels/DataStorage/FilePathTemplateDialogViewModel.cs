using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.Share.Services;
using BarChip.View.Uc;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace BarChip.View.ViewModels.DataStorage;

/// <summary>面包屑式自定义文件路径模板编辑器弹窗 ViewModel。</summary>
public sealed partial class FilePathTemplateDialogViewModel : LocalizedBindableBase, IDialogResultable<bool>
{
    private static readonly JsonSerializerSettings PreviewJsonSettings = new()
    {
        Formatting = Formatting.Indented,
        Converters = { new StringEnumConverter() }
    };

    private readonly INotificationService? _notifications;
    private readonly List<string> _folders = [];
    private readonly List<Dictionary<string, string>> _samples;
    private readonly HashSet<string> _existingKeys = new(StringComparer.OrdinalIgnoreCase);

    private string _localRoot = new DataStorageSettings().LocalPath;
    private string _serverRoot = "";
    private bool _serverEnabled;
    private bool _isEditMode;
    private string _fileName = "{{common|BarId}}";
    private string _extension = "";
    private FilePathRootSource _rootSource = FilePathRootSource.Local;
    private FilePathConflictPolicy _conflictPolicy = FilePathConflictPolicy.Sequence;
    private int _selectedIndex;
    private int? _activeTokenIndex;
    private bool _suppressSegmentInputSync;
    private bool _suppressTokenEditorSync;
    private bool _isPresetsOpen;

    public FilePathTemplateDialogViewModel(INotificationService? notifications = null)
    {
        _notifications = notifications;
        _samples = CreateDefaultSamples();
        WeakEventManager<LangService, EventArgs>.AddHandler(LangService.Instance, nameof(LangService.LanguageChanged), HandleLanguageChanged);
        Initialize(null, Array.Empty<string>(), new DataStorageSettings(), isEdit: false);
    }

    public bool Result { get; set; }
    public Action? CloseAction { get; set; }

    public ObservableCollection<PathFieldGroupViewModel> FieldGroups { get; } = new();
    public ObservableCollection<PathBreadcrumbSegmentViewModel> BreadcrumbSegments { get; } = new();
    public ObservableCollection<PathSegmentChipViewModel> SelectedSegmentChips { get; } = new();
    public ObservableCollection<PathSampleFieldViewModel> SampleFields { get; } = new();
    public ObservableCollection<PathResolvedCrumbViewModel> ResolvedCrumbs { get; } = new();
    public ObservableCollection<PathTreeNodeViewModel> TreeNodes { get; } = new();
    public ObservableCollection<PathPresetItemViewModel> Presets { get; } = new();
    public ObservableCollection<PathOptionItem> AllFieldOptions { get; } = new();
    public ObservableCollection<PathOptionItem> TokenFormatOptions { get; } = new();

    [LocalizedProperty]
    public string DialogTitle => LangService.Instance.GetValue(_isEditMode ? "PathTplDialogEditTitle" : "PathTplDialogAddTitle");

    public bool IsPresetsOpen
    {
        get => _isPresetsOpen;
        set => SetProperty(ref _isPresetsOpen, value);
    }

    public string EntryKey
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? ""))
            {
                RaisePropertyChanged(nameof(EntryKeyError));
                ConfirmCommand.NotifyCanExecuteChanged();
            }
        }
    } = "";

    [LocalizedProperty]
    public string EntryKeyError => Localize(FilePathTemplateEngine.ValidateKey(EntryKey, _existingKeys));

    public string Description
    {
        get;
        set => SetProperty(ref field, value ?? "");
    } = "";

    public string FieldSearch
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? ""))
                RebuildFieldGroups();
        }
    } = "";

    public bool IsLocalRoot
    {
        get => _rootSource == FilePathRootSource.Local;
        set
        {
            if (value && _rootSource != FilePathRootSource.Local)
                SetRootSource(FilePathRootSource.Local);
        }
    }

    public bool IsServerRoot
    {
        get => _rootSource == FilePathRootSource.Server;
        set
        {
            if (value && _rootSource != FilePathRootSource.Server)
                SetRootSource(FilePathRootSource.Server);
        }
    }

    public string RootPathDisplay
    {
        get
        {
            if (_rootSource == FilePathRootSource.Server)
                return string.IsNullOrWhiteSpace(_serverRoot) ? "—" : _serverRoot;
            return _localRoot;
        }
    }

    public string RootDisplayTail
    {
        get
        {
            var raw = (_rootSource == FilePathRootSource.Server ? _serverRoot : _localRoot).TrimEnd('\\', '/');
            if (string.IsNullOrWhiteSpace(raw))
                return _rootSource == FilePathRootSource.Server ? "Server" : "Root";
            var parts = raw.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? parts[^1] : raw;
        }
    }

    [LocalizedProperty]
    public string ServerDisabledWarning => _rootSource == FilePathRootSource.Server && (!_serverEnabled || string.IsNullOrWhiteSpace(_serverRoot))
        ? LangService.Instance.GetValue("PathTplServerDisabledHint")
        : "";

    public bool IsTextMode
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
                RaisePropertyChanged(nameof(IsBreadcrumbMode));
        }
    }

    public bool IsBreadcrumbMode => !IsTextMode;

    public string TextModeValue
    {
        get;
        set => SetProperty(ref field, value ?? "");
    } = "";

    public string TextModeError
    {
        get;
        private set
        {
            if (SetProperty(ref field, value ?? ""))
                ConfirmCommand.NotifyCanExecuteChanged();
        }
    } = "";

    public bool IsFileNameSelected => _selectedIndex == _folders.Count;

    [LocalizedProperty]
    public string SelectedSegmentLabel => IsFileNameSelected
        ? LangService.Instance.GetValue("PathTplFileNameLabel")
        : LangService.Instance.Format("PathTplFolderLabel0", _selectedIndex + 1);

    public string SelectedSegmentTemplate
    {
        get;
        set
        {
            if (!SetProperty(ref field, value ?? "") || _suppressSegmentInputSync)
                return;
            SetSegmentValue(_selectedIndex, field);
            _activeTokenIndex = null;
            RefreshAfterTemplateEdit(keepInput: true, refreshSamples: true);
        }
    } = "";

    public string Extension
    {
        get => _extension;
        set
        {
            var next = value ?? "";
            if (_extension == next) return;
            _extension = next;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(ExtensionError));
            RefreshBreadcrumbs();
            RefreshPreview();
            ConfirmCommand.NotifyCanExecuteChanged();
        }
    }

    [LocalizedProperty]
    public string ExtensionError => Localize(FilePathTemplateEngine.ValidateExtension(_extension));

    [LocalizedProperty]
    public string SelectedSegmentError
    {
        get
        {
            var res = ValidateCurrentSegment();
            return res.Errors.Count > 0 ? Localize(res.Errors[0]) : "";
        }
    }

    [LocalizedProperty]
    public string SelectedSegmentWarning
    {
        get
        {
            var res = ValidateCurrentSegment();
            return res.Errors.Count == 0 && res.Warnings.Count > 0 ? Localize(res.Warnings[0]) : "";
        }
    }

    public bool ShowSelectedSegmentWarning => SelectedSegmentError.Length == 0 && SelectedSegmentWarning.Length > 0;

    public bool IsTokenEditorOpen
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public string EditingTokenFieldKey
    {
        get;
        set
        {
            if (!SetProperty(ref field, value ?? "") || _suppressTokenEditorSync || _activeTokenIndex is null)
                return;
            var meta = FilePathFieldCatalog.Find(field);
            var defaultFmt = meta is { ValueKind: FilePathFieldValueKind.DateTime } ? meta.DefaultFormat : "";
            UpdateActiveToken(_ => FormatToken(field, defaultFmt));
        }
    } = "";

    public bool ShowTokenFormat
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public bool ShowTokenCustomFormat
    {
        get;
        private set => SetProperty(ref field, value);
    }

    public string EditingTokenFormatPreset
    {
        get;
        set
        {
            if (!SetProperty(ref field, value ?? "") || _suppressTokenEditorSync || _activeTokenIndex is null)
                return;
            if (field == "__custom")
            {
                ShowTokenCustomFormat = true;
                return;
            }
            ShowTokenCustomFormat = false;
            UpdateActiveToken(token => FormatToken(token.Key, field));
        }
    } = "";

    public string EditingTokenCustomFormat
    {
        get;
        set
        {
            if (!SetProperty(ref field, value ?? "") || _suppressTokenEditorSync || _activeTokenIndex is null)
                return;
            UpdateActiveToken(token => FormatToken(token.Key, field));
        }
    } = "";

    public string EmptyValue
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? ""))
            {
                RaisePropertyChanged(nameof(EmptyValueError));
                RefreshSegmentValidation();
                RefreshBreadcrumbs();
                RefreshPreview();
                ConfirmCommand.NotifyCanExecuteChanged();
            }
        }
    } = "Unknown";

    [LocalizedProperty]
    public string EmptyValueError
    {
        get
        {
            var (emptyErr, _) = FilePathTemplateEngine.ValidateOutputRules(EmptyValue, InvalidCharReplacement);
            return Localize(emptyErr);
        }
    }

    public string InvalidCharReplacement
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? ""))
            {
                RaisePropertyChanged(nameof(InvalidCharReplacementError));
                RefreshSegmentValidation();
                RefreshBreadcrumbs();
                RefreshPreview();
                ConfirmCommand.NotifyCanExecuteChanged();
            }
        }
    } = "_";

    [LocalizedProperty]
    public string InvalidCharReplacementError
    {
        get
        {
            var (_, repErr) = FilePathTemplateEngine.ValidateOutputRules(EmptyValue, InvalidCharReplacement);
            return Localize(repErr);
        }
    }

    public bool IsOverwritePolicy
    {
        get => _conflictPolicy == FilePathConflictPolicy.Overwrite;
        set { if (value) SetConflictPolicy(FilePathConflictPolicy.Overwrite); }
    }

    public bool IsSequencePolicy
    {
        get => _conflictPolicy == FilePathConflictPolicy.Sequence;
        set { if (value) SetConflictPolicy(FilePathConflictPolicy.Sequence); }
    }

    public bool IsTimestampPolicy
    {
        get => _conflictPolicy == FilePathConflictPolicy.Timestamp;
        set { if (value) SetConflictPolicy(FilePathConflictPolicy.Timestamp); }
    }

    public int ActiveSampleIndex
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(IsSample1));
                RaisePropertyChanged(nameof(IsSample2));
                RaisePropertyChanged(nameof(IsSample3));
                RefreshSampleFields();
                RefreshSegmentValidation();
                RefreshBreadcrumbs();
                RefreshPreview();
            }
        }
    }

    public bool IsSample1 { get => ActiveSampleIndex == 0; set { if (value) ActiveSampleIndex = 0; } }
    public bool IsSample2 { get => ActiveSampleIndex == 1; set { if (value) ActiveSampleIndex = 1; } }
    public bool IsSample3 { get => ActiveSampleIndex == 2; set { if (value) ActiveSampleIndex = 2; } }

    public bool HasSampleFields => SampleFields.Count > 0;

    public bool HasNoSampleFields => !HasSampleFields;

    public string ResolvedFullPath
    {
        get;
        private set => SetProperty(ref field, value);
    } = "";

    public string PathLengthWarning
    {
        get;
        private set => SetProperty(ref field, value);
    } = "";

    public bool IsTreePreview
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RaisePropertyChanged(nameof(IsJsonPreview));
        }
    } = true;

    public bool IsJsonPreview
    {
        get => !IsTreePreview;
        set => IsTreePreview = !value;
    }

    public string JsonPreview
    {
        get;
        private set => SetProperty(ref field, value);
    } = "";

    public void Initialize(FilePathEntry? existing, IEnumerable<string> otherKeys, DataStorageSettings storage, bool isEdit)
    {
        _isEditMode = isEdit;
        _existingKeys.Clear();
        foreach (var k in otherKeys)
        {
            if (!string.IsNullOrWhiteSpace(k))
                _existingKeys.Add(k.Trim());
        }

        _localRoot = storage.LocalPath;
        _serverRoot = storage.ServerPath;
        _serverEnabled = storage.ServerEnabled;

        var entry = existing?.Normalize() ?? new FilePathEntry
        {
            Key = SuggestNextKey(_existingKeys),
            Description = "",
            Template = new FilePathTemplate()
        };

        EntryKey = entry.Key;
        Description = entry.Description;
        ApplyTemplateObject(entry.Template);
        RebuildPresets();
        RebuildFieldOptions();
        RebuildFieldGroups();
        RefreshAll(refreshSamples: true);
        RaisePropertyChanged(nameof(DialogTitle));
    }

    public FilePathEntry BuildEntry() => new()
    {
        Key = EntryKey.Trim(),
        Description = Description.Trim(),
        Template = CurrentTemplateSnapshot()
    };

    private bool CanConfirm()
    {
        if (FilePathTemplateEngine.ValidateKey(EntryKey, _existingKeys) is not null)
            return false;
        if (IsTextMode && TextModeError.Length > 0)
            return false;

        var snapshot = CurrentTemplateSnapshot();
        var sample = ActiveSampleValues();
        return FilePathTemplateEngine.ValidateTemplate(snapshot, sample).Count == 0;
    }

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm()
    {
        if (IsTextMode && !TryCommitTextMode(TextModeValue))
            return;
        if (!CanConfirm())
            return;
        Result = true;
        CloseAction?.Invoke();
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = false;
        CloseAction?.Invoke();
    }

    [RelayCommand]
    private void TogglePresetsMenu() => IsPresetsOpen = !IsPresetsOpen;

    [RelayCommand]
    private void ApplyPreset(PathPresetItemViewModel? preset)
    {
        IsPresetsOpen = false;
        if (preset is null) return;
        _folders.Clear();
        _folders.AddRange(preset.Folders);
        _fileName = preset.FileName;
        if (!string.IsNullOrEmpty(preset.Extension) && string.IsNullOrEmpty(_extension))
            _extension = preset.Extension;
        IsTextMode = false;
        TextModeError = "";
        _selectedIndex = 0;
        _activeTokenIndex = null;
        RaisePropertyChanged(nameof(Extension));
        RaisePropertyChanged(nameof(ExtensionError));
        RefreshAll(refreshSamples: true);
    }

    [RelayCommand]
    private void ResetDefault()
    {
        IsPresetsOpen = false;
        ApplyTemplateObject(new FilePathTemplate());
        RefreshAll(refreshSamples: true);
    }

    [RelayCommand]
    private void SelectSegment(int index)
    {
        if (index < 0 || index > _folders.Count) return;
        _selectedIndex = index;
        _activeTokenIndex = null;
        RefreshBreadcrumbs();
        RefreshSegmentEditor(keepInput: false);
    }

    [RelayCommand]
    private void AddFolderAt(int insertAt)
    {
        var idx = Math.Clamp(insertAt, 0, _folders.Count);
        _folders.Insert(idx, "");
        _selectedIndex = idx;
        _activeTokenIndex = null;
        RefreshAfterTemplateEdit(keepInput: false, refreshSamples: true);
    }

    [RelayCommand]
    private void AppendFolder() => AddFolderAt(_folders.Count);

    [RelayCommand]
    private void DeleteFolder(int index)
    {
        if (index < 0 || index >= _folders.Count) return;
        _folders.RemoveAt(index);
        if (_selectedIndex >= _folders.Count)
            _selectedIndex = _folders.Count;
        else if (_selectedIndex > index)
            _selectedIndex--;
        _activeTokenIndex = null;
        RefreshAfterTemplateEdit(keepInput: false, refreshSamples: true);
    }

    private bool CanMoveFolder(PathFolderMoveRequest? req)
        => req is not null
           && req.FromIndex >= 0 && req.FromIndex < _folders.Count
           && req.ToIndex >= 0 && req.ToIndex < _folders.Count
           && req.FromIndex != req.ToIndex;

    [RelayCommand(CanExecute = nameof(CanMoveFolder))]
    private void MoveFolder(PathFolderMoveRequest? req)
    {
        if (req is null || !CanMoveFolder(req)) return;
        var item = _folders[req.FromIndex];
        _folders.RemoveAt(req.FromIndex);
        _folders.Insert(req.ToIndex, item);
        _selectedIndex = req.ToIndex;
        _activeTokenIndex = null;
        RefreshAfterTemplateEdit(keepInput: false, refreshSamples: false);
    }

    [RelayCommand]
    private void InsertFieldAtSelection(PathFieldInsertionRequest? request)
    {
        if (request is null) return;
        var token = FormatDefaultToken(request.FieldKey);
        if (token is null) return;

        if (IsTextMode)
        {
            IsTextMode = false;
            TextModeError = "";
            _selectedIndex = _folders.Count;
        }

        var current = GetSegmentValue(_selectedIndex);
        var start = Math.Clamp(request.SelectionStart, 0, current.Length);
        var length = Math.Clamp(request.SelectionLength, 0, current.Length - start);
        var next = current[..start] + token + current[(start + length)..];
        SetSegmentValue(_selectedIndex, next);
        _activeTokenIndex = null;
        RefreshAfterTemplateEdit(keepInput: false, refreshSamples: true);
    }

    [RelayCommand]
    private void AppendFieldToSelected(string? fieldKey)
    {
        if (string.IsNullOrEmpty(fieldKey)) return;
        var current = GetSegmentValue(_selectedIndex);
        InsertFieldAtSelection(new PathFieldInsertionRequest(fieldKey, current.Length, 0));
    }

    [RelayCommand]
    private void DropFieldOnSegment(PathFieldDropRequest? request)
    {
        if (request is null || request.SegmentIndex < 0 || request.SegmentIndex > _folders.Count) return;
        var token = FormatDefaultToken(request.FieldKey);
        if (token is null) return;
        SetSegmentValue(request.SegmentIndex, GetSegmentValue(request.SegmentIndex) + token);
        _selectedIndex = request.SegmentIndex;
        _activeTokenIndex = null;
        RefreshAfterTemplateEdit(keepInput: false, refreshSamples: true);
    }

    [RelayCommand]
    private void DropFieldOnGap(PathGapFieldDropRequest? request)
    {
        if (request is null) return;
        var token = FormatDefaultToken(request.FieldKey);
        if (token is null) return;
        var idx = Math.Clamp(request.InsertAt, 0, _folders.Count);
        _folders.Insert(idx, token);
        _selectedIndex = idx;
        _activeTokenIndex = null;
        RefreshAfterTemplateEdit(keepInput: false, refreshSamples: true);
    }

    [RelayCommand]
    private void SelectSegmentToken(PathSegmentChipViewModel? chip)
    {
        if (chip is null || !chip.IsToken) return;
        _activeTokenIndex = _activeTokenIndex == chip.TokenIndex ? null : chip.TokenIndex;
        RefreshSegmentChipsAndEditor();
    }

    [RelayCommand]
    private void RemoveEditingToken() => UpdateActiveToken(_ => "");

    [RelayCommand]
    private void ToggleTextMode()
    {
        if (!IsTextMode)
        {
            TextModeValue = string.Join('\\', _folders.Append(_fileName));
            TextModeError = "";
            IsTextMode = true;
            return;
        }

        TryCommitTextMode(TextModeValue);
    }

    [RelayCommand]
    private void CommitTextMode(string? text) => TryCommitTextMode(text ?? TextModeValue);

    [RelayCommand]
    private void CopyResolvedPath()
    {
        if (string.IsNullOrEmpty(ResolvedFullPath)) return;
        try
        {
            Clipboard.SetText(ResolvedFullPath);
            _notifications?.Success(LangService.Instance.GetValue("PathTplCopied"));
        }
        catch
        {
            // 部分远程桌面剪贴板占用时静默忽略。
        }
    }

    private void HandleLanguageChanged(object? sender, EventArgs e)
    {
        RebuildPresets();
        RebuildFieldOptions();
        RebuildFieldGroups();
        RefreshAll(refreshSamples: true);
    }

    private void ApplyTemplateObject(FilePathTemplate template)
    {
        var normalized = template.Normalize();
        _rootSource = normalized.RootSource;
        _folders.Clear();
        _folders.AddRange(normalized.Folders);
        _fileName = normalized.FileName;
        _extension = normalized.Extension;
        EmptyValue = normalized.EmptyValue;
        InvalidCharReplacement = normalized.InvalidCharReplacement;
        _conflictPolicy = normalized.Conflict;
        _selectedIndex = Math.Clamp(_selectedIndex, 0, _folders.Count);
        _activeTokenIndex = null;
        IsTextMode = false;
        TextModeError = "";

        RaisePropertyChanged(nameof(IsLocalRoot));
        RaisePropertyChanged(nameof(IsServerRoot));
        RaisePropertyChanged(nameof(RootPathDisplay));
        RaisePropertyChanged(nameof(RootDisplayTail));
        RaisePropertyChanged(nameof(ServerDisabledWarning));
        RaisePropertyChanged(nameof(Extension));
        RaisePropertyChanged(nameof(ExtensionError));
        RaisePropertyChanged(nameof(IsOverwritePolicy));
        RaisePropertyChanged(nameof(IsSequencePolicy));
        RaisePropertyChanged(nameof(IsTimestampPolicy));
    }

    private FilePathTemplate CurrentTemplateSnapshot() => new()
    {
        RootSource = _rootSource,
        Folders = _folders.ToArray(),
        FileName = _fileName,
        Extension = _extension,
        EmptyValue = EmptyValue,
        InvalidCharReplacement = InvalidCharReplacement,
        Conflict = _conflictPolicy
    };

    private string GetSegmentValue(int index)
        => index < _folders.Count ? _folders[index] : _fileName;

    private void SetSegmentValue(int index, string value)
    {
        if (index < _folders.Count) _folders[index] = value;
        else _fileName = value;
    }

    private void SetRootSource(FilePathRootSource source)
    {
        _rootSource = source;
        RaisePropertyChanged(nameof(IsLocalRoot));
        RaisePropertyChanged(nameof(IsServerRoot));
        RaisePropertyChanged(nameof(RootPathDisplay));
        RaisePropertyChanged(nameof(RootDisplayTail));
        RaisePropertyChanged(nameof(ServerDisabledWarning));
        RefreshPreview();
    }

    private void SetConflictPolicy(FilePathConflictPolicy policy)
    {
        _conflictPolicy = policy;
        RaisePropertyChanged(nameof(IsOverwritePolicy));
        RaisePropertyChanged(nameof(IsSequencePolicy));
        RaisePropertyChanged(nameof(IsTimestampPolicy));
        RefreshPreview();
    }

    private bool TryCommitTextMode(string raw)
    {
        var segments = (raw ?? "")
            .Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToArray();

        if (segments.Length == 0)
        {
            TextModeError = LangService.Instance.GetValue("PathTplErrTextEmpty");
            return false;
        }

        var settings = CurrentTemplateSnapshot();
        var sample = ActiveSampleValues();
        foreach (var seg in segments)
        {
            var res = FilePathTemplateEngine.ValidateSegment(seg, sample, settings);
            if (res.Errors.Count > 0)
            {
                TextModeError = $"{seg}：{Localize(res.Errors[0])}";
                return false;
            }
        }

        TextModeError = "";
        _folders.Clear();
        if (segments.Length > 1)
            _folders.AddRange(segments[..^1]);
        _fileName = segments[^1];
        _selectedIndex = Math.Clamp(_selectedIndex, 0, _folders.Count);
        _activeTokenIndex = null;
        IsTextMode = false;
        RefreshAll(refreshSamples: true);
        return true;
    }

    private void UpdateActiveToken(Func<PathSegmentPart, string> replacer)
    {
        if (_activeTokenIndex is null) return;
        var src = GetSegmentValue(_selectedIndex);
        var parsed = FilePathTemplateEngine.ParseSegment(src);
        var tokens = parsed.Parts.Where(p => p.IsToken).ToArray();
        if (_activeTokenIndex.Value < 0 || _activeTokenIndex.Value >= tokens.Length) return;

        var target = tokens[_activeTokenIndex.Value];
        var replacement = replacer(target);
        var next = src[..target.Start] + replacement + src[(target.Start + target.Length)..];
        SetSegmentValue(_selectedIndex, next);
        if (replacement.Length == 0) _activeTokenIndex = null;
        RefreshAfterTemplateEdit(keepInput: false, refreshSamples: true);
    }

    private void RefreshAll(bool refreshSamples)
    {
        RefreshBreadcrumbs();
        RefreshSegmentEditor(keepInput: false);
        if (refreshSamples) RefreshSampleFields();
        RefreshPreview();
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private void RefreshAfterTemplateEdit(bool keepInput, bool refreshSamples)
    {
        RefreshBreadcrumbs();
        RefreshSegmentEditor(keepInput);
        if (refreshSamples) RefreshSampleFields();
        RefreshPreview();
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private void RefreshBreadcrumbs()
    {
        BreadcrumbSegments.Clear();
        var settings = CurrentTemplateSnapshot();
        var sample = ActiveSampleValues();

        for (var i = 0; i <= _folders.Count; i++)
        {
            var isFolder = i < _folders.Count;
            var tpl = GetSegmentValue(i);
            var val = FilePathTemplateEngine.ValidateSegment(tpl, sample, settings);
            var hasExtErr = !isFolder && FilePathTemplateEngine.ValidateExtension(_extension) is not null;

            var pieces = new List<PathBreadcrumbPieceViewModel>();
            foreach (var part in val.Parsed.Parts)
            {
                if (!part.IsToken)
                {
                    pieces.Add(new PathBreadcrumbPieceViewModel { IsToken = false, Text = part.Text });
                }
                else
                {
                    pieces.Add(new PathBreadcrumbPieceViewModel
                    {
                        IsToken = true,
                        Text = FormatTokenPillLabel(part),
                        IsUnknown = !FilePathFieldCatalog.Contains(part.Key)
                    });
                }
            }

            BreadcrumbSegments.Add(new PathBreadcrumbSegmentViewModel
            {
                Index = i,
                IsFolder = isFolder,
                IsSelected = _selectedIndex == i,
                HasError = val.Errors.Count > 0 || hasExtErr,
                IsEmpty = pieces.Count == 0,
                ExtensionText = isFolder ? "" : _extension,
                ToolTipText = isFolder ? tpl : tpl + _extension,
                Pieces = pieces
            });
        }

        RaisePropertyChanged(nameof(IsFileNameSelected));
        RaisePropertyChanged(nameof(SelectedSegmentLabel));
    }

    private void RefreshSegmentEditor(bool keepInput)
    {
        _selectedIndex = Math.Clamp(_selectedIndex, 0, _folders.Count);
        var tpl = GetSegmentValue(_selectedIndex);
        if (!keepInput || SelectedSegmentTemplate != tpl)
        {
            _suppressSegmentInputSync = true;
            SelectedSegmentTemplate = tpl;
            _suppressSegmentInputSync = false;
        }

        RaisePropertyChanged(nameof(IsFileNameSelected));
        RaisePropertyChanged(nameof(SelectedSegmentLabel));
        RefreshSegmentValidation();
        RefreshSegmentChipsAndEditor();
    }

    private void RefreshSegmentValidation()
    {
        RaisePropertyChanged(nameof(SelectedSegmentError));
        RaisePropertyChanged(nameof(SelectedSegmentWarning));
        RaisePropertyChanged(nameof(ShowSelectedSegmentWarning));
    }

    private void RefreshSegmentChipsAndEditor()
    {
        SelectedSegmentChips.Clear();
        var parsed = FilePathTemplateEngine.ParseSegment(GetSegmentValue(_selectedIndex));
        var tokens = new List<PathSegmentPart>();
        var tokenIdx = 0;

        foreach (var part in parsed.Parts)
        {
            if (!part.IsToken)
            {
                SelectedSegmentChips.Add(new PathSegmentChipViewModel
                {
                    IsToken = false,
                    DisplayText = part.Text
                });
            }
            else
            {
                var idx = tokenIdx++;
                tokens.Add(part);
                SelectedSegmentChips.Add(new PathSegmentChipViewModel
                {
                    IsToken = true,
                    TokenIndex = idx,
                    Key = part.Key,
                    Format = part.Format,
                    DisplayText = FormatTokenPillLabel(part),
                    IsUnknown = !FilePathFieldCatalog.Contains(part.Key),
                    IsActive = _activeTokenIndex == idx
                });
            }
        }

        if (_activeTokenIndex is { } active && active >= 0 && active < tokens.Count)
        {
            PopulateTokenEditor(tokens[active]);
        }
        else
        {
            _activeTokenIndex = null;
            IsTokenEditorOpen = false;
            ShowTokenFormat = false;
            ShowTokenCustomFormat = false;
        }
    }

    private void PopulateTokenEditor(PathSegmentPart token)
    {
        _suppressTokenEditorSync = true;
        try
        {
            IsTokenEditorOpen = true;
            EditingTokenFieldKey = token.Key;

            var meta = FilePathFieldCatalog.Find(token.Key);
            TokenFormatOptions.Clear();

            if (meta is { ValueKind: FilePathFieldValueKind.DateTime })
            {
                ShowTokenFormat = true;
                foreach (var fmt in FilePathFieldCatalog.DateFormats)
                    TokenFormatOptions.Add(new PathOptionItem(fmt, fmt));
                TokenFormatOptions.Add(new PathOptionItem("__custom", LangService.Instance.GetValue("PathTplFormatCustom")));

                var effective = string.IsNullOrEmpty(token.Format) ? meta.DefaultFormat : token.Format;
                if (FilePathFieldCatalog.DateFormats.Contains(effective, StringComparer.Ordinal))
                {
                    EditingTokenFormatPreset = effective;
                    EditingTokenCustomFormat = "";
                    ShowTokenCustomFormat = false;
                }
                else
                {
                    EditingTokenFormatPreset = "__custom";
                    EditingTokenCustomFormat = effective;
                    ShowTokenCustomFormat = true;
                }
            }
            else if (meta is { ValueKind: FilePathFieldValueKind.Integer })
            {
                ShowTokenFormat = true;
                foreach (var fmt in FilePathFieldCatalog.IntegerFormats)
                    TokenFormatOptions.Add(new PathOptionItem(fmt, string.IsNullOrEmpty(fmt) ? LangService.Instance.GetValue("PathTplFormatNone") : $"{fmt} (001)"));
                TokenFormatOptions.Add(new PathOptionItem("__custom", LangService.Instance.GetValue("PathTplFormatCustom")));

                if (FilePathFieldCatalog.IntegerFormats.Contains(token.Format, StringComparer.Ordinal))
                {
                    EditingTokenFormatPreset = token.Format;
                    EditingTokenCustomFormat = "";
                    ShowTokenCustomFormat = false;
                }
                else
                {
                    EditingTokenFormatPreset = "__custom";
                    EditingTokenCustomFormat = token.Format;
                    ShowTokenCustomFormat = true;
                }
            }
            else
            {
                ShowTokenFormat = false;
                ShowTokenCustomFormat = false;
            }
        }
        finally
        {
            _suppressTokenEditorSync = false;
        }
    }

    private void RefreshSampleFields()
    {
        SampleFields.Clear();
        var usedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tpl in _folders.Append(_fileName))
        {
            foreach (var part in FilePathTemplateEngine.ParseSegment(tpl).Parts)
            {
                if (part.IsToken && FilePathFieldCatalog.Contains(part.Key))
                    usedKeys.Add(part.Key);
            }
        }

        var sample = _samples[ActiveSampleIndex];
        foreach (var def in FilePathFieldCatalog.All.Where(d => usedKeys.Contains(d.Key)))
        {
            var val = sample.TryGetValue(def.Key, out var existing) ? existing : "";
            SampleFields.Add(new PathSampleFieldViewModel(
                def.Key,
                LangService.Instance.GetValue(def.DisplayNameKey),
                def.ValueKind,
                val,
                OnSampleFieldEdited));
        }

        RaisePropertyChanged(nameof(HasSampleFields));
        RaisePropertyChanged(nameof(HasNoSampleFields));
    }

    private void OnSampleFieldEdited(string key, string value)
    {
        _samples[ActiveSampleIndex][key] = value;
        RefreshBreadcrumbs();
        RefreshSegmentValidation();
        RefreshPreview();
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private void RefreshPreview()
    {
        var template = CurrentTemplateSnapshot();
        var root = _rootSource == FilePathRootSource.Server ? _serverRoot : _localRoot;
        var activePreview = FilePathTemplateEngine.ResolvePreview(root, template, ActiveSampleValues());

        ResolvedCrumbs.Clear();
        ResolvedCrumbs.Add(new PathResolvedCrumbViewModel
        {
            IsRoot = true,
            ToolTipText = root,
            Fragments = [new PathResolvedFragmentViewModel { Text = RootDisplayTail }]
        });

        foreach (var folder in activePreview.Folders)
        {
            ResolvedCrumbs.Add(new PathResolvedCrumbViewModel
            {
                IsFolder = true,
                Fragments = ToFragmentViewModels(folder.Fragments)
            });
        }

        var fileFragments = ToFragmentViewModels(activePreview.FileName.Fragments);
        if (!string.IsNullOrEmpty(_extension))
            fileFragments.Add(new PathResolvedFragmentViewModel { Text = _extension });

        ResolvedCrumbs.Add(new PathResolvedCrumbViewModel
        {
            IsFile = true,
            Fragments = fileFragments
        });

        ResolvedFullPath = activePreview.FullPath;
        PathLengthWarning = activePreview.ExceedsLegacyMaxPath
            ? LangService.Instance.Format("PathTplPathTooLong0", activePreview.FullPath.Length)
            : "";

        RebuildTreeNodes(root, template);
        JsonPreview = JsonConvert.SerializeObject(template, PreviewJsonSettings);
    }

    private List<PathResolvedFragmentViewModel> ToFragmentViewModels(IReadOnlyList<ResolvedPathFragment> fragments)
        => fragments.Select(f => new PathResolvedFragmentViewModel
        {
            Text = f.Text,
            IsSubstituted = f.IsSubstituted,
            ToolTipText = f.IsSubstituted && f.ReasonKey is not null
                ? LangService.Instance.Format(f.ReasonKey, f.ReasonArgs)
                : null
        }).ToList();

    private void RebuildTreeNodes(string root, FilePathTemplate template)
    {
        TreeNodes.Clear();
        var rootNode = new TreeDirNode(root);
        var previews = Enumerable.Range(0, _samples.Count)
            .Select(idx => (Index: idx, Preview: FilePathTemplateEngine.ResolvePreview(root, template, SampleValues(idx))))
            .ToArray();

        var seenCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var totalCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in previews)
        {
            var key = item.Preview.FullPath;
            totalCounts[key] = totalCounts.GetValueOrDefault(key) + 1;
        }

        foreach (var item in previews)
        {
            var dir = rootNode;
            foreach (var folder in item.Preview.Folders)
            {
                var name = string.IsNullOrEmpty(folder.Text) ? template.EmptyValue : folder.Text;
                if (!dir.Children.TryGetValue(name, out var child))
                {
                    child = new TreeDirNode(name);
                    dir.Children[name] = child;
                }
                dir = child;
            }

            var pathKey = item.Preview.FullPath;
            var occurrence = seenCounts.GetValueOrDefault(pathKey);
            seenCounts[pathKey] = occurrence + 1;

            var hasCollision = totalCounts[pathKey] > 1;
            var fileBase = item.Preview.FileName.Text;
            var ext = item.Preview.Extension;
            var displayName = fileBase + ext;
            var warn = false;

            if (hasCollision)
            {
                if (template.Conflict == FilePathConflictPolicy.Sequence && occurrence > 0)
                {
                    displayName = $"{fileBase}_{occurrence}{ext}";
                }
                else if (template.Conflict == FilePathConflictPolicy.Timestamp)
                {
                    var ts = DateTimeOffset.TryParse(_samples[item.Index].GetValueOrDefault("common|ExportTime"), out var dto)
                        ? dto.ToString("HHmmss", CultureInfo.InvariantCulture)
                        : DateTimeOffset.Now.ToString("HHmmss", CultureInfo.InvariantCulture);
                    displayName = occurrence > 0 ? $"{fileBase}_{ts}_{occurrence}{ext}" : $"{fileBase}_{ts}{ext}";
                }
                else if (template.Conflict == FilePathConflictPolicy.Overwrite)
                {
                    warn = true;
                    var existingFile = dir.Files.FirstOrDefault(f => string.Equals(f.Name, displayName, StringComparison.OrdinalIgnoreCase));
                    if (existingFile is not null)
                    {
                        existingFile.SampleIndices.Add(item.Index);
                        existingFile.OverwriteWarn = true;
                        continue;
                    }
                }
            }

            dir.Files.Add(new TreeFileNode(displayName, [item.Index], warn));
        }

        EmitTreeNodes(rootNode, 0, isRoot: true);
    }

    private void EmitTreeNodes(TreeDirNode node, int depth, bool isRoot)
    {
        TreeNodes.Add(new PathTreeNodeViewModel
        {
            Depth = depth,
            IsRoot = isRoot,
            IsFolder = !isRoot,
            Label = node.Name
        });

        foreach (var child in node.Children.Values)
            EmitTreeNodes(child, depth + 1, isRoot: false);

        foreach (var file in node.Files)
        {
            var samplesTip = string.Join(" / ", file.SampleIndices.Select(i => LangService.Instance.GetValue($"PathTplSample{i + 1}")));
            if (file.OverwriteWarn)
                samplesTip += Environment.NewLine + LangService.Instance.GetValue("PathTplOverwriteCollisionTip");

            TreeNodes.Add(new PathTreeNodeViewModel
            {
                Depth = depth + 1,
                IsFile = true,
                Label = file.Name,
                IsActiveSampleFile = file.SampleIndices.Contains(ActiveSampleIndex),
                HasOverwriteWarning = file.OverwriteWarn,
                ToolTipText = samplesTip
            });
        }
    }

    private void RebuildFieldOptions()
    {
        AllFieldOptions.Clear();
        foreach (var def in FilePathFieldCatalog.All)
        {
            var label = $"{LangService.Instance.GetValue(def.DisplayNameKey)} ({def.Key})";
            AllFieldOptions.Add(new PathOptionItem(def.Key, label));
        }
    }

    private void RebuildFieldGroups()
    {
        FieldGroups.Clear();
        var query = FieldSearch.Trim();

        foreach (var group in FilePathFieldCatalog.All.GroupBy(f => f.GroupKey))
        {
            var vm = new PathFieldGroupViewModel
            {
                GroupKey = group.Key,
                Title = LangService.Instance.GetValue(group.Key),
                IsExpanded = true
            };

            foreach (var def in group)
            {
                var display = LangService.Instance.GetValue(def.DisplayNameKey);
                if (query.Length > 0
                    && !display.Contains(query, StringComparison.OrdinalIgnoreCase)
                    && !def.Key.Contains(query, StringComparison.OrdinalIgnoreCase))
                    continue;

                vm.Items.Add(new PathFieldItemViewModel
                {
                    Key = def.Key,
                    DisplayName = display,
                    GroupKey = def.GroupKey,
                    ValueKind = def.ValueKind,
                    DefaultFormat = def.DefaultFormat
                });
            }

            if (vm.Items.Count > 0)
                FieldGroups.Add(vm);
        }
    }

    private void RebuildPresets()
    {
        Presets.Clear();
        Presets.Add(new PathPresetItemViewModel(
            "model-date-wafer",
            LangService.Instance.GetValue("PathTplPresetModelDateWafer"),
            @"{{common|ModelName}}\{{common|TestStartTime:yyyyMMdd}}\{{common|Wafer}}\{{common|BarId}}",
            ["{{common|ModelName}}", "{{common|TestStartTime:yyyyMMdd}}", "{{common|Wafer}}"],
            "{{common|BarId}}",
            ""));
        Presets.Add(new PathPresetItemViewModel(
            "liv-chip",
            LangService.Instance.GetValue("PathTplPresetLivChip"),
            @"{{common|ModelName}}\{{common|TestStartTime:yyyyMMdd}}\{{common|Wafer}}\Chip_{{chip|ChipNumber:D3}}\LIV_{{run|ActionIndex}}.csv",
            ["{{common|ModelName}}", "{{common|TestStartTime:yyyyMMdd}}", "{{common|Wafer}}", "Chip_{{chip|ChipNumber:D3}}"],
            "LIV_{{run|ActionIndex}}",
            ".csv"));
        Presets.Add(new PathPresetItemViewModel(
            "osa-point",
            LangService.Instance.GetValue("PathTplPresetOsaPoint"),
            @"{{common|ModelName}}\{{common|TestStartTime:yyyyMMdd}}\{{common|Wafer}}\Chip_{{chip|ChipNumber:D3}}\POINT{{point|Index}}.txt",
            ["{{common|ModelName}}", "{{common|TestStartTime:yyyyMMdd}}", "{{common|Wafer}}", "Chip_{{chip|ChipNumber:D3}}"],
            "POINT{{point|Index}}",
            ".txt"));
        Presets.Add(new PathPresetItemViewModel(
            "date-batch",
            LangService.Instance.GetValue("PathTplPresetDateBatch"),
            @"{{common|TestStartTime:yyyy-MM}}\{{common|Batch}}\{{common|BarId}}_{{common|TestStartTime:HHmmss}}",
            ["{{common|TestStartTime:yyyy-MM}}", "{{common|Batch}}"],
            "{{common|BarId}}_{{common|TestStartTime:HHmmss}}",
            ""));
        Presets.Add(new PathPresetItemViewModel(
            "flat",
            LangService.Instance.GetValue("PathTplPresetFlat"),
            @"{{common|BarId}}_{{common|TestStartTime:yyyyMMdd_HHmmss}}",
            [],
            "{{common|BarId}}_{{common|TestStartTime:yyyyMMdd_HHmmss}}",
            ""));
    }

    private PathSegmentValidationResult ValidateCurrentSegment()
        => FilePathTemplateEngine.ValidateSegment(GetSegmentValue(_selectedIndex), ActiveSampleValues(), CurrentTemplateSnapshot());

    private Dictionary<string, object?> ActiveSampleValues() => SampleValues(ActiveSampleIndex);

    private Dictionary<string, object?> SampleValues(int index)
    {
        var src = _samples[Math.Clamp(index, 0, _samples.Count - 1)];
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var pair in src)
        {
            var meta = FilePathFieldCatalog.Find(pair.Key);
            if (meta?.ValueKind == FilePathFieldValueKind.Integer && int.TryParse(pair.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
                dict[pair.Key] = intVal;
            else
                dict[pair.Key] = pair.Value;
        }
        return dict;
    }

    private static string FormatToken(string key, string? format = null)
        => string.IsNullOrEmpty(format) ? "{{" + key + "}}" : "{{" + key + ":" + format + "}}";

    private static string? FormatDefaultToken(string fieldKey)
    {
        var meta = FilePathFieldCatalog.Find(fieldKey);
        if (meta is null) return null;
        return meta.ValueKind == FilePathFieldValueKind.DateTime && !string.IsNullOrEmpty(meta.DefaultFormat)
            ? FormatToken(fieldKey, meta.DefaultFormat)
            : FormatToken(fieldKey);
    }

    private static string FormatTokenPillLabel(PathSegmentPart part)
    {
        var meta = FilePathFieldCatalog.Find(part.Key);
        if (meta is null) return part.Key;
        var name = LangService.Instance.GetValue(meta.DisplayNameKey);
        var fmt = string.IsNullOrEmpty(part.Format) ? meta.DefaultFormat : part.Format;
        return string.IsNullOrEmpty(fmt) ? name : $"{name} · {fmt}";
    }

    private static string Localize(PathValidationMessage? msg)
        => msg is null ? "" : LangService.Instance.Format(msg.MessageKey, msg.Args);

    private static string SuggestNextKey(IReadOnlySet<string> existingKeys)
    {
        for (var i = 1; i < 1000; i++)
        {
            var candidate = $"path_{i}";
            if (!existingKeys.Contains(candidate))
                return candidate;
        }
        return $"path_{Guid.NewGuid():N}"[..12];
    }

    private static List<Dictionary<string, string>> CreateDefaultSamples()
    {
        var exportTime = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        return
        [
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["common|BarId"] = "B240317-07",
                ["common|BarName"] = "Bar07",
                ["common|Product"] = "PX-25G",
                ["common|Batch"] = "LOT2403A",
                ["common|Wafer"] = "W23-118",
                ["common|Tester"] = "Operator1",
                ["common|TestStartTime"] = "2026-12-09 09:15:42",
                ["common|TestEndTime"] = "2026-12-09 09:18:05",
                ["common|ExportTime"] = exportTime,
                ["common|ModelName"] = "DFB-1310",
                ["common|ModelCode"] = "M1310",
                ["common|SoftwareVersion"] = "2.4.1",
                ["station|Name"] = "常温工位",
                ["station|Prefix"] = "N",
                ["chip|ChipNumber"] = "1",
                ["chip|SlotNumber"] = "1",
                ["point|Index"] = "10",
                ["point|Order"] = "1",
                ["point|Name"] = "Osa1",
                ["run|ScanNumber"] = "1",
                ["run|ActionIndex"] = "1"
            },
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["common|BarId"] = "B240317-08",
                ["common|BarName"] = "Bar08",
                ["common|Product"] = "PX-25G",
                ["common|Batch"] = "LOT2403A",
                ["common|Wafer"] = "W23/119",
                ["common|Tester"] = "Operator1",
                ["common|TestStartTime"] = "2026-12-09 14:02:10",
                ["common|TestEndTime"] = "2026-12-09 14:05:30",
                ["common|ExportTime"] = exportTime,
                ["common|ModelName"] = "DFB-1310",
                ["common|ModelCode"] = "M1310",
                ["common|SoftwareVersion"] = "2.4.1",
                ["station|Name"] = "常温工位",
                ["station|Prefix"] = "N",
                ["chip|ChipNumber"] = "2",
                ["chip|SlotNumber"] = "1",
                ["point|Index"] = "20",
                ["point|Order"] = "2",
                ["point|Name"] = "Osa2",
                ["run|ScanNumber"] = "1",
                ["run|ActionIndex"] = "1"
            },
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["common|BarId"] = "B240318-01",
                ["common|BarName"] = "Bar01",
                ["common|Product"] = "PX-50G",
                ["common|Batch"] = "LOT2403B",
                ["common|Wafer"] = "",
                ["common|Tester"] = "Operator2",
                ["common|TestStartTime"] = "2026-12-10 08:30:00",
                ["common|TestEndTime"] = "2026-12-10 08:33:12",
                ["common|ExportTime"] = exportTime,
                ["common|ModelName"] = "DFB-1550",
                ["common|ModelCode"] = "M1550",
                ["common|SoftwareVersion"] = "2.4.1",
                ["station|Name"] = "高温工位",
                ["station|Prefix"] = "H",
                ["chip|ChipNumber"] = "3",
                ["chip|SlotNumber"] = "2",
                ["point|Index"] = "30",
                ["point|Order"] = "3",
                ["point|Name"] = "Osa3",
                ["run|ScanNumber"] = "2",
                ["run|ActionIndex"] = "2"
            }
        ];
    }

    private sealed class TreeDirNode(string name)
    {
        public string Name { get; } = name;
        public Dictionary<string, TreeDirNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<TreeFileNode> Files { get; } = [];
    }

    private sealed class TreeFileNode(string name, List<int> sampleIndices, bool overwriteWarn)
    {
        public string Name { get; } = name;
        public List<int> SampleIndices { get; } = sampleIndices;
        public bool OverwriteWarn { get; set; } = overwriteWarn;
    }
}
