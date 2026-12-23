param(
    [string]$UnityProjectRoot = "D:\Unity\Projects\YanyunSJTU"
)

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$agentRoot = Split-Path -Parent $scriptDir

$srcEditor = Join-Path $agentRoot "unity_bridge_cs\Editor"
$dstEditor = Join-Path $UnityProjectRoot "Assets\_Tools\Editor\Forge"

$srcTests = Join-Path $agentRoot "unity_bridge_cs\Tests"
$dstTests = Join-Path $UnityProjectRoot "Assets\Tests\PlayMode\Forge"

New-Item -ItemType Directory -Path $dstEditor -Force | Out-Null
New-Item -ItemType Directory -Path $dstTests -Force | Out-Null

Copy-Item -Path (Join-Path $srcEditor "*.cs") -Destination $dstEditor -Force
if (Test-Path (Join-Path $srcTests "*.cs")) {
    Copy-Item -Path (Join-Path $srcTests "*.cs") -Destination $dstTests -Force
}

Write-Host "[YanyunForge] Synced C# bridge scripts to:"
Write-Host "  Editor -> $dstEditor"
Write-Host "  Tests  -> $dstTests"
