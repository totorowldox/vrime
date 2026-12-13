param([string]$Tag)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'vrime.csproj'
if (!$Tag) {
    $Tag = 'v' + ([xml](Get-Content -Raw $project)).Project.PropertyGroup.Version
}
if ($Tag -cnotmatch '^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
    throw 'Release tags must have the form v1.2.3.'
}
$version = $Tag.Substring(1)
$output = Join-Path $root 'bin/releases'
$stage = Join-Path $root ('obj/package-' + [guid]::NewGuid())
$zip = Join-Path $output "vrime-$Tag-win-x64.zip"
try {
    dotnet publish $project -c Release -r win-x64 --self-contained true -o $stage `
        "-p:Version=$version" -p:DebugType=None -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
    if ($LASTEXITCODE) { throw 'Windows publish failed.' }
    $actions = Get-Content -Raw (Join-Path $stage 'SteamVR/actions.json') | ConvertFrom-Json
    $revision = if ($env:GITHUB_SHA) { $env:GITHUB_SHA } else { $Tag }
    @"
vrime is licensed under the Mozilla Public License 2.0 (see LICENSE).
Source for the official build: https://github.com/totorowldox/vrime/tree/$revision
"@ | Set-Content -LiteralPath (Join-Path $stage 'SOURCE.txt') -Encoding ascii
    $required = @(
        'vrime.exe', 'SteamVR/vrime.vrmanifest', 'LICENSE', 'SOURCE.txt',
        'THIRD-PARTY-NOTICES.txt', 'OpenVR/LICENSE', 'dotnet/LICENSE.TXT',
        'dotnet/LICENSE', 'dotnet/THIRD-PARTY-NOTICES.TXT'
    )
    if (Get-ChildItem -LiteralPath $stage -Recurse -File | Where-Object Name -Match '\.(dll|deps\.json|runtimeconfig\.json)$') {
        throw 'Expected all application and runtime binaries to be bundled in vrime.exe.'
    }
    foreach ($binding in $actions.default_bindings) { $required += 'SteamVR/' + $binding.binding_url }
    foreach ($file in $required) {
        if (!(Test-Path -LiteralPath (Join-Path $stage $file) -PathType Leaf)) { throw "Missing $file" }
    }
    $info = (Get-Item (Join-Path $stage 'vrime.exe')).VersionInfo
    if ($info.FileVersion -ne "$version.0") { throw "Unexpected executable version: $($info.FileVersion)" }
    New-Item -ItemType Directory -Path $output -Force | Out-Null
    Compress-Archive -Path "$stage/*" -DestinationPath $zip -Force
    Write-Host "Created $zip"
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
