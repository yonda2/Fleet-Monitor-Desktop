$ErrorActionPreference = 'Stop'
$appRoot = Join-Path $PSScriptRoot '..\fleet-v1'
& (Join-Path $appRoot 'Build.ps1')
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$buildRoot = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force -Path $buildRoot | Out-Null
$builder = Join-Path $buildRoot 'SeedBuilder.exe'
& $compiler /nologo /target:exe /platform:x64 ('/out:' + $builder) ('/reference:' + (Join-Path $framework 'System.Web.Extensions.dll')) (Join-Path $PSScriptRoot 'SeedBuilder.cs') (Join-Path $appRoot 'src\Core.cs') (Join-Path $appRoot 'src\Domain.cs') (Join-Path $appRoot 'src\Storage.cs')
if ($LASTEXITCODE -ne 0) { throw 'Seed builder compilation failed' }
$initialFleet = Join-Path $appRoot 'build\InitialFleet.json'
$baseline = Join-Path $buildRoot ('baseline-' + [Guid]::NewGuid().ToString('N') + '.db')
& $builder (Join-Path $PSScriptRoot 'Vessels.txt') $initialFleet $baseline
if ($LASTEXITCODE -ne 0) { throw 'Seed generation failed' }
$stage = Join-Path $buildRoot ('payload-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -LiteralPath (Join-Path $appRoot 'build\FleetMonitor.exe'),(Join-Path $appRoot 'build\FleetMonitor.exe.config'),(Join-Path $appRoot 'build\UpdateSource.json'),$initialFleet -Destination $stage
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.txt') -Destination $stage
[System.IO.File]::WriteAllText((Join-Path $stage 'installed.mode'),'FleetConnectivityMonitor:2')
$payload = Join-Path $buildRoot 'Payload.zip'
Compress-Archive -LiteralPath @(Get-ChildItem -LiteralPath $stage -File | ForEach-Object {$_.FullName}) -DestinationPath $payload -Force
$version = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $appRoot 'build\FleetMonitor.exe')).Version.ToString(3)
$output = Join-Path $buildRoot ('FleetMonitor-Setup-' + $version + '.exe')
$compilerArgs = @('/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output',('/out:' + $output))
foreach ($reference in @('System.dll','System.Core.dll','System.Xaml.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')) { $compilerArgs += '/reference:' + (Join-Path $framework $reference) }
$compilerArgs += '/win32icon:' + (Join-Path $appRoot 'src\FleetMonitor.ico')
$compilerArgs += '/win32manifest:' + (Join-Path $PSScriptRoot 'setup.manifest')
$compilerArgs += '/resource:' + $payload + ',FleetSetup.Payload.zip'
$compilerArgs += '/resource:' + (Join-Path $PSScriptRoot 'SetupWindow.xaml') + ',FleetSetup.SetupWindow.xaml'
$compilerArgs += @('Setup.cs','InstallEngine.cs','SetupTests.cs' | ForEach-Object {Join-Path $PSScriptRoot $_})
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'Setup compilation failed' }
Write-Output $output
