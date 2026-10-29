using System.ComponentModel.DataAnnotations;
using BarChip.Data.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;

namespace BarChip.View.ViewModels;

public sealed record DatabaseProviderChoice(DatabaseProvider Provider, string Name, string DescriptionKey, string SuggestedName)
{
    public bool IsLocal => Provider is DatabaseProvider.SQLite or DatabaseProvider.LiteDB;
}

public sealed record DatabaseCreationInfo(DatabaseProvider Provider, string Name);

/// <summary>类型只在新建时选择；连接名称的必填和重名提示由 WPF 验证绑定显示。</summary>
public sealed partial class DatabaseConnectionDialogViewModel : BarChip.Share.Localization.LocalizedObservableValidator, IDialogResultable<DatabaseCreationInfo?>
{
    private HashSet<string> _existingNames = new(StringComparer.OrdinalIgnoreCase);
    private string _connectionName = "";
    private DatabaseProviderChoice? _selectedProvider;

    public static IReadOnlyList<DatabaseProviderChoice> Providers { get; } =
    [
       new DatabaseProviderChoice(DatabaseProvider.SQLite, "SQLite", "DbLocalFile", "LocalSqlite"),
        new(DatabaseProvider.SqlServer, "SQL Server", "DbRelational", "FactorySql"),
        new(DatabaseProvider.Oracle, "Oracle", "DbRelational", "FactoryOracle"),
        new(DatabaseProvider.LiteDB, "LiteDB", "DbLocalDocument", "LocalLite")
    ];

    [Required(ErrorMessageResourceType = typeof(DatabaseValidationMessages), ErrorMessageResourceName = nameof(DatabaseValidationMessages.Required))]
    public DatabaseProviderChoice? SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            var replaceSuggestion = string.IsNullOrWhiteSpace(ConnectionName) || _selectedProvider is not null && ConnectionName == SuggestName(_selectedProvider);
            if (SetProperty(ref _selectedProvider, value, true) && replaceSuggestion && value is not null)
                ConnectionName = SuggestName(value);
        }
    }

    [Required(ErrorMessageResourceType = typeof(DatabaseValidationMessages), ErrorMessageResourceName = nameof(DatabaseValidationMessages.Required))]
    [StringLength(80, ErrorMessageResourceType = typeof(DatabaseValidationMessages), ErrorMessageResourceName = nameof(DatabaseValidationMessages.NameLength))]
    [CustomValidation(typeof(DatabaseValidationRules), nameof(DatabaseValidationRules.UniqueName))]
    public string ConnectionName
    {
        get => _connectionName;
        set => SetProperty(ref _connectionName, value ?? "", true);
    }

    public DatabaseCreationInfo? Result { get; set; }
    public Action? CloseAction { get; set; }

    public void Initialize(IEnumerable<string> existingNames)
    {
        _existingNames = new(existingNames, StringComparer.OrdinalIgnoreCase);
        SelectedProvider = Providers[0];
        ConnectionName = SuggestName(SelectedProvider);
    }

    public bool NameExists(string name) => _existingNames.Contains(name);

    private string SuggestName(DatabaseProviderChoice provider)
    {
        var name = provider.SuggestedName;
        for (var suffix = 2; NameExists(name); suffix++) name = provider.SuggestedName + "_" + suffix;
        return name;
    }

    [RelayCommand]
    private void Confirm()
    {
        ValidateAllProperties();
        if (HasErrors) return;
        Result = new(SelectedProvider!.Provider, ConnectionName.Trim());
        CloseAction?.Invoke();
    }

    [RelayCommand]
    private void Close() { Result = null; CloseAction?.Invoke(); }
}
