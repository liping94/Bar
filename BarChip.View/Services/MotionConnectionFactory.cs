using BarChip.View.Models;
using TcpCommunication;

namespace BarChip.View.Services;

public interface IMotionConnectionFactory
{
   ITcpCommunicationClient Create(HardwareInfo configuration);
}

public sealed class MotionConnectionFactory : IMotionConnectionFactory
{
   public ITcpCommunicationClient Create(HardwareInfo configuration)
   {
      var error = configuration.Validate();
      if (error.Length > 0) throw new ArgumentException(error);
      if (configuration.Kind != HardwareKind.MotionController) throw new ArgumentException("需要运动控制设备配置。");
      return new TcpCommunicationClient(configuration.Lan.IpAddress.Trim(), int.Parse(configuration.Lan.Port),
         new TcpCommunicationOptions { DefaultTimeout = TimeSpan.FromMilliseconds(int.Parse(configuration.Timeout)) });
   }
}
