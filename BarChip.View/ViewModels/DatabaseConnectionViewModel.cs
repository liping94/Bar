using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using System.Data.Common;
using System.Globalization;
using BarChip.Data.Abstractions;
using BarChip.Language;
using Newtonsoft.Json.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BarChip.View.ViewModels;

/// <summary>一个固定名称、固定类型的数据库配置编辑组。</summary>
public sealed class DatabaseConnectionViewModel : BarChip.Share.Localization.LocalizedObservableValidator
{
    private readonly JObject _source;
    private readonly string _originalString;
    private readonly string _originalTimeout;
    private string _connectionString;
    private string _timeout;
    private string _errorKey = "";
    private readonly bool _isNew;
    private bool _validationRequested, _isAdvancedExpanded;
    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["File"] = new[] { "Data Source", "DataSource", "Filename" }, ["LiteFile"] = new[] { "Filename" },
        ["Mode"] = new[] { "Connection" }, ["Server"] = new[] { "Server", "Data Source", "Address", "Addr", "Network Address" },
        ["Database"] = new[] { "Database", "Initial Catalog" }, ["Auth"] = new[] { "Integrated Security", "Trusted_Connection" },
        ["User"] = new[] { "User Id", "UID", "User" }, ["Password"] = new[] { "Password", "PWD" },
        ["Encrypt"] = new[] { "Encrypt" }, ["Source"] = new[] { "Data Source" }
    };

    /// <summary>从原配置创建编辑副本；构造过程中不改变原值。</summary>
    /// <param name="name">原连接名称。</param>
    /// <param name="source">原连接 JSON。</param>
    public DatabaseConnectionViewModel(string name, JObject source, bool isNew = false)
    {
        Name = name; _source = (JObject)source.DeepClone();
        _isNew = isNew;
        Provider = Enum.Parse<DatabaseProvider>((string)source.GetValue("Provider", StringComparison.OrdinalIgnoreCase)!, true);
        _connectionString = _originalString = (string)source.GetValue("ConnectionString", StringComparison.OrdinalIgnoreCase)!;
        _timeout = _originalTimeout = source.GetValue("CommandTimeoutSeconds", StringComparison.OrdinalIgnoreCase)?.ToString() ?? "30";
        RefreshParameters();
    }

    /// <summary>原连接名称，只读。</summary>
    public string Name { get; }
    /// <summary>原数据库类型，只读。</summary>
    public DatabaseProvider Provider { get; }
    /// <summary>用于组标题的类型名称。</summary>
    public string ProviderName => Provider == DatabaseProvider.SqlServer ? "SQL Server" : Provider.ToString();
    public bool IsLocal => Provider is DatabaseProvider.SQLite or DatabaseProvider.LiteDB;
    public bool IsAdvancedExpanded { get => _isAdvancedExpanded; set => SetProperty(ref _isAdvancedExpanded, value); }
    public string StatusKey => IsDirty ? "DbModifiedShort" : "DbConfigured";
    /// <summary>只展示地址或文件名，列表摘要不包含用户名、密码或完整连接字符串。</summary>
    public string Endpoint
    {
        get
        {
            try
            {
                var builder = new DbConnectionStringBuilder { ConnectionString = ConnectionString };
                var value = Read(builder, Provider switch { DatabaseProvider.SQLite => "File", DatabaseProvider.LiteDB => "LiteFile", DatabaseProvider.SqlServer => "Server", _ => "Source" });
                return IsLocal ? System.IO.Path.GetFileName(value.Replace('/', '\\')) : Provider == DatabaseProvider.Oracle && value.TrimStart().StartsWith('(') ? "Oracle" : value;
            }
            catch (ArgumentException) { return ""; }
        }
    }
    /// <summary>实际使用 SQL 命令超时的数据库类型。</summary>
    public bool HasCommandTimeout => Provider != DatabaseProvider.LiteDB;
    /// <summary>表单中的可编辑参数。</summary>
    public ObservableCollection<DatabaseParameterViewModel> Parameters { get; } = new();
    /// <summary>通知页面重新计算保存状态。</summary>
    public event EventHandler? Changed;
    /// <summary>是否修改了本组配置。</summary>
    public bool IsDirty => _isNew || ConnectionString != _originalString || TimeoutSeconds != _originalTimeout;
    /// <summary>连接字符串是否可以由表单编辑。</summary>
    public bool CanEditParameters => string.IsNullOrEmpty(ErrorKey);
    /// <summary>本组连接串解析错误的资源键。</summary>
    public string ErrorKey { get => _errorKey; private set { SetProperty(ref _errorKey, value); OnPropertyChanged(nameof(CanEditParameters)); } }
    /// <summary>高级连接字符串；错误输入保留，供用户修复。</summary>
    [Required(ErrorMessageResourceType = typeof(DatabaseValidationMessages), ErrorMessageResourceName = nameof(DatabaseValidationMessages.Required))]
    [CustomValidation(typeof(DatabaseValidationRules), nameof(DatabaseValidationRules.ConnectionString))]
    public string ConnectionString
    {
        get => _connectionString;
        set { if (SetProperty(ref _connectionString, value ?? "", true)) { _validationRequested = true; RefreshParameters(); NotifyEdited(); } }
    }
    /// <summary>字符串输入保留空值和非法输入，由保存校验明确提示。</summary>
    [Required(ErrorMessageResourceType = typeof(DatabaseValidationMessages), ErrorMessageResourceName = nameof(DatabaseValidationMessages.Required))]
    [CustomValidation(typeof(DatabaseValidationRules), nameof(DatabaseValidationRules.Timeout))]
    public string TimeoutSeconds
    {
        get => _timeout;
        set { if (SetProperty(ref _timeout, value ?? "", true)) NotifyEdited(); }
    }

    /// <summary>保存时验证所有字段，隐藏在其它连接和高级区域的错误也不能漏过。</summary>
    public bool ValidateForSave()
    {
        _validationRequested = true;
        ValidateProperty(ConnectionString, nameof(ConnectionString));
        if (HasCommandTimeout) ValidateProperty(TimeoutSeconds, nameof(TimeoutSeconds));
        foreach (var parameter in Parameters) parameter.Validate();
        if (HasErrors) IsAdvancedExpanded = true;
        return !HasErrors && Parameters.All(p => !p.HasErrors);
    }

    /// <summary>新连接先进入草稿；服务器与凭据留空，避免把示例地址当成真实配置。</summary>
    public static DatabaseConnectionViewModel Create(DatabaseProvider provider, string name)
    {
        var builder = new DbConnectionStringBuilder();
        var filename = string.Concat(name.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        switch (provider)
        {
            case DatabaseProvider.SQLite: builder["Data Source"] = $@"%LOCALAPPDATA%\Pss\Storage\{filename}.db"; break;
            case DatabaseProvider.LiteDB: builder["Filename"] = $@"%LOCALAPPDATA%\Pss\Storage\{filename}.litedb"; builder["Connection"] = "Direct"; break;
            case DatabaseProvider.SqlServer: builder["Server"] = ""; builder["Database"] = ""; builder["Integrated Security"] = true; builder["Encrypt"] = true; break;
            case DatabaseProvider.Oracle: builder["Data Source"] = ""; builder["User Id"] = ""; builder["Password"] = ""; break;
            default: throw new ArgumentOutOfRangeException(nameof(provider));
        }
        return new(name, new JObject { ["Provider"] = provider.ToString(), ["ConnectionString"] = builder.ConnectionString }, isNew: true);
    }

    /// <summary>生成原结构副本，只更新用户编辑过的参数。</summary>
    /// <returns>保留原字段大小写和省略状态的连接配置。</returns>
    public JObject Build()
    {
        if (!ValidateForSave()) throw new DatabaseConfigurationException(LangService.Instance.GetValue("DbFixErrors"));
        var result = (JObject)_source.DeepClone();
        result.Property("ConnectionString", StringComparison.OrdinalIgnoreCase)!.Value = ConnectionString;
        if (HasCommandTimeout && TimeoutSeconds != _originalTimeout)
        {
            if (!int.TryParse(TimeoutSeconds, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
                throw new DatabaseConfigurationException(Name + ": " + LangService.Instance.GetValue("DbInvalidTimeout"));
            var property = result.Property("CommandTimeoutSeconds", StringComparison.OrdinalIgnoreCase);
            if (property is null) result.Add("CommandTimeoutSeconds", seconds); else property.Value = seconds;
        }
        return result;
    }

    private static string Read(DbConnectionStringBuilder builder, string key) => Aliases[key]
        .Select(name => builder.TryGetValue(name, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null)
        .FirstOrDefault(value => value is not null) ?? "";

    /// <summary>编辑一个字段时移除同义键，使用 .NET 连接串生成器处理分号、引号与密码。</summary>
    private static void Write(DbConnectionStringBuilder builder, string key, string value)
    {
        var canonical = Aliases[key].First();
        foreach (var alias in Aliases[key]) builder.Remove(alias);
        if (!string.IsNullOrEmpty(value)) builder[canonical] = value;
    }

    private void RefreshParameters()
    {
        DbConnectionStringBuilder builder;
        try { builder = new() { ConnectionString = ConnectionString }; ErrorKey = ""; }
        catch (ArgumentException) { ErrorKey = "DbInvalidString"; return; }
        Parameters.Clear();
        void Add(string key, string label, bool wide = false, bool secret = false, DatabaseParameterOption[]? options = null, string? value = null, bool required = false)
        {
            var text = value ?? Read(builder, key);
            if (options is not null && !options.Any(o => o.Value.Equals(text, StringComparison.OrdinalIgnoreCase)))
                options = options.Append(new(text, "DbCustom", text)).ToArray();
            else if (options is not null) text = options.First(o => o.Value.Equals(text, StringComparison.OrdinalIgnoreCase)).Value;
            DatabaseParameterViewModel field = required
                ? new RequiredDatabaseParameterViewModel(key, label, text, wide, secret, options, UpdateParameter)
                : new DatabaseParameterViewModel(key, label, text, wide, secret, options, UpdateParameter);
            if (_validationRequested) field.Validate();
            Parameters.Add(field);
        }
        if (Provider is DatabaseProvider.SQLite or DatabaseProvider.LiteDB)
        {
            Add(Provider == DatabaseProvider.SQLite ? "File" : "LiteFile", "DbFilePath", true, required: true);
            if (Provider == DatabaseProvider.LiteDB) Add("Mode", "DbAccessMode", options: new[] { new DatabaseParameterOption("", "DbDriverDefault"), new("Direct", "DbDirect"), new("Shared", "DbShared") });
            return;
        }
        if (Provider == DatabaseProvider.SqlServer)
        {
            Add("Server", "DbServer", required: true); Add("Database", "DbDatabaseName", required: true);
            var auth = Read(builder, "Auth");
            var windows = new[] { "true", "yes", "sspi" }.Contains(auth, StringComparer.OrdinalIgnoreCase);
            var known = windows || string.IsNullOrEmpty(auth) || new[] { "false", "no" }.Contains(auth, StringComparer.OrdinalIgnoreCase);
            Add("Auth", "DbAuthentication", options: new[] { new DatabaseParameterOption("Windows", "DbWindowsAuth"), new("Password", "DbPasswordAuth"), new("Custom", "DbCustom") }, value: known ? windows ? "Windows" : "Password" : "Custom");
            Add("Encrypt", "DbEncryption", options: new[] { new DatabaseParameterOption("", "DbDriverDefault"), new("True", "DbEnabled"), new("False", "DbDisabled"), new(BarChip.Language.LangService.Instance.GetValue("DbStrict"), "DbStrict") });
            if (windows) return;
        }
        else Add("Source", "DbSource", true, required: true);
        Add("User", "DbUserName", required: true); Add("Password", "DbPassword", secret: true, required: true);
    }

    private void UpdateParameter(DatabaseParameterViewModel parameter)
    {
        if (!CanEditParameters) return;
        var builder = new DbConnectionStringBuilder { ConnectionString = ConnectionString };
        if (parameter.Key == "Auth")
        {
            if (parameter.Value == "Custom") return;
            Write(builder, "Auth", parameter.Value == "Windows" ? "True" : "False");
            if (parameter.Value == "Windows") { Write(builder, "User", ""); Write(builder, "Password", ""); }
        }
        else Write(builder, parameter.Key, parameter.Value);
        // 表单输入只更新原文，避免每个按键重建输入框而丢失焦点。
        SetProperty(ref _connectionString, builder.ConnectionString, true, nameof(ConnectionString));
        if (parameter.Key == "Auth") RefreshParameters();
        NotifyEdited();
    }

    private void NotifyEdited()
    {
        OnPropertyChanged(nameof(IsDirty)); OnPropertyChanged(nameof(StatusKey)); OnPropertyChanged(nameof(Endpoint));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>数据库表单字段；使用资源键支持页面实时切换语言。</summary>
public class DatabaseParameterViewModel : BarChip.Share.Localization.LocalizedObservableValidator
{
    private readonly Action<DatabaseParameterViewModel> _changed;
    private string _value;
    /// <summary>建立可绑定的文本、密码或选项字段。</summary>
    public DatabaseParameterViewModel(string key, string labelKey, string value, bool wide, bool secret,
        IReadOnlyList<DatabaseParameterOption>? options, Action<DatabaseParameterViewModel> changed)
    { Key = key; LabelKey = labelKey; _value = value; IsWide = wide; IsSecret = secret; Options = options; _changed = changed; }
    public string Key { get; }
    public string LabelKey { get; }
    public bool IsWide { get; }
    public bool IsSecret { get; }
    public virtual bool IsRequired => false;
    public bool IsChoice => Options is not null;
    public IReadOnlyList<DatabaseParameterOption>? Options { get; }
    public virtual string Value { get => _value; set { if (SetProperty(ref _value, value ?? "", true)) _changed(this); } }
    public void Validate() => ValidateAllProperties();
}

/// <summary>必填字段把 Required 直接声明在绑定属性上，星号与验证来自同一个字段类型。</summary>
public sealed class RequiredDatabaseParameterViewModel : DatabaseParameterViewModel
{
    public RequiredDatabaseParameterViewModel(string key, string labelKey, string value, bool wide, bool secret,
        IReadOnlyList<DatabaseParameterOption>? options, Action<DatabaseParameterViewModel> changed)
        : base(key, labelKey, value, wide, secret, options, changed) { }

    public override bool IsRequired => true;
    [Required(ErrorMessageResourceType = typeof(DatabaseValidationMessages), ErrorMessageResourceName = nameof(DatabaseValidationMessages.Required))]
    public override string Value { get => base.Value; set => base.Value = value; }
}

/// <summary>下拉项的持久化值与显示资源。</summary>
public sealed record DatabaseParameterOption(string Value, string LabelKey, string Detail = "");
