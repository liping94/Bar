namespace BarChip.View.Interfaces;

public interface IDataSave
{
   /// <summary>
   /// 保存信息到本地
   /// </summary>
   /// <returns></returns>
   Task<bool> SaveAsync();
}