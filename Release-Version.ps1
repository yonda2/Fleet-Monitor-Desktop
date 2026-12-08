function Get-FleetReleaseVersion {
    param(
        [Parameter(Mandatory = $true)][string]$BaseVersion,
        [string]$LatestTag,
        [string]$RequestedTag
    )
    $pattern = '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$'
    if ($BaseVersion -notmatch $pattern) { throw 'Invalid source version' }
    $base = [version]$BaseVersion
    $latest = $null
    if (-not [string]::IsNullOrEmpty($LatestTag)) {
        if ($LatestTag -notmatch ('^v' + $pattern.Substring(1))) { throw 'Latest release must use a tag such as v1.3.0' }
        $latest = [version]$LatestTag.Substring(1)
    }
    if (-not [string]::IsNullOrEmpty($RequestedTag)) {
        if ($RequestedTag -notmatch ('^v' + $pattern.Substring(1))) { throw 'Requested tag must look like v1.3.0' }
        $requested = [version]$RequestedTag.Substring(1)
        if ($latest -and $requested -le $latest) { throw 'A release must be newer than the latest published version' }
        return $requested.ToString(3)
    }
    if (-not $latest -or $base -gt $latest) { return $base.ToString(3) }
    if ($latest.Build -eq [int]::MaxValue) { throw 'Patch version exhausted; choose a higher source version' }
    return (New-Object System.Version($latest.Major,$latest.Minor,($latest.Build + 1))).ToString(3)
}
