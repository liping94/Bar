using Prism.Mvvm;

namespace BarChip.View.Conditions;


public enum SpecifyType
{
   /// <summary>
   /// 指定功率->电压
   /// </summary>
   EaVm,
   /// <summary>
   /// 指定电压->电流
   /// </summary>
   EaIpd,
   /// <summary>
   /// 指定电压->功率
   /// </summary>
   EaPo
}


public class SpecifyBase : BindableBase
{
   public string? Title { get; set; }  
}