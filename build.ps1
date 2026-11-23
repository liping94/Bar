param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$requiredSdk = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'global.json') -Raw | ConvertFrom-Json).sdk.version
$sdkHost = (Get-Command dotnet -ErrorAction Stop).Source
Push-Location $PSScriptRoot
try {
    # 与 VS 2022 使用同一套全局 SDK；SDK 版本和目标运行时是两件事。
    $resolvedSdk = & $sdkHost --version
    if ($LASTEXITCODE -ne 0) { throw "找不到兼容的 .NET SDK $requiredSdk，请安装 global.json 指定的 SDK。应用目标为 .NET 6。" }
    Write-Host "SDK $resolvedSdk / 目标 .NET 6"
    if ($Publish) { & $sdkHost publish 'BarChip.App/BarChip.App.csproj' -c $Configuration -r win-x64 --self-contained false }
    else { & $sdkHost build 'BarChip.sln' -c $Configuration }
    if ($LASTEXITCODE -ne 0) { throw "构建失败，退出码：$LASTEXITCODE" }
}
finally { Pop-Location }
