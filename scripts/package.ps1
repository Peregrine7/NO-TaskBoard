# Builds the release zip from the tagged commit, so the version info inside the DLL names the source it came from.
# Commit, tag with v<Version>, then run this. The zip and the NOMNOM entry for it go to dist/.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)

$version = ([xml](Get-Content TaskBoard/TaskBoard.csproj -Raw)).SelectSingleNode('//Version').InnerText
$commit = git rev-parse HEAD
if (git status --porcelain) { throw 'There are uncommitted changes. Commit them first.' }
if (@(git tag --points-at HEAD) -notcontains "v$version") { throw "This commit is not tagged v$version." }

dotnet run --project tests/TaskBoard.Tests
if ($LASTEXITCODE -ne 0) { throw 'The tests failed.' }
dotnet build TaskBoard/TaskBoard.csproj -c Release --no-incremental --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
$dll = (Resolve-Path 'TaskBoard/bin/Release/netstandard2.1/TaskBoard.dll').Path
$stamp = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion
if ($stamp -ne "$version+$commit") { throw "The DLL is stamped $stamp, expected $version+$commit." }

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
[void](New-Item -ItemType Directory -Force dist)
$zip = Join-Path (Get-Location) 'dist/TaskBoard.zip'
if (Test-Path $zip) { throw "$zip already exists. Move it away first." }
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    # Entry names are given in full: Windows PowerShell's Compress-Archive writes backslashes.
    foreach ($file in @(@($dll, 'TaskBoard.dll'), @((Resolve-Path 'LICENSE').Path, 'LICENSE.txt'),
                        @((Resolve-Path 'THIRD-PARTY-NOTICES.md').Path, 'THIRD-PARTY-NOTICES.md'))) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file[0], "BepInEx/plugins/TaskBoard/$($file[1])")
    }
}
finally { $archive.Dispose() }

$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
$iconHash = (Get-FileHash docs/images/icon.png -Algorithm SHA256).Hash.ToLower()
$entry = (Get-Content scripts/nomnom-template.json -Raw).Replace('{VERSION}', $version).Replace('{HASH}', $hash).Replace('{ICON_HASH}', $iconHash)
[IO.File]::WriteAllText((Join-Path (Get-Location) 'dist/TaskBoard.json'), $entry.Replace("`r`n", "`n"))
"Stamp:   $stamp"
"Zip:     $zip"
"SHA-256: $hash"
"NOMNOM:  dist/TaskBoard.json"
