using System.Collections.ObjectModel;
using System.Windows;
using BarChip.Common.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels.DataStorage;

/// <summary>字段库下拉选项（用于占位符字段替换和格式选择）。</summary>
public sealed record PathOptionItem(string Value, string Label);

/// <summary>字段库中的单个运行时字段项。</summary>
public sealed class PathFieldItemViewModel : BindableBase
{
    public required string Key { get; init; }
    public required string DisplayName { get; set => SetProperty(ref field, value); }
    public required string GroupKey { get; init; }
    public required FilePathFieldValueKind ValueKind { get; init; }
    public string DefaultFormat { get; init; } = "";
}

/// <summary>字段库分组。</summary>
public sealed class PathFieldGroupViewModel : BindableBase
{
    public required string GroupKey { get; init; }
    public required string Title { get; set => SetProperty(ref field, value); }
    public ObservableCollection<PathFieldItemViewModel> Items { get; } = new();
    public bool IsExpanded { get; set => SetProperty(ref field, value); } = true;
}

/// <summary>面包屑中单个层级内部的片段（静态文字或占位符胶囊）。</summary>
public sealed class PathBreadcrumbPieceViewModel
{
    public bool IsToken { get; init; }
    public bool IsText => !IsToken;
    public string Text { get; init; } = "";
    public bool IsUnknown { get; init; }
}

/// <summary>面包屑上的一个层级（文件夹或文件名）。</summary>
public sealed class PathBreadcrumbSegmentViewModel : BindableBase
{
    public int Index { get; init; }
    public bool IsFolder { get; init; }
    public bool IsFileName => !IsFolder;
    public bool IsSelected { get; init; }
    public bool CanDelete => IsFolder && IsSelected;
    public bool HasError { get; init; }
    public bool IsEmpty { get; init; }
    public string ExtensionText { get; init; } = "";
    public bool HasExtension => IsFileName && ExtensionText.Length > 0;
    public string ToolTipText { get; init; } = "";
    public IReadOnlyList<PathBreadcrumbPieceViewModel> Pieces { get; init; } = Array.Empty<PathBreadcrumbPieceViewModel>();
    public bool ShowTrailingInsertGap => IsFolder;
    public int GapInsertIndex => Index + 1;
}

/// <summary>当前层级模板下方展示的可点击片段胶囊。</summary>
public sealed class PathSegmentChipViewModel
{
    public bool IsToken { get; init; }
    public bool IsText => !IsToken;
    public int TokenIndex { get; init; } = -1;
    public string Key { get; init; } = "";
    public string Format { get; init; } = "";
    public string DisplayText { get; init; } = "";
    public bool IsUnknown { get; init; }
    public bool IsActive { get; init; }
}

/// <summary>模拟运行时数据区中单个可编辑字段。</summary>
public sealed class PathSampleFieldViewModel : BindableBase
{
    private readonly Action<string, string> _onChanged;

    public PathSampleFieldViewModel(string key, string label, FilePathFieldValueKind kind, string value, Action<string, string> onChanged)
    {
        Key = key;
        Label = label;
        ValueKind = kind;
        _onChanged = onChanged;
        Value = value;
    }

    public string Key { get; }
    public string Label { get; }
    public FilePathFieldValueKind ValueKind { get; }

    public string Value
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? ""))
                _onChanged(Key, field);
        }
    } = "";
}

/// <summary>解析结果面包屑内的局部文本片段。</summary>
public sealed class PathResolvedFragmentViewModel
{
    public string Text { get; init; } = "";
    public bool IsSubstituted { get; init; }
    public string? ToolTipText { get; init; }
}

/// <summary>解析结果中的面包屑只读项。</summary>
public sealed class PathResolvedCrumbViewModel
{
    public bool IsRoot { get; init; }
    public bool IsFolder { get; init; }
    public bool IsFile { get; init; }
    public bool ShowLeadingSeparator => !IsRoot;
    public string ToolTipText { get; init; } = "";
    public IReadOnlyList<PathResolvedFragmentViewModel> Fragments { get; init; } = Array.Empty<PathResolvedFragmentViewModel>();
}

/// <summary>目录树预览中的节点。</summary>
public sealed class PathTreeNodeViewModel
{
    public int Depth { get; init; }
    public Thickness IndentMargin => new(Depth * 16, 0, 0, 0);
    public bool IsRoot { get; init; }
    public bool IsFolder { get; init; }
    public bool IsFile { get; init; }
    public string Label { get; init; } = "";
    public bool IsActiveSampleFile { get; init; }
    public bool HasOverwriteWarning { get; init; }
    public string ToolTipText { get; init; } = "";
}

/// <summary>常用模板下拉项。</summary>
public sealed record PathPresetItemViewModel(
    string Id,
    string Title,
    string Summary,
    IReadOnlyList<string> Folders,
    string FileName,
    string Extension);
