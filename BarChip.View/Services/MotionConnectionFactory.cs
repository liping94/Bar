using BarChip.View.Models;
using TcpCommunication;

namespace BarChip.View.Services;

public interface IMotionConnectionFactory
{
   /// <summary>
   /// 根据输入配置创建实例。
   /// </summary>
   /// <param name="configuration">配置信息。</param>
   /// <returns>运动控制通信客户端。</returns>
   ITcpCommunicationClient Create(HardwareInfo configuration);
}

public sealed class MotionConnectionFactory : IMotionConnectionFactory
{
   /// <summary>
   /// 根据输入配置创建实例。
   /// </summary>
   /// <param name="configuration">配置信息。</param>
   /// <returns>运动控制通信客户端。</returns>
   public ITcpCommunicationClient Create(HardwareInfo configuration)
   {
      var error = configuration.Validate();
      if (error.Length > 0) throw new ArgumentException(error);
      if (configuration.Kind != HardwareKind.MotionController) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiMotionControlDeviceConfigurationIsRequired"));
      return new TcpCommunicationClient(configuration.Lan.IpAddress.Trim(), int.Parse(configuration.Lan.Port),
         new TcpCommunicationOptions { DefaultTimeout = TimeSpan.FromMilliseconds(int.Parse(configuration.Timeout)) });
   }
}
