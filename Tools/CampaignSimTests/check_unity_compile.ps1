param(
    [string]$WorkspaceRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
)

$ErrorActionPreference = "Stop"

$cscCandidates = @(
    "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe",
    "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw "Roslyn csc.exe not found." }

$outDir = Join-Path $PSScriptRoot "bin\unity_check"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

function Invoke-UnityAssemblyCompile {
    param(
        [string]$CsprojPath,
        [string]$AssemblyName,
        [string[]]$SourceFiles,
        [string[]]$ExtraRefs = @()
    )

    [xml]$proj = Get-Content -Path $CsprojPath

    $definesNode = $proj.SelectSingleNode("//*[local-name()='DefineConstants']")
    $defines = if ($definesNode) { $definesNode.InnerText } else { "UNITY_2022_3_47;UNITY_EDITOR" }

    $refNodes = $proj.SelectNodes("//*[local-name()='Reference']/*[local-name()='HintPath']")
    $refs = New-Object System.Collections.Generic.List[string]
    $seenNames = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)

    foreach ($er in $ExtraRefs) {
        $refs.Add($er)
        [void]$seenNames.Add([System.IO.Path]::GetFileName($er))
    }

    foreach ($rn in $refNodes) {
        $p = $rn.InnerText.Trim()
        if (-not [System.IO.Path]::IsPathRooted($p)) {
            $p = Join-Path $WorkspaceRoot $p
        }
        $fname = [System.IO.Path]::GetFileName($p)
        if ((Test-Path $p) -and -not $seenNames.Contains($fname)) {
            $refs.Add($p)
            [void]$seenNames.Add($fname)
        }
    }

    # Include ProjectReference assemblies compiled in Library\ScriptAssemblies\
    $projRefNodes = $proj.SelectNodes("//*[local-name()='ProjectReference']/*[local-name()='Name']")
    foreach ($pr in $projRefNodes) {
        $asmFile = $pr.InnerText.Trim() + ".dll"
        if ($seenNames.Contains($asmFile)) { continue }
        $p = Join-Path $WorkspaceRoot ("Library\ScriptAssemblies\" + $asmFile)
        if (Test-Path $p) {
            $refs.Add($p)
            [void]$seenNames.Add($asmFile)
        }
    }
    # SDK-style ProjectReference fallback (uses Include="Foo.csproj" when <Name> is omitted)
    $projRefIncNodes = $proj.SelectNodes("//*[local-name()='ProjectReference']")
    foreach ($pri in $projRefIncNodes) {
        $inc = $pri.GetAttribute("Include")
        if ([string]::IsNullOrWhiteSpace($inc)) { continue }
        $asmFile = [System.IO.Path]::GetFileNameWithoutExtension($inc) + ".dll"
        if ($seenNames.Contains($asmFile)) { continue }
        $p = Join-Path $WorkspaceRoot ("Library\ScriptAssemblies\" + $asmFile)
        if (Test-Path $p) {
            $refs.Add($p)
            [void]$seenNames.Add($asmFile)
        }
    }

    $outDll = Join-Path $outDir "$AssemblyName.dll"
    $rspFile = Join-Path $outDir "$AssemblyName.rsp"
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("-target:library")
    $lines.Add("-out:`"$outDll`"")
    $lines.Add("-langversion:9.0")
    $lines.Add("-nostdlib+")
    $lines.Add("-warn:4")
    $lines.Add("-nowarn:0169,1701,1702")
    $lines.Add("-define:$defines")

    foreach ($r in $refs) { $lines.Add("-r:`"$r`"") }
    foreach ($s in $SourceFiles) { $lines.Add("`"$s`"") }

    Set-Content -Path $rspFile -Value $lines -Encoding UTF8
    Write-Host "[UnityCheck] Compiling $AssemblyName ($($SourceFiles.Count) scripts, $($refs.Count) Unity refs)..."
    $output = & $csc -nologo -noconfig "@$rspFile" 2>&1
    $exitCode = $LASTEXITCODE
    if ($output) {
        $output | ForEach-Object { Write-Host $_ }
    }
    if ($exitCode -ne 0) {
        throw "Unity compile check FAILED for $AssemblyName (exit code $exitCode)"
    }
    Write-Host "[UnityCheck] PASS: $AssemblyName compiled cleanly with 0 errors."
    return $outDll
}

$simScripts = Get-ChildItem -Path (Join-Path $WorkspaceRoot "Assets\Scripts\Sim") -Filter "*.cs" -Recurse | Sort-Object FullName | Select-Object -ExpandProperty FullName
$runtimeScripts = Get-ChildItem -Path (Join-Path $WorkspaceRoot "Assets\Scripts\Runtime") -Filter "*.cs" -Recurse | Sort-Object FullName | Select-Object -ExpandProperty FullName
$editorScripts = Get-ChildItem -Path (Join-Path $WorkspaceRoot "Assets\Scripts\Editor") -Filter "*.cs" -Recurse | Sort-Object FullName | Select-Object -ExpandProperty FullName

$simCsproj = Join-Path $WorkspaceRoot "WarGame.Sim.csproj"
$runtimeCsproj = Join-Path $WorkspaceRoot "WarGame.Runtime.csproj"
$editorCsproj = Join-Path $WorkspaceRoot "WarGame.Editor.csproj"
if (-not (Test-Path $simCsproj)) { $simCsproj = Join-Path $WorkspaceRoot "Assembly-CSharp.csproj" }
if (-not (Test-Path $runtimeCsproj)) { $runtimeCsproj = Join-Path $WorkspaceRoot "Assembly-CSharp.csproj" }
if (-not (Test-Path $editorCsproj)) { $editorCsproj = Join-Path $WorkspaceRoot "Assembly-CSharp-Editor.csproj" }

$simDll = Invoke-UnityAssemblyCompile `
    -CsprojPath $simCsproj `
    -AssemblyName "WarGame.Sim" `
    -SourceFiles $simScripts

$runtimeDll = Invoke-UnityAssemblyCompile `
    -CsprojPath $runtimeCsproj `
    -AssemblyName "WarGame.Runtime" `
    -SourceFiles $runtimeScripts `
    -ExtraRefs @($simDll)

if ($editorScripts.Count -gt 0) {
    [void](Invoke-UnityAssemblyCompile `
        -CsprojPath $editorCsproj `
        -AssemblyName "WarGame.Editor" `
        -SourceFiles $editorScripts `
        -ExtraRefs @($simDll, $runtimeDll))
}
