param(
    [Parameter(Mandatory=$true)][string]$TmlDirectory,
    [Parameter(Mandatory=$true)][string]$ArtifactDirectory,
    [switch]$Variant
)
$ErrorActionPreference='Stop'
$TmlDirectory=[IO.Path]::GetFullPath($TmlDirectory)
$root=Split-Path $PSScriptRoot -Parent
$run=Join-Path ([IO.Path]::GetFullPath($ArtifactDirectory)) ((Get-Date -Format 'yyyyMMdd-HHmmss-fff')+$(if($Variant){'-variant'}else{'-normal'}))
New-Item -ItemType Directory "$run\Mods","$run\Worlds","$run\ModSources" -Force | Out-Null
New-Item -ItemType Junction -Path "$run\ModSources\madake1" -Target $root | Out-Null
New-Item -ItemType Junction -Path "$run\ModSources\QuestRuntimeProbe" -Target "$root\tests\RuntimeProbe" | Out-Null
$definition=Join-Path $root 'Data\Quests\Side\traveler-supplies.json'
$original=[IO.File]::ReadAllBytes($definition)
$previousPath=$env:PATH
$process=$null
function Checked([string]$exe,[string[]]$arguments){ & $exe @arguments; if($LASTEXITCODE -ne 0){throw "Command failed ($LASTEXITCODE): $exe"} }
Push-Location $root
try {
    Checked 'dotnet' @('msbuild','madake1.csproj','-restore','-target:Compile',"-p:TmlTargetsPath=$TmlDirectory/tMLMod.targets",'-nologo')
    Checked 'dotnet' @('msbuild','tests/RuntimeProbe/QuestRuntimeProbe.csproj','-restore','-target:Compile',"-p:TmlTargetsPath=$TmlDirectory/tMLMod.targets",'-nologo')
    if($Variant){
        $config=Get-Content $definition -Raw|ConvertFrom-Json
        $config.objectives[0].count=20
        $config.rewards[0].item='madake1/YuanShi'
        $config|ConvertTo-Json -Depth 32|Set-Content $definition -Encoding utf8
    }
    Push-Location $TmlDirectory
    try {
        $env:PATH="$TmlDirectory\Libraries\Native\Windows;$previousPath"
        $runtime=Join-Path $TmlDirectory 'dotnet/dotnet.exe'
        Checked $runtime @('tModLoader.dll','-server','-build',"$run\ModSources\madake1",'-eac',"$root\obj\Debug\net8.0\madake1.dll",'-tmlsavedirectory',$run)
        Checked $runtime @('tModLoader.dll','-server','-build',"$run\ModSources\QuestRuntimeProbe",'-eac',"$root\tests\RuntimeProbe\obj\Debug\net8.0\QuestRuntimeProbe.dll",'-tmlsavedirectory',$run)
        Copy-Item "$root\Maps\Madake_Adventure.wld" "$run\Worlds\Runtime.wld"
        '["madake1","QuestRuntimeProbe"]'|Set-Content "$run\Mods\enabled.json"
        $info=[Diagnostics.ProcessStartInfo]::new($runtime)
        $info.WorkingDirectory=$TmlDirectory
        foreach($argument in @('tModLoader.dll','-server','-nosteam','-world',"$run\Worlds\Runtime.wld",'-tmlsavedirectory',$run,'-port','7793','-maxplayers','8')){$info.ArgumentList.Add($argument)}
        $info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardInput=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
        $process=[Diagnostics.Process]::Start($info)
        $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
        $deadline=[DateTime]::UtcNow.AddSeconds(60)
        while(-not(Test-Path "$run\probe-result.txt") -and -not $process.HasExited -and [DateTime]::UtcNow -lt $deadline){Start-Sleep -Milliseconds 200}
        if(-not(Test-Path "$run\probe-result.txt")){throw "Runtime probe did not finish: $run"}
        $result=Get-Content "$run\probe-result.txt" -Raw
        $process.StandardInput.WriteLine('exit')
        if(-not $process.WaitForExit(10000)){$process.Kill($true);$process.WaitForExit()}
        [IO.File]::WriteAllText("$run\stdout.log",$stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText("$run\stderr.log",$stderr.GetAwaiter().GetResult())
        Write-Output $result
        if(-not $result.StartsWith('PASS:')){throw "Runtime probe failed: $run"}
        Write-Output "Artifacts: $run"
    } finally {Pop-Location}
} finally {
    if($process -and -not $process.HasExited){$process.Kill($true)}
    [IO.File]::WriteAllBytes($definition,$original)
    $env:PATH=$previousPath
    Pop-Location
}
