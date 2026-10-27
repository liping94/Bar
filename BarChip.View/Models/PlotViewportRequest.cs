namespace BarChip.View.Models;
/// <summary>
/// 带序号的图表视口缩放请求。
/// </summary>
/// <param name="Sequence">用于区分连续请求的序号。</param>
/// <param name="Scale">缩放比例。</param>
public sealed record PlotViewportRequest(int Sequence, double Scale);
