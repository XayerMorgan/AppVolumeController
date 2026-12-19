[CmdletBinding()]
param([switch]$Installer, [switch]$Verify, [string]$InnoSetupPath, [switch]$NoPush)
. (Join-Path $PSScriptRoot 'Build.Common.ps1')

$project = Join-Path $RepositoryRoot 'src\AppVolumeController\AppVolumeController.csproj'
$releaseDirectory = Join-Path $RepositoryRoot 'releases'
$dotnet = Get-DotNetPath
[xml]$projectXml = Get-Content -LiteralPath $project
$version = [string]$projectXml.Project.PropertyGroup.Version
$fileVersion = [string]$projectXml.Project.PropertyGroup.FileVersion
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') { throw 'Project Version is missing or not a valid release filename.' }
$publish = Join-Path $RepositoryRoot "artifacts\builds\$version\win-x64"
$package = Join-Path $RepositoryRoot 'artifacts\package'
$standalone = 'AppVolumeController.exe'
$setup = 'AppVolumeController-Setup.exe'
# Always refresh the pair in a checkout used for releases. A clean CI checkout
# can still build the standalone with the SDK alone.
$withSetup = $Installer -or (Test-Path -LiteralPath (Join-Path $releaseDirectory $setup)) -or
    (Test-Path -LiteralPath (Join-Path $RepositoryRoot '.publish-build.local'))
if ($withSetup) { $compiler = Get-InnoSetupPath $InnoSetupPath }
Assert-MixerFilesAvailable $releaseDirectory
$running = Get-Process -Name AppVolumeController -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($publish + '\', [StringComparison]::OrdinalIgnoreCase) }
if ($running) { throw 'Close the copy of App Volume Controller running from artifacts before rebuilding.' }
Assert-MixerFilesAvailable $publish
Reset-ArtifactDirectory $publish
& $dotnet publish $project -c Release -r win-x64 --self-contained true -o $publish -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

$testingGuide = (Get-Content -Raw -LiteralPath (Join-Path $RepositoryRoot 'docs\TESTING.txt')).Replace('{{VERSION}}', $version)
[IO.File]::WriteAllText((Join-Path $publish 'TESTING.txt'), $testingGuide)
Copy-Item -LiteralPath (Join-Path $RepositoryRoot 'licenses') -Destination $publish -Recurse
Copy-Item -LiteralPath (Join-Path $RepositoryRoot 'LICENSE') -Destination (Join-Path $publish 'LICENSE.txt')

# Ship the license/notices for exactly the runtime versions selected by publish.
$nugetPackages = $env:NUGET_PACKAGES
if (-not $nugetPackages) {
    $packageLocation = & $dotnet nuget locals global-packages --list
    if ($LASTEXITCODE -ne 0) { throw 'Could not locate the NuGet package cache.' }
    $nugetPackages = ($packageLocation -replace '^global-packages:\s*', '').Trim()
}
$dependencies = Get-Content -Raw -LiteralPath (Join-Path $publish 'AppVolumeController.deps.json') | ConvertFrom-Json
foreach ($name in $dependencies.libraries.PSObject.Properties.Name | Where-Object { $_ -like 'runtimepack.*' }) {
    $parts = $name.Substring('runtimepack.'.Length).Split('/')
    $runtimePack = Join-Path (Join-Path $nugetPackages $parts[0].ToLowerInvariant()) $parts[1]
    $destination = Join-Path $publish ('licenses\' + $parts[0])
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    $notices = Get-ChildItem -LiteralPath $runtimePack -File | Where-Object { $_.Name -like 'LICENSE*' -or $_.Name -like '*NOTICE*' }
    if (-not $notices) { throw "Runtime license files not found in $runtimePack" }
    foreach ($notice in $notices) { Copy-Item -LiteralPath $notice.FullName -Destination $destination }
}

if ($Verify) {
    $verification = Join-Path $RepositoryRoot 'artifacts\verification'
    Reset-ArtifactDirectory $verification
    $verificationApp = Join-Path $verification 'app'
    Copy-Item -LiteralPath $publish -Destination $verificationApp -Recurse
    $exe = Join-Path $verificationApp 'AppVolumeController.exe'
    foreach ($mode in @('--logic-test', '--ui-test', '--self-test', '--smoke-test')) {
        Write-Output "Running $mode in an isolated verification folder..."
        Invoke-CheckedProcess $exe $mode
    }
    Write-Output "Verification passed. Logs and renders: $verificationApp"
}

Reset-ArtifactDirectory $package
$single = Join-Path $package 'standalone'
$guide = Join-Path $package 'standalone-help.html'
$licenseFiles = @(Get-Item -LiteralPath (Join-Path $publish 'LICENSE.txt')) +
    @(Get-ChildItem -LiteralPath (Join-Path $publish 'licenses') -File -Recurse | Sort-Object FullName)
$credits = foreach ($file in $licenseFiles) {
    $label = [Net.WebUtility]::HtmlEncode($file.FullName.Substring($publish.Length + 1))
    $body = [Net.WebUtility]::HtmlEncode([IO.File]::ReadAllText($file.FullName))
    "<details><summary>$label</summary><pre style='white-space:pre-wrap;overflow-wrap:anywhere'>$body</pre></details>"
}
$html = [IO.File]::ReadAllText((Join-Path $publish 'HELP.html'))
[IO.File]::WriteAllText($guide, $html.Replace('<footer>', "<section><h2>Licenses and notices</h2>$credits</section><footer>"))
& $dotnet publish $project -c Release -r win-x64 --self-contained true -o $single "-p:HelpSource=$guide" `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:EnableSingleFileAnalyzer=false -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Single-file publish failed.' }
$singleExe = Join-Path $single $standalone
if (!(Test-Path -LiteralPath $singleExe) -or @(Get-ChildItem -LiteralPath $single -Force).Count -ne 1) {
    throw 'The standalone build must produce exactly one EXE.'
}
# Run with no other files present. Diagnostics stay outside the release directory.
Invoke-CheckedProcess $singleExe '--logic-test'
if ($Verify) { Invoke-CheckedProcess $singleExe '--ui-test' }
Move-Item -LiteralPath $singleExe -Destination (Join-Path $package $standalone)

$outputs = @($standalone)
if ($withSetup) {
    $compilerLog = Join-Path $RepositoryRoot 'artifacts\installer-build.log'
    $compilerArguments = @('/Q', "/DAppVersion=$version", "/DFileVersion=$fileVersion", "/DSourceDir=$publish", "/DRepoRoot=$RepositoryRoot", (Join-Path $RepositoryRoot 'installer\AppVolumeController.iss'))
    & $compiler @compilerArguments *> $compilerLog
    if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath $compilerLog | Select-Object -Last 30; throw 'Installer compilation failed.' }
    $outputs += $setup
}
foreach ($name in $outputs) {
    $metadata = (Get-Item -LiteralPath (Join-Path $package $name)).VersionInfo
    # Inno Setup pads the product version resource with spaces.
    if (($metadata.ProductVersion.Trim() -split '\+')[0] -ne $version) { throw "Unexpected version in $name." }
}
$info = Join-Path $package 'Info'
New-Item -Path $info -ItemType Directory | Out-Null
foreach ($name in 'TESTING.txt','HELP.html','LICENSE.txt') {
    Copy-Item -LiteralPath (Join-Path $publish $name) -Destination $info
    $outputs += "Info/$name"
}
$hashLines = foreach ($name in $outputs) {
    '{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $package $name)).Hash.ToLowerInvariant(), $name
}
$hashLines | Set-Content -LiteralPath (Join-Path $info 'SHA256SUMS.txt') -Encoding ascii
New-Item -Path (Join-Path $releaseDirectory 'Info') -ItemType Directory -Force | Out-Null
# Keep each pin target in place until its replacement is complete.
foreach ($name in ($outputs + 'Info/SHA256SUMS.txt')) {
    $source = Join-Path $package $name
    $target = Join-Path $releaseDirectory $name
    if (Test-Path -LiteralPath $target) { [IO.File]::Replace($source, $target, "$source.previous") }
    else { [IO.File]::Move($source, $target) }
}
Write-Output "Standalone: $(Join-Path $releaseDirectory $standalone)"
if ($withSetup) { Write-Output "Installer: $(Join-Path $releaseDirectory $setup)" }

# Record the successful build for diagnostics and publication.
[IO.File]::WriteAllText((Join-Path $RepositoryRoot 'artifacts\latest.txt'), $version)

# Publication is a local checkout preference. Never turn CI builds into commits.
if (-not $NoPush -and -not $env:CI -and -not $env:GITHUB_ACTIONS -and
    (Test-Path -LiteralPath (Join-Path $RepositoryRoot '.publish-build.local') -PathType Leaf)) {
    & (Join-Path $PSScriptRoot 'Publish-Build.ps1')
}
