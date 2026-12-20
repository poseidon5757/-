param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "..\JumpAssist\JumpAssist.csproj"
$output = Join-Path $PSScriptRoot "publish"

Write-Host "Restoring and publishing JumpAssist..."
dotnet restore $project
dotnet publish $project `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -o $output

Write-Host ""
Write-Host "Build complete: $output\JumpAssist.exe"