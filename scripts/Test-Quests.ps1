param([Parameter(Mandatory = $true)][string]$TmlDirectory)
$ErrorActionPreference = 'Stop'
$TmlDirectory = [IO.Path]::GetFullPath($TmlDirectory)
$root = Split-Path $PSScriptRoot -Parent
$runtime = Join-Path $TmlDirectory 'dotnet/dotnet.exe'
if (-not (Test-Path $runtime)) { $runtime = 'dotnet' }
function Invoke-Checked([string]$Executable, [string[]]$Arguments) {
    & $Executable @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Command failed ($LASTEXITCODE): $Executable" }
}
Push-Location $root
try {
    Invoke-Checked 'dotnet' @('msbuild', 'madake1.csproj', '-restore', '-target:Compile', "-p:TmlTargetsPath=$TmlDirectory/tMLMod.targets", '-nologo')
    Invoke-Checked 'dotnet' @('build', 'tests/QuestProgress/QuestProgress.csproj', '--nologo')
    Invoke-Checked $runtime @('tests/QuestProgress/bin/Debug/net8.0/QuestProgress.dll')
    Invoke-Checked 'dotnet' @('build', 'tests/QuestDefinitions/QuestDefinitions.csproj', '--nologo')
    Invoke-Checked $runtime @('tests/QuestDefinitions/bin/Debug/net8.0/QuestDefinitions.dll', $root)
    Invoke-Checked 'dotnet' @('build', 'tests/QuestPersistence/QuestPersistence.csproj', "-p:TmlDirectory=$TmlDirectory", '--nologo')
    $test = Join-Path $root 'tests/QuestPersistence/bin/Debug/net8.0/QuestPersistence.dll'
    $mod = Join-Path $root 'obj/Debug/net8.0/madake1.dll'
    Push-Location $TmlDirectory
    try {
        Invoke-Checked $runtime @('exec', '--depsfile', 'tModLoader.deps.json', '--runtimeconfig', 'tModLoader.runtimeconfig.json', '--additionalprobingpath', 'Libraries', $test, $TmlDirectory, $mod)
    } finally { Pop-Location }
} finally { Pop-Location }
