# WinApi

面向 `net6.0` 的 Windows API 声明生成项目，使用 `Microsoft.Windows.CsWin32` 0.3.321，允许生成代码所需的 unsafe 访问。

在 [NativeMethods.txt](NativeMethods.txt) 中声明需要生成的 API 名称，通过 `Windows.Win32.PInvoke` 调用生成方法。现有调用包含 [IniFile](../FileOperation/IniFile.cs) 中的 Windows INI API，以及[屏幕取色](../BarChip.Share/Uc/ScreenColorPicker.cs)中的坐标和像素访问。API 声明由构建生成，调用方负责与平台资源对应的释放。

构建：`dotnet build WinApi/WinApi.csproj`。项目整体依赖关系见 [软件结构图](../SOFTWARE_ARCHITECTURE.md)。
