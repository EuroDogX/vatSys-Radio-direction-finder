# Self test for the Radio direction finder plugin.
#
# Compiles selftest\SelfTest.cs and runs it against the built plugin in dist\.
# The test does not load vatSys and does not need a radar screen: it checks the built
# assembly's rules and runs the callsign matching logic on synthetic snapshots.
#
# Usage (from anywhere):
#   powershell -ExecutionPolicy Bypass -File .\selftest\run.ps1
#   powershell -ExecutionPolicy Bypass -File .\selftest\run.ps1 -SkipBuild
#   powershell -ExecutionPolicy Bypass -File .\selftest\run.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"

[CmdletBinding()]
param(
    # Build dist\ first with the repository build script. On by default.
    [switch]$SkipBuild,

    # Passed through to build.ps1 when -SkipBuild is not used.
    [string]$VatSysExe = '',

    # Passed through to build.ps1 when -SkipBuild is not used.
    [string]$CompilerPath = '',

    # Keep the compiled test executable in the temp folder (it is deleted by default).
    [switch]$KeepArtifacts,

    # Also print what the vatSys VSCS reader sees in this process.
    [switch]$Diagnose,

    # Also construct the window (slower, and it creates a real window handle).
    [switch]$Form
)

$ErrorActionPreference = 'Stop'

$selfTestDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectRoot = Split-Path -Parent $selfTestDir
# The test executable is built outside the repository: nothing is written into selftest\.
$outDir = Join-Path ([System.IO.Path]::GetTempPath()) 'rdf-selftest'
$sourceFile = Join-Path $selfTestDir 'SelfTest.cs'
$testExe = Join-Path $outDir 'SelfTest.exe'
$pluginDll = Join-Path (Join-Path $projectRoot 'dist') 'Radio direction finder.dll'

# The plugin references the assembly embedded in vatSys.exe plus the SharpDX assemblies, so the
# test needs the vatSys folder to resolve them. It is taken from -VatSysExe, from the
# VATSYS_EXE environment variable, or from a vatSys folder sitting next to this repository.
function Resolve-VatSysDirectory {
    param([string]$ExePath)

    if ($ExePath -and (Test-Path $ExePath)) {
        return (Split-Path -Parent (Resolve-Path $ExePath).Path)
    }

    if ($env:VATSYS_EXE -and (Test-Path $env:VATSYS_EXE)) {
        return (Split-Path -Parent (Resolve-Path $env:VATSYS_EXE).Path)
    }

    $parent = Split-Path -Parent $projectRoot
    foreach ($candidate in @(
        (Join-Path $parent 'vatSys\bin\vatSys.exe'),
        (Join-Path $parent '..\vatSys\bin\vatSys.exe')
    )) {
        if (Test-Path $candidate) {
            return (Split-Path -Parent (Resolve-Path $candidate).Path)
        }
    }

    return ''
}

function Find-FrameworkCompiler {
    # The plugin is built for x86, so the test has to run as a 32-bit process to be able
    # to load it. The 32-bit .NET Framework compiler lives in Framework (not Framework64).
    $frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework'
    foreach ($version in @('v4.0.30319')) {
        $candidate = Join-Path (Join-Path $frameworkDir $version) 'csc.exe'
        if (Test-Path $candidate) { return $candidate }
    }
    throw "No 32-bit csc.exe found under $frameworkDir."
}

Write-Host ''
Write-Host '=== Radio direction finder : self test ==='
Write-Host "project : $projectRoot"

# ---------------------------------------------------------------- build the plugin

if (-not $SkipBuild) {
    $buildScript = Join-Path $projectRoot 'build.ps1'
    if (-not (Test-Path $buildScript)) {
        throw "build.ps1 not found at $buildScript (use -SkipBuild to test an existing dist\)."
    }

    $buildArgs = @('-ExecutionPolicy', 'Bypass', '-File', $buildScript)
    if ($VatSysExe) { $buildArgs += @('-VatSysExe', $VatSysExe) }
    if ($CompilerPath) { $buildArgs += @('-CompilerPath', $CompilerPath) }

    Write-Host ''
    Write-Host '--- building dist ---'
    & powershell @buildArgs
    if ($LASTEXITCODE -ne 0) {
        throw "The build failed with exit code $LASTEXITCODE; the self test was not run."
    }
}

# ---------------------------------------------------------------- compile the test

if (-not (Test-Path $pluginDll)) {
    throw "The plugin was not found at $pluginDll. Build it first or drop -SkipBuild."
}

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$compiler = Find-FrameworkCompiler
Write-Host ''
Write-Host '--- compiling the self test ---'
Write-Host "compiler: $compiler"

& $compiler '/nologo' '/target:exe' '/platform:x86' '/warn:4' ('/out:' + $testExe) $sourceFile
if ($LASTEXITCODE -ne 0) {
    throw "The self test failed to compile with exit code $LASTEXITCODE."
}

# ---------------------------------------------------------------- run the test

Write-Host ''
Write-Host '--- running the self test ---'

$vatSysDir = Resolve-VatSysDirectory -ExePath $VatSysExe
$testArguments = @($pluginDll)
if ($vatSysDir) {
    $testArguments += $vatSysDir
}
else {
    Write-Warning 'No vatSys installation was found; the checks that need vatSys types will be skipped. Pass -VatSysExe to point at one.'
}
if ($Diagnose) {
    $testArguments += '--diagnose'
}
if ($Form) {
    $testArguments += '--form'
}

& $testExe @testArguments
$testExitCode = $LASTEXITCODE

if (-not $KeepArtifacts) {
    Remove-Item (Join-Path $outDir 'SelfTest.exe') -Force -ErrorAction SilentlyContinue
}

Write-Host ''
if ($testExitCode -eq 0) {
    Write-Host '=== SELF TEST PASSED ===' -ForegroundColor Green
}
else {
    Write-Host "=== SELF TEST FAILED (exit code $testExitCode) ===" -ForegroundColor Red
}

exit $testExitCode
