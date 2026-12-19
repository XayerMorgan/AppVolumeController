[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Build.Common.ps1')

$version = (Get-Content -LiteralPath (Join-Path $RepositoryRoot 'artifacts\latest.txt') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') { throw 'Invalid build version.' }
$mixer = Join-Path $RepositoryRoot "artifacts\builds\$version\win-x64"
$output = Join-Path $RepositoryRoot 'artifacts\AudioCheck'
$project = Join-Path $RepositoryRoot 'tests\AudioCheck\AudioCheck.csproj'
$dotnet = Get-DotNetPath
if (-not (Test-Path -LiteralPath (Join-Path $mixer 'AppVolumeController.dll'))) {
    throw 'Build the mixer with Build.ps1 first.'
}
& $dotnet publish $project -c Release -r win-x64 --self-contained true -o $output "-p:MixerDir=$mixer" -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'AudioCheck publish failed.' }
foreach ($dll in 'AppVolumeController.dll', 'NAudio.Core.dll', 'NAudio.Wasapi.dll') {
    if ((Get-FileHash -LiteralPath (Join-Path $mixer $dll)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $output $dll)).Hash) {
        throw "AudioCheck did not pick up the published $dll."
    }
}
Write-Output "Ready to check $version with $(Join-Path $output 'AudioCheck.exe')"
