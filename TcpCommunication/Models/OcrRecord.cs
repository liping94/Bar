namespace TcpCommunication.Models;

/// <summary>
/// Ocr识别参数
/// </summary>
/// <param name="StationIndex">工位索引</param>
/// <param name="ChipHeight">芯片长度</param>
/// <param name="ChipWidth">芯片宽度</param>
/// <param name="ChipThickness">芯片厚度</param>
/// <param name="FirstChipPixel">首颗识别后移动距离</param>
/// <param name="OcrCount">Ocr识别Chip颗数</param>
public sealed record OcrRecord(int StationIndex,int ChipHeight,int ChipWidth,int ChipThickness,double FirstChipPixel = 0d,int OcrCount = 3);
