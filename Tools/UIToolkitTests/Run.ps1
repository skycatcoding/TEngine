param(
    [Parameter(Mandatory = $true)][string]$Editor,
    [switch]$Player,
    [string]$Output
)
$ErrorActionPreference = 'Stop'
$Editor = (Resolve-Path -LiteralPath $Editor).Path
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$source = Join-Path $root 'UnityProject'
if (!$Output) {
    $Output = Join-Path (Split-Path $root) ('TEngine-UI-Test-' + [Guid]::NewGuid().ToString('N'))
}
$Output = [IO.Path]::GetFullPath($Output)
if ((Test-Path -LiteralPath $Output) -or $Output.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw "Select a new output folder outside the repository. $Output"
}
$project = Join-Path $Output 'UnityProject'
New-Item -Path $project -ItemType Directory -Force | Out-Null
Write-Host "Isolated project and logs in $Output"
foreach ($path in 'Assets','Packages','ProjectSettings') {
    Copy-Item -LiteralPath (Join-Path $source $path) -Destination $project -Recurse
}
New-Item -Path (Join-Path $project 'UITestSandbox.flag') -ItemType File | Out-Null
Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*Tests.cs' |
    Copy-Item -Destination (Join-Path $project 'Assets/Editor/UIScriptGenerator')

function Invoke-ToolkitCheck([string]$Name, [string]$Method, [string]$Marker, [switch]$Async) {
    $log = Join-Path $Output "$Name.log"
    $arguments = @('-batchmode','-nographics','-projectPath',('"' + $project + '"'),
        '-executeMethod',("TEngine.Editor.UI." + $Method),'-logFile',('"' + $log + '"'))
    if (!$Async) { $arguments += '-quit' }
    $process = Start-Process -FilePath $Editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $deadline = (Get-Date).AddMinutes(30)
    while (!$process.WaitForExit(2000)) {
        if ((Get-Date) -gt $deadline) { throw "Unity timeout. See $log" }
    }
    if ($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -SimpleMatch $Marker -Quiet) -or
        (Select-String -LiteralPath $log -Pattern '^FAIL |error CS\d+|^Unhandled Exception:|^Crash!!!' -Quiet)) {
        throw "$Name failed. See $log"
    }
    Write-Host "PASS $Name"
}

Invoke-ToolkitCheck 'Auto' 'ToolkitAutoTests.Run' 'PASS G02 no write for style' -Async
Invoke-ToolkitCheck 'Assets' 'ToolkitAssetTests.Run' 'PASS R01 Builder round trip'
Invoke-ToolkitCheck 'Generator' 'ToolkitGeneratorTests.Run' 'PASS GENERATOR ALL'
Invoke-ToolkitCheck 'Play' 'ToolkitPlayTests.Run' 'PASS PLAY ALL' -Async
if (!$Player) {
    Invoke-ToolkitCheck 'Bundles' 'ToolkitBuildTests.Bundles' 'PASS R06 bundles'
    return
}

# All player-specific settings and the self-terminating probe stay in the sandbox.
$settings = Join-Path $project 'ProjectSettings/ProjectSettings.asset'
$yaml = [IO.File]::ReadAllText($settings)
$yaml = [regex]::Replace($yaml, '(?m)^    Standalone: (?![0-9])(?!.*ENABLE_HYBRIDCLR)([A-Z_0-9;]*ENABLE_LOG[A-Z_0-9;]*)\r?$', '    Standalone: $1;ENABLE_HYBRIDCLR')
if ($yaml -notmatch '(?m)^    Standalone: .*ENABLE_HYBRIDCLR') { throw 'Standalone symbols do not match this project.' }
[IO.File]::WriteAllText($settings, $yaml, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ToolkitPlayerProbe.cs') -Destination (Join-Path $project 'Assets/GameScripts/HotFix/GameLogic/UI/BattleMainUI')
Invoke-ToolkitCheck 'HybridCLR' 'ToolkitBuildTests.Prepare' 'PASS HybridCLR prebuild'
Invoke-ToolkitCheck 'PlayerBuild' 'ToolkitBuildTests.PackageAndPlayer' 'PASS Windows player'
$log = Join-Path $Output 'Client.log'
$client = Start-Process -FilePath (Join-Path $Output 'Player/TEngine.exe') -WindowStyle Hidden -PassThru -ArgumentList @(
    '-batchmode','-screen-fullscreen','0','-screen-width','750','-screen-height','1334','-logFile',('"' + $log + '"'))
if (!$client.WaitForExit(120000) -or $client.ExitCode -ne 0 -or
    !(Select-String -LiteralPath $log -SimpleMatch 'PLAYER PASS all' -Quiet)) { throw "Client failed. See $log" }
Write-Host "PASS HybridCLR client. See $Output"
