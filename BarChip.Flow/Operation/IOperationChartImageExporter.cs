namespace BarChip.Flow.Operation;

/// <summary>由运行宿主提供离屏绘图和图片编码能力。</summary>
public interface IOperationChartImageExporter
{
   /// <summary>将指定运行图表的曲线快照按给定像素尺寸和格式写入文件。</summary>
   void Save(string chartKey, IReadOnlyList<OperationCurveSeries> curves, string path,
      int width, int height, string format);
}
