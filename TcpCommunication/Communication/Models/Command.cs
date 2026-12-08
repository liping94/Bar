namespace TcpCommunication.Communication.Models;

public record Command<T> where T : ParamData
{
   /// <summary>
   /// 命令名称
   /// </summary>
   public string? CommandName { get; set; } = "";
   /// <summary>
   /// 状态码
   /// </summary>
   public int? Code { get; set; }

   public string? Info { get; set; }


   public T? Data { get; set; }
}