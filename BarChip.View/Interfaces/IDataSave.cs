namespace BarChip.View.Interfaces;

public interface IDataSave
{
   /// <summary>
   /// 保存信息到本地
   /// </summary>
   /// <returns>保存信息到本地是否成功。</returns>
   Task<bool> SaveAsync();
}