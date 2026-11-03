using BarChip.Flow.Metadata;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BarChip.View.Services.Flow;

/// <summary>
/// 只在界面层解析图标，失败不影响 Action 发现及执行。
/// </summary>
public sealed class FlowActionIcon
{
   private static readonly ConditionalWeakTable<FlowActionDescriptor, FlowActionIcon> Cache = new();
   /// <summary>
   /// 矢量图形。
   /// </summary>
   public Geometry? Geometry { get; }
   /// <summary>
   /// 图像资源。
   /// </summary>
   public ImageSource? Image { get; }
   /// <summary>
   /// 警告提示。
   /// </summary>
   public string? Warning { get; }
   /// <summary>
   /// 是否配置了图像。
   /// </summary>
   public bool HasImage => Image is not null;
   /// <summary>
   /// 初始化 FlowActionIcon 实例。
   /// </summary>
   /// <param name="geometry">矢量图形。</param>
   /// <param name="image">图像资源。</param>
   /// <param name="warning">警告提示。</param>
   private FlowActionIcon(Geometry? geometry, ImageSource? image = null, string? warning = null)
   { Geometry = geometry; Image = image; Warning = warning; }

   /// <summary>
   /// 将文本解析为配置或数值。
   /// </summary>
   /// <param name="data">运行数据。</param>
   /// <returns>从几何路径文本解析的图标。</returns>
   private static Geometry Parse(string data)
   {
      var geometry = Geometry.Parse(data);
      if (geometry.Bounds.IsEmpty || geometry.Bounds.Width <= 0 || geometry.Bounds.Height <= 0)
         throw new FormatException(Language.LangService.Instance.GetValue("UiIconPathHasNoVisibleArea"));
      geometry.Freeze();
      return geometry;
   }
   /// <summary>
   /// 通用设备配置。
   /// </summary>
   public static FlowActionIcon Generic { get; } = new(Parse("M2,2 H16 V16 H2 Z M6,6 H12 V12 H6 Z"));
   /// <summary>
   /// 起始值。
   /// </summary>
   public static FlowActionIcon Start { get; } = new(Parse("M4,2 L16,9 4,16 Z"));
   /// <summary>
   /// 结束值。
   /// </summary>
   public static FlowActionIcon End { get; } = new(Parse("M3,3 H15 V15 H3 Z"));
   /// <summary>
   /// 获取指定对象对应的配置。
   /// </summary>
   /// <param name="descriptor">类型或设备的元数据描述。</param>
   /// <returns>动作节点使用的图标信息。</returns>
   public static FlowActionIcon For(FlowActionDescriptor? descriptor) => descriptor is null ? Generic : Cache.GetValue(descriptor, Resolve);

   /// <summary>
   /// 解析指定键对应的对象或路径。
   /// </summary>
   /// <param name="descriptor">类型或设备的元数据描述。</param>
   /// <returns>动作节点使用的图标信息。</returns>
   private static FlowActionIcon Resolve(FlowActionDescriptor descriptor)
   {
      var metadata = descriptor.Metadata;
      try
      {
         if (!string.IsNullOrWhiteSpace(metadata.IconGeometry)) return new(Parse(metadata.IconGeometry));
         if (!string.IsNullOrWhiteSpace(metadata.IconResource))
         {
            using var stream = descriptor.ActionType.Assembly.GetManifestResourceStream(metadata.IconResource)
                ?? throw new FileNotFoundException(Language.LangService.Instance.Format("UiEmbeddedImageNotFound0", metadata.IconResource));
            var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var bitmap = decoder.Frames[0];
            bitmap.Freeze();
            return new(null, bitmap);
         }
         return metadata.Icon switch
         {
            "Clock" => new(Parse("M9,1 A8,8 0 1 1 8.99,1 Z M9,4 V9 H13")),
            "Wait" => new(Parse("M9,1 A8,8 0 1 1 8.99,1 Z M6,5 V13 M12,5 V13")),
            "Publish" => new(Parse("M2,8 H16 M10,2 L16,8 L10,14 M2,3 V13")),
            "Condition" => new(Parse("M9,1 L17,9 L9,17 L1,9 Z M7,6 Q7,3 10,5 Q12,7 9,9 V11 M9,13 V14")),
            "Log" => new(Parse("M3,1 H12 L16,5 V17 H3 Z M12,1 V5 H16 M6,8 H13 M6,11 H13 M6,14 H11")),
            "Liv" => new(Parse("M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M3 12h18")),
            "Osa" => new FlowActionIcon(Parse("M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M3 12h1.5l1-4 1.5 8 1.5-6 1.5 3 1.5-2 1.5 4 1.5-5 1.5 6 1.5-4 1.5 2 1.5-1H21")),
            "Monitor" => new FlowActionIcon(Parse("M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2M5 16c2-6 5-8 8-8s5 3 7 7M16 12l4 3-1 4")),
            "Ea" => new FlowActionIcon(Parse("M1,3 H15 V13 H1 Z M4,6 A1.5,1.5 0 1 1 3.99,6 Z M8,6 A1.5,1.5 0 1 1 7.99,6 Z M12,6 A1.5,1.5 0 1 1 11.99,6 Z M4,10 A1.5,1.5 0 1 1 3.99,10 Z M8,10 A1.5,1.5 0 1 1 7.99,10 Z M12,10 A1.5,1.5 0 1 1 11.99,10 Z")),
            "IrVr" => new FlowActionIcon(Parse("M1,3 H15 V13 H1 Z M3,5 H13 M3,8 H13 M3,11 H13 M7,3 V13")),
            "GradeCharge"=>new FlowActionIcon(Parse("M1,3 H15 V13 H1 Z M4,8 L7,11 L12,5")),
            "CsvExport"=>new FlowActionIcon(Parse("M3,2 H10 L13,5 V14 H3 Z M8,6 V11 M6,9 L8,11 L10,9")),
            "SourceData"=>new FlowActionIcon(Parse("M1,3 H15 V13 H1 Z M3,5 h1.5 v1.5 h-1.5 z M6,6 h1.5 v1.5 h-1.5 z M4,9 h1.5 v1.5 h-1.5 z M7,10 h1.5 v1.5 h-1.5 z M10,8 H13 M11.5,6.5 L13,8 L11.5,9.5")),
            "Action" or "" or null => Generic,
            _ => new(Generic.Geometry, warning: Language.LangService.Instance.Format("UiUnknownBuiltInIcon0UsingTheDefaultIcon", metadata.Icon))
         };
      }
      catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or NotSupportedException or InvalidOperationException)
      { return new(Generic.Geometry, warning: Language.LangService.Instance.Format("UiIconLoadFailedUsingTheDefaultIcon0", Language.LangService.Instance.TranslateMessage(ex.Message))); }
   }
}
