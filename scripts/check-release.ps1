# Checks that everything published is on the version in the code: the tag, the GitHub release, the DLL in its zip,
# and the NOMNOM entry. Changes nothing. For an entry that is not merged yet: -Entry dist/TaskBoard.json
param([string]$Entry = 'https://raw.githubusercontent.com/KopterBuzz/NOMNOM/main/modManifests/TaskBoard.json')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Set-Location (Split-Path $PSScriptRoot)
$repo = 'Peregrine7/NO-TaskBoard'
$script:failed = 0
function Test-Same($what, $actual, $expected) {
    if ($actual -eq $expected) { "ok    $what`: $actual" }
    else { $script:failed++; "WRONG $what`: '$actual', expected '$expected'" }
}

$version = ([xml](Get-Content TaskBoard/TaskBoard.csproj -Raw)).SelectSingleNode('//Version').InnerText
"Version in the code: $version"
$remote = @(git ls-remote origin "refs/tags/v$version" "refs/tags/v$version^{}")
if ($LASTEXITCODE -ne 0) { throw 'Could not read the tags on GitHub.' }
# An annotated tag lists its commit last, on the ^{} line.
$commit = if ($remote) { ($remote[-1] -split "`t")[0] } else { $null }
Test-Same 'tag on GitHub' ([bool]$commit) $true
if ($commit) {
    $tagged = ([xml]((git show "${commit}:TaskBoard/TaskBoard.csproj") -join "`n")).SelectSingleNode('//Version').InnerText
    Test-Same 'version in the tagged code' $tagged $version
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "TaskBoard-check-$([Guid]::NewGuid())"
[void](New-Item -ItemType Directory $temp)
try {
    $url = "https://github.com/$repo/releases/download/v$version/TaskBoard.zip"
    Invoke-WebRequest $url -OutFile "$temp/TaskBoard.zip" -UseBasicParsing
    $hash = "sha256:$((Get-FileHash "$temp/TaskBoard.zip" -Algorithm SHA256).Hash.ToLower())"
    Expand-Archive "$temp/TaskBoard.zip" "$temp/zip"
    $stamp = [Diagnostics.FileVersionInfo]::GetVersionInfo("$temp/zip/BepInEx/plugins/TaskBoard/TaskBoard.dll").ProductVersion
    Test-Same 'DLL in the release' $stamp "$version+$commit"

    $json = if ($Entry -like 'https:*') { (Invoke-WebRequest $Entry -UseBasicParsing).Content } else { Get-Content $Entry -Raw }
    $newest = ($json | ConvertFrom-Json).artifacts | Sort-Object { [Version]$_.version } | Select-Object -Last 1
    Test-Same 'NOMNOM version' $newest.version $version
    Test-Same 'NOMNOM download' $newest.downloadUrl $url
    Test-Same 'NOMNOM hash' $newest.hash $hash
}
finally { Remove-Item -Recurse -Force $temp }
if ($script:failed) { throw "$($script:failed) of these do not match." }
'Everything is on the same version.'
