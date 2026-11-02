namespace BarChip.View.Models.TestModels;

/// <summary>详情使用独立的只读项，避免浏览型号时改变新建表单的复制选择。</summary>
public sealed record SavedModelModule(string Title, string Description, bool IsSaved)
{
    [Language.LocalizedProperty] public string Status => IsSaved ? Language.LangService.Instance.GetValue("CalSavedSeries") : Language.LangService.Instance.GetValue("DbModifiedShort");
}
