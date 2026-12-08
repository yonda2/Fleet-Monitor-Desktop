$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\Release-Version.ps1')
$cases = @(
    @{Base='1.2.0';Latest=$null;Tag=$null;Expected='1.2.0'},
    @{Base='1.2.0';Latest='v1.2.0';Tag=$null;Expected='1.2.1'},
    @{Base='1.2.0';Latest='v1.2.9';Tag=$null;Expected='1.2.10'},
    @{Base='2.0.0';Latest='v1.2.9';Tag=$null;Expected='2.0.0'},
    @{Base='1.2.0';Latest='v2.0.0';Tag=$null;Expected='2.0.1'},
    @{Base='1.2.0';Latest='v1.2.9';Tag='v1.3.0';Expected='1.3.0'},
    @{Base='1.2.0';Latest=$null;Tag='v1.2.0';Expected='1.2.0'}
)
$checks = 0
foreach ($case in $cases) {
    $actual = Get-FleetReleaseVersion -BaseVersion $case.Base -LatestTag $case.Latest -RequestedTag $case.Tag
    if ($actual -ne $case.Expected) { throw ('Version mismatch: expected ' + $case.Expected + ', got ' + $actual) }
    $checks++
}
foreach ($case in @(
    @{Base='1.2.0';Latest='v1.2.0';Tag='v1.2.0'},
    @{Base='1.2.0';Latest='v2.0.0';Tag='v1.3.0'},
    @{Base='1.2.0';Latest='v1.2.0-beta';Tag=$null},
    @{Base='01.2.0';Latest=$null;Tag=$null},
    @{Base='1.2.0';Latest=$null;Tag='v1.3.0-preview'}
)) {
    $rejected = $false
    try { Get-FleetReleaseVersion -BaseVersion $case.Base -LatestTag $case.Latest -RequestedTag $case.Tag | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'Invalid or older release was accepted' }
    $checks++
}
Write-Output ('PASS: ' + $checks + ' release version checks')
