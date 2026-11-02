namespace BarChip.View.Models.TestModels;

public sealed record ModelDetailGroup(string Key, string Title, IReadOnlyList<SavedModelModule> Items)
{
    [Language.LocalizedProperty] public string Summary => Items.Any(item => item.IsSaved)
        ? Language.LangService.Instance.Format("Ui01Saved", Items.Count(item => item.IsSaved), Items.Count) : Language.LangService.Instance.GetValue("UiNotSavedYet");
    public bool IsInitiallyExpanded => Key == "operation";
}
