using BarChip.Common.Models;
using BarChip.Share.Localization;

namespace BarChip.View.ViewModels.DataStorage;

/// <summary>数据存储页面自定义文件路径列表中的一行。</summary>
public sealed class FilePathEntryRowViewModel : LocalizedBindableBase
{
    public FilePathEntryRowViewModel(FilePathEntry entry)
    {
        UpdateFrom(entry);
    }

    public string Key
    {
        get;
        private set => SetProperty(ref field, value);
    } = "";

    public string Description
    {
        get;
        private set => SetProperty(ref field, value);
    } = "";

    public FilePathTemplate Template
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
                RaisePropertyChanged(nameof(TemplateSummary));
        }
    } = new();

    public string TemplateSummary
    {
        get
        {
            var segments = Template.Folders.Append(Template.FileName + Template.Extension);
            return string.Join('\\', segments);
        }
    }

    public void UpdateFrom(FilePathEntry entry)
    {
        var normalized = entry.Normalize();
        Key = normalized.Key;
        Description = normalized.Description;
        Template = normalized.Template;
        RaisePropertyChanged(nameof(TemplateSummary));
    }

    public FilePathEntry ToEntry() => new()
    {
        Key = Key,
        Description = Description,
        Template = Template.Normalize()
    };
}
