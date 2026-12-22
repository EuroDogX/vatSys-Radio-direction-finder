# Builds the vatSys Radio Direction Finder plugin.
#
# The build is deliberately offline and self contained:
#   * the C# compiler is the Roslyn csc.exe that ships with Visual Studio, and the
#     compiler shipped with the .NET Framework is used as a fallback,
#   * the .NET Framework reference assemblies are taken from the installed runtime
#     (no NuGet restore, no .NET Framework targeting pack required),
#   * vatSys.exe and the SharpDX assemblies are referenced straight out of the vatSys
#     installation named by -VatSysExe,
#   * 0Harmony.dll is NOT part of the repository: put your own copy in lib\0Harmony.dll.
#
# The plugin has no settings, so no configuration file is produced: dist\ is the whole plugin.
#
# Usage (run from the repository root):
#   powershell -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<path to vatSys.exe>"
#   powershell -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<...>" -Configuration Debug
#   powershell -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<...>" -Clean

[CmdletBinding()]
param(
    # Path to the vatSys.exe of the installation to build against. Required.
    [Parameter(Mandatory = $true)]
    [string]$VatSysExe,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    # Optional explicit path to csc.exe.
    [string]$CompilerPath = '',

    # Delete dist\ before building.
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$sourceDir = Join-Path $projectRoot 'src'
# The build output is the folder that gets copied into <vatSys>\bin\Plugins as "rdf".
$outputDir = Join-Path $projectRoot 'dist'
$libDir = Join-Path $projectRoot 'lib'

function Resolve-VatSysDirectory {
    param([string]$ExePath)

    if (-not $ExePath) {
        throw 'Pass -VatSysExe "<path to vatSys.exe>".'
    }

    if (-not (Test-Path $ExePath)) {
        throw "vatSys.exe was not found at '$ExePath'."
    }

    $resolved = (Resolve-Path $ExePath).Path
    if ([System.IO.Path]::GetFileName($resolved) -ne 'vatSys.exe') {
        throw "'$resolved' is not vatSys.exe."
    }

    return (Split-Path -Parent $resolved)
}

# 0Harmony.dll is deliberately not part of this repository (see the README); the developer puts
# a copy in lib\ and the build references and ships that one.
function Resolve-HarmonyAssembly {
    $candidate = Join-Path $libDir '0Harmony.dll'
    if (Test-Path $candidate) { return (Resolve-Path $candidate).Path }

    throw @'
0Harmony.dll was not found. This repository does not ship it.
Put a copy of 0Harmony.dll (Harmony 2.3.x) into the lib folder, then run the build again:
  lib\0Harmony.dll
'@
}

function Find-Compiler {
    param([string]$Explicit)

    if ($Explicit) {
        if (Test-Path $Explicit) { return (Resolve-Path $Explicit).Path }
        throw "csc.exe was not found at '$Explicit'."
    }

    $candidates = New-Object System.Collections.Generic.List[string]

    # Ask the Visual Studio installer first. -prerelease is required for Insiders builds.
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        foreach ($flagSet in @(@('-products', '*', '-prerelease'), @('-products', '*'))) {
            try {
                $installations = & $vswhere @flagSet -property installationPath 2>$null
            }
            catch {
                $installations = $null
            }
            foreach ($installation in $installations) {
                if ($installation) {
                    $candidates.Add((Join-Path $installation 'MSBuild\Current\Bin\Roslyn\csc.exe'))
                }
            }
        }
    }

    # Fall back to a shallow scan of every drive: <drive>\Program Files\Microsoft Visual Studio.
    $visualStudioRoots = New-Object System.Collections.Generic.List[string]
    foreach ($programFiles in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if ($programFiles) { $visualStudioRoots.Add((Join-Path $programFiles 'Microsoft Visual Studio')) }
    }
    try {
        foreach ($drive in (Get-PSDrive -PSProvider FileSystem -ErrorAction SilentlyContinue)) {
            if (-not $drive.Root) { continue }
            $visualStudioRoots.Add((Join-Path $drive.Root 'Program Files\Microsoft Visual Studio'))
            $visualStudioRoots.Add((Join-Path $drive.Root 'Program Files (x86)\Microsoft Visual Studio'))
        }
    }
    catch {
        # ignored: the environment based roots above are usually enough
    }

    foreach ($root in ($visualStudioRoots | Select-Object -Unique)) {
        if (-not $root -or -not (Test-Path $root)) { continue }
        $found = Get-ChildItem $root -Recurse -Filter 'csc.exe' -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -like '*Roslyn*' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($found) { $candidates.Add($found.FullName) }
    }

    $candidates.Add("$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe")

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) { return (Resolve-Path $candidate).Path }
    }

    throw 'Could not locate a C# compiler. Install the Visual Studio C# workload or pass -CompilerPath.'
}

$vatSysDir = Resolve-VatSysDirectory -ExePath $VatSysExe
$compiler = Find-Compiler -Explicit $CompilerPath
$harmony = Resolve-HarmonyAssembly
$frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'

Write-Host "vatSys directory : $vatSysDir"
Write-Host "compiler         : $compiler"
Write-Host "framework        : $frameworkDir"
Write-Host "harmony          : $harmony"
Write-Host "configuration    : $Configuration"

if ($Clean -and (Test-Path $outputDir)) {
    Remove-Item $outputDir -Recurse -Force
    Write-Host "cleaned          : $outputDir"
}

New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

# Dependencies that live next to vatSys.exe.
$vatSysReferences = @(
    (Join-Path $vatSysDir 'vatSys.exe'),
    (Join-Path $vatSysDir 'SharpDX.dll'),
    (Join-Path $vatSysDir 'SharpDX.Direct2D1.dll'),
    (Join-Path $vatSysDir 'SharpDX.Mathematics.dll'),
    (Join-Path $vatSysDir 'Newtonsoft.Json.dll')
)

foreach ($reference in $vatSysReferences) {
    if (-not (Test-Path $reference)) {
        throw "Required reference '$reference' is missing. Point -VatSysExe at a complete vatSys installation."
    }
}

# 0Harmony.dll is referenced from wherever it was found and copied next to the plugin, because
# the plugin needs it at runtime (it is not part of this repository).
$frameworkReferences = @(
    'mscorlib.dll',
    'System.dll',
    'System.Core.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    'System.Xml.dll',
    'System.Runtime.Serialization.dll',
    'System.ComponentModel.Composition.dll'
) | ForEach-Object { Join-Path $frameworkDir $_ }

$sources = Get-ChildItem -Path $sourceDir -Recurse -Filter '*.cs' | Select-Object -ExpandProperty FullName

$arguments = New-Object System.Collections.Generic.List[string]
$arguments.Add('/nologo')
$arguments.Add('/target:library')
$arguments.Add('/platform:x86')
$arguments.Add('/langversion:7.3')
$arguments.Add('/warn:4')
$arguments.Add('/nowarn:1591')
$arguments.Add('/optimize+' )
$arguments.Add('/debug:pdbonly')
$arguments.Add('/pdb:' + (Join-Path $outputDir 'Radio direction finder.pdb'))
$arguments.Add('/out:' + (Join-Path $outputDir 'RadioDirectionFinder.dll'))
# No /doc: the plug-in ships without generated API documentation.
# Keep build machine paths out of the debug information that ships with the plugin.
# /pathmap and /langversion are Roslyn only, so both are dropped when the build falls back
# to the compiler that ships with the .NET Framework.
$isRoslyn = $compiler -like '*Roslyn*'
if (-not $isRoslyn) {
    Write-Host 'Using the .NET Framework compiler (no Roslyn found): /langversion and /pathmap are skipped.'
    $arguments.Remove('/langversion:7.3') | Out-Null
}
else {
    $arguments.Add(('/pathmap:' + $projectRoot + '=.'))
}

foreach ($reference in ($frameworkReferences + $vatSysReferences + @($harmony))) {
    $arguments.Add('/reference:' + $reference)
}

foreach ($source in $sources) {
    $arguments.Add($source)
}

if ($Configuration -eq 'Debug') {
    $arguments.Remove('/optimize+') | Out-Null
    $arguments.Add('/define:DEBUG;TRACE')
    $arguments.Add('/debug:full')
}

Write-Host ''
Write-Host "Compiling $($sources.Count) source file(s)..."

& $compiler $arguments.ToArray()
$exitCode = $LASTEXITCODE

if ($exitCode -ne 0) {
    throw "Compilation failed with exit code $exitCode."
}

# Ship the runtime dependencies next to the plugin.
Copy-Item -Path $harmony -Destination $outputDir -Force

# The plugin is not configurable any more, so no settings or style template is shipped.
# The old rdf-vatsys.json / RDFStyle.json files can be deleted from the plugin directory.

# The redistributed Harmony DLL is MIT licensed; its notice must travel with the binaries.
$notices = Join-Path $projectRoot 'THIRD-PARTY-NOTICES.md'
if (Test-Path $notices) {
    Copy-Item -Path $notices -Destination (Join-Path $outputDir 'THIRD-PARTY-NOTICES.md') -Force
}
$licence = Join-Path $projectRoot 'LICENSE'
if (Test-Path $licence) {
    Copy-Item -Path $licence -Destination (Join-Path $outputDir 'LICENSE') -Force
}
else {
    Write-Warning 'No LICENSE file in the repository root. The GPL requires you to ship the licence text whenever you distribute these binaries.'
}

Write-Host ''
Write-Host "Build succeeded: $outputDir"
Get-ChildItem $outputDir | Select-Object Name, Length | Format-Table -AutoSize
