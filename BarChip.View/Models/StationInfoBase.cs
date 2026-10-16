using Prism.Mvvm;

namespace BarChip.View.Models;

/// <summary>
/// 工位基本信息的编辑草稿，只包含本弹窗允许修改的字段。
/// </summary>
public class StationInfoBase : BindableBase
{
   /// <summary>
   /// 描述
   /// </summary>
   public string? Description
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 前缀标识
   /// </summary>
   public string? Prefix
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 索引
   /// </summary>
   public int Index
   {
      get;
      set => SetProperty(ref field, value);
   }

}
