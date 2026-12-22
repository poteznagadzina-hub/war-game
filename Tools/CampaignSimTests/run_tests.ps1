param(
    [string]$WorkspaceRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
)

$ErrorActionPreference = "Stop"

$cscCandidates = @(
    "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe",
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw "Roslyn csc.exe not found in VS 2022 locations."
}

$netCoreDir = "C:\Program Files\dotnet\shared\Microsoft.NETCore.App\9.0.2"
if (-not (Test-Path $netCoreDir)) {
    throw ".NET 9.0.2 runtime directory not found at $netCoreDir"
}

$binDir = Join-Path $PSScriptRoot "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null
$outDll = Join-Path $binDir "CampaignSimTests.dll"

# Collect test harness files + pure-C# production files
$sources = New-Object System.Collections.Generic.List[string]
Get-ChildItem -Path $PSScriptRoot -Filter "*.cs" | ForEach-Object { $sources.Add($_.FullName) }

# Collect all headless-safe production scripts under Assets\Scripts\Sim (mirrors WarGame.Sim.asmdef)
$simDir = Join-Path $WorkspaceRoot "Assets\Scripts\Sim"
if (Test-Path $simDir) {
    Get-ChildItem -Path $simDir -Filter "*.cs" -Recurse | Sort-Object FullName | ForEach-Object { $sources.Add($_.FullName) }
} else {
    throw "Simulation directory not found at $simDir"
}

# Build .NET 9 runtime reference list (skip native DLLs)
$refDlls = Get-ChildItem -Path $netCoreDir -Filter "*.dll" | Where-Object {
    $_.Name -notmatch "Native|clrgc|clrjit|coreclr|hostpolicy|mscordaccore|mscordbi|mscorrc|dbgshim|System\.Private\.DataContractSerialization" -and
    $_.Name -match "^(System\.|mscorlib\.dll|netstandard\.dll|Microsoft\.CSharp\.dll)"
}

$rspFile = Join-Path $binDir "compile.rsp"
$rspLines = New-Object System.Collections.Generic.List[string]
$rspLines.Add("-target:exe")
$rspLines.Add("-out:`"$outDll`"")
$rspLines.Add("-langversion:9.0")
$rspLines.Add("-nostdlib+")
$rspLines.Add("-define:HEADLESS_CAMPAIGN_TESTS;UNITY_5_3_OR_NEWER")
$rspLines.Add("-nowarn:0169,1701,1702")

foreach ($r in $refDlls) {
    $rspLines.Add("-r:`"$($r.FullName)`"")
}
foreach ($s in $sources) {
    $rspLines.Add("`"$s`"")
}

Set-Content -Path $rspFile -Value $rspLines -Encoding UTF8

Write-Host "[CampaignSimTests] Compiling $($sources.Count) C# files with Roslyn ($csc)..."
& $csc -nologo -noconfig "@$rspFile"
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Copy-Item -Path (Join-Path $PSScriptRoot "CampaignSimTests.runtimeconfig.json") -Destination (Join-Path $binDir "CampaignSimTests.runtimeconfig.json") -Force

Write-Host "[CampaignSimTests] Running headless test suite..."
& dotnet $outDll $WorkspaceRoot
exit $LASTEXITCODE
