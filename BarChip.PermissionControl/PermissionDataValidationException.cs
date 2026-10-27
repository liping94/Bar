namespace BarChip.PermissionControl;

/// <summary>
/// 权限数据存在重复、断链、循环引用等结构错误时抛出。
/// </summary>
public sealed class PermissionDataValidationException : Exception
{
   /// <summary>
   /// 使用一次性收集到的全部验证错误创建异常。
   /// </summary>
   /// <param name="errors">校验错误集合。</param>
   public PermissionDataValidationException(IReadOnlyList<string> errors)
      : base($"Permission data is invalid:{Environment.NewLine}{string.Join(Environment.NewLine, errors)}")
   {
      Errors = errors;
   }

   /// <summary>
   /// 具体错误列表，便于配置界面逐项展示或写入日志。
   /// </summary>
   public IReadOnlyList<string> Errors { get; }
}
