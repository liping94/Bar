namespace BarChip.Core.Models;

public sealed class ActionResult
{
   public bool IsSuccess { get; init; }
   public string? Code { get; init; }
   public string? Message { get; init; }
   public bool StopFlow { get; init; }
   public Exception? Exception { get; init; }

   public static ActionResult Ok(string? message = null) => new()
   {
      IsSuccess = true,
      Message = message
   };

   public static ActionResult Stop(string message) => new()
   {
      IsSuccess = true,
      StopFlow = true,
      Message = message
   };

   public static ActionResult Fail(string message, string? code = null, Exception? exception = null) => new()
   {
      IsSuccess = false,
      Code = code,
      Message = message,
      Exception = exception
   };
}


