# 在 Windows 上產出 x64 單一執行檔。用法：.\build.ps1 [-Target windows|linux|all]
param([ValidateSet("windows", "linux", "all")] [string]$Target = "all")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$common = @("-c", "Release", "--self-contained", "true", "-p:PublishSingleFile=true",
            "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:EnableCompressionInSingleFile=true", "-p:DebugType=none")

dotnet test Tests/CoolSleep.Shared.Tests --nologo -v quiet
if ($LASTEXITCODE) { exit $LASTEXITCODE }

if ($Target -in "all", "windows") {
    Remove-Item -Recurse -Force dist/windows-x64 -ErrorAction SilentlyContinue
    dotnet publish Windows/CoolSleep.Windows.csproj -r win-x64 @common -o dist/windows-x64
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
if ($Target -in "all", "linux") {
    Remove-Item -Recurse -Force dist/linux-x64 -ErrorAction SilentlyContinue
    dotnet publish Linux/CoolSleep.Linux.csproj -r linux-x64 @common -o dist/linux-x64
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
Get-ChildItem dist -Recurse -File | Format-Table FullName, Length
