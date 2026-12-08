$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$destination = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force -Path $destination | Out-Null
$references = @('System.dll','System.Core.dll','System.Xaml.dll','System.Net.Http.dll','System.Web.Extensions.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')
$compilerArgs = @('/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output',('/out:' + (Join-Path $destination 'FleetMonitor.exe')))
foreach ($reference in $references) { $compilerArgs += '/reference:' + (Join-Path $framework $reference) }
$compilerArgs += '/resource:' + (Join-Path $PSScriptRoot 'src\MainWindow.xaml') + ',FleetMonitor.MainWindow.xaml'
$compilerArgs += '/win32icon:' + (Join-Path $PSScriptRoot 'src\FleetMonitor.ico')
$compilerArgs += @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName })
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\FleetMonitor.exe.config') -Destination $destination -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'UpdateSource.json') -Destination $destination -Force
Write-Output (Join-Path $destination 'FleetMonitor.exe')
