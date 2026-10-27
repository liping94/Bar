# WinApi

面向 `net6.0` 的 Windows API 声明生成项目，使用 `Microsoft.Windows.CsWin32` 0.3.321，允许生成代码所需的 unsafe 访问。

API 生成输入及编译设置以当前项目文件为准。生成代码由构建工具管理，不应手工修改 `obj` 目录。调用平台 API 的业务代码应放在对应宿主模块，并保持资源句柄生命周期清晰。

构建：`dotnet build WinApi/WinApi.csproj`。项目整体依赖关系见 [软件结构图](../SOFTWARE_ARCHITECTURE.md)。
