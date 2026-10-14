namespace Instrument.Models;

public class OutputInfo
{
    public OutputInfo()
    {
        
    }
    public OutputInfo(int code, string message)
    {
        Code = code;
        Message = message;
    }
    public int Code { get; set; } = 0;

    public string? Message { get; set; }
}