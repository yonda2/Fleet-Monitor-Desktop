param([Parameter(Mandatory = $true)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') { throw 'Use a numeric version such as 1.3.0' }
$parsedVersion = [version]($Version + '.0')
$fullVersion = $parsedVersion.ToString(4)
foreach ($relative in @('fleet-v1\src\AssemblyInfo.cs','installer\Setup.cs')) {
    $path = Join-Path $PSScriptRoot $relative
    $text = [System.IO.File]::ReadAllText($path)
    if ([regex]::Matches($text,'Assembly(?:File)?Version\("[\d.]+"\)').Count -ne 2) { throw ('Unexpected version declarations in ' + $relative) }
    $text = [regex]::Replace($text,'(Assembly(?:File)?Version\(")[\d.]+("\))',('${1}' + $fullVersion + '${2}'))
    [System.IO.File]::WriteAllText($path,$text,(New-Object System.Text.UTF8Encoding($false)))
}
$manifest = Join-Path $PSScriptRoot 'installer\setup.manifest'
$text = [System.IO.File]::ReadAllText($manifest)
$text = [regex]::Replace($text,'(<assemblyIdentity version=")[\d.]+(" name="FleetMonitor.Setup")',('${1}' + $fullVersion + '${2}'))
[System.IO.File]::WriteAllText($manifest,$text,(New-Object System.Text.UTF8Encoding($false)))
foreach ($item in @(@('fleet-v1\src\MainWindow.xaml','VERSION [\d.]+ · WINDOWS',('VERSION ' + $parsedVersion.ToString(2) + ' · WINDOWS')),@('installer\SetupWindow.xaml','SETUP [\d.]+',('SETUP ' + $parsedVersion.ToString(2))))) {
    $path = Join-Path $PSScriptRoot $item[0]
    $text = [regex]::Replace([System.IO.File]::ReadAllText($path),$item[1],$item[2])
    [System.IO.File]::WriteAllText($path,$text,(New-Object System.Text.UTF8Encoding($false)))
}
Write-Output ('Version set to ' + $Version)
foreach ($relative in @('installer\README.txt','installer\INSTALLER-START-HERE-RU.txt')) {
    $path = Join-Path $PSScriptRoot $relative
    $text = [System.IO.File]::ReadAllText($path)
    $text = [regex]::Replace($text,'FleetMonitor-Setup-\d+\.\d+\.\d+\.exe',('FleetMonitor-Setup-' + $Version + '.exe'))
    $text = [regex]::Replace($text,'((?:FLEET CONNECTIVITY MONITOR|Fleet Connectivity Monitor) )[\d.]+',('${1}' + $parsedVersion.ToString(2)))
    [System.IO.File]::WriteAllText($path,$text,(New-Object System.Text.UTF8Encoding($false)))
}
