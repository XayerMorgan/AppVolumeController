[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Build.Common.ps1')
if ($env:CI -or $env:GITHUB_ACTIONS) { return }

$settings = Get-Content -Raw -LiteralPath (Join-Path $RepositoryRoot '.publish-build.local') | ConvertFrom-Json
$version = (Get-Content -Raw -LiteralPath (Join-Path $RepositoryRoot 'artifacts\latest.txt')).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$' -or
    !(Test-Path -LiteralPath (Join-Path $RepositoryRoot "artifacts\builds\$version\win-x64\AppVolumeController.exe"))) {
    throw 'No completed mixer build found.'
}

function Invoke-BuildGit {
    $output = & git -C $RepositoryRoot -c credential.interactive=never @args
    if ($LASTEXITCODE -ne 0) { throw "Build completed, but git $($args[0]) failed. Resolve the error and rerun scripts/Publish-Build.ps1." }
    $output
}

$oldTerminal = $env:GIT_TERMINAL_PROMPT
$oldManager = $env:GCM_INTERACTIVE
try {
    $env:GIT_TERMINAL_PROMPT = '0'
    $env:GCM_INTERACTIVE = 'Never'
    if (Invoke-BuildGit ls-files -- .publish-build.local) { throw 'Publication settings must be local to this checkout.' }
    if ((Invoke-BuildGit branch --show-current) -cne 'main') { throw 'Automatic publishing is limited to main.' }
    $urls = @(Invoke-BuildGit remote get-url --push --all origin)
    if ($urls.Count -ne 1 -or !$settings.origin -or $urls[0] -cne $settings.origin -or
        (Invoke-BuildGit remote get-url origin) -cne $settings.origin) { throw 'The configured origin has changed. No push attempted.' }
    if (Invoke-BuildGit diff --cached --name-only) { throw 'Staged changes are present. Leaving the index untouched.' }
    $gitDir = Invoke-BuildGit rev-parse --absolute-git-dir
    foreach ($state in 'MERGE_HEAD','CHERRY_PICK_HEAD','REVERT_HEAD','rebase-apply','rebase-merge','sequencer') {
        if (Test-Path -LiteralPath (Join-Path $gitDir $state)) { throw 'Finish the pending Git operation before publishing.' }
    }

    Invoke-BuildGit fetch --no-tags --quiet origin refs/heads/main:refs/remotes/origin/main
    $local = Invoke-BuildGit rev-parse HEAD
    $remote = Invoke-BuildGit rev-parse refs/remotes/origin/main
    if ($local -ne $remote) {
        # A verified publication made from a read-only checkout may already be on GitHub.
        # Only reconcile that exact pair of commits. Never replace working files.
        if ($local -eq $settings.publishedFrom -and $remote -eq $settings.publishedTo) {
            Invoke-BuildGit merge-base --is-ancestor $local $remote
            Invoke-BuildGit reset --mixed --quiet $remote
        } else {
            Invoke-BuildGit merge-base --is-ancestor $remote $local
            $pending = @(Invoke-BuildGit log --format=%s "$remote..$local")
            if ($pending | Where-Object { $_ -notmatch '^Build App Volume Controller [0-9]' }) {
                throw 'Local commits need review before automatic publication.'
            }
        }
    }

    # Limit new files to project sources, build definitions, guides and sample artwork.
    $paths = @('Build.ps1','Run.cmd','Demo.cmd','Directory.Build.props','.gitattributes','.gitignore',
        'AGENTS.md','README.md','CHANGELOG.md','CONTRIBUTING.md','LICENSE',
        'src/*.cs','src/*.xaml','src/*.csproj','src/*.manifest','src/AppVolumeController/Assets/*.png',
        'src/AppVolumeController/Assets/*.ico','src/AppVolumeController/Assets/*.svg',
        'tests/*.cs','tests/*.csproj','scripts/*.ps1','installer/*.iss','licenses/*.txt',
        'docs/*.md','docs/*.html','docs/*.txt','docs/images/*.png','.github/*.md','.github/*.yml')
    $changes = @(Invoke-BuildGit ls-files --modified --deleted --others --exclude-standard --deduplicate -- @paths)
    if ($changes.Count) {
        if ($changes | Where-Object { $_ -match '^"|(^|/)(bin|obj|private|secrets?)/|\.(pfx|p12|key|pem|env|exe|zip|log)$' }) {
            throw 'An unexpected path needs review. No files staged.'
        }
        try {
            Invoke-BuildGit --literal-pathspecs add -A -- @changes
            Invoke-BuildGit diff --cached --check
        } catch {
            Invoke-BuildGit --literal-pathspecs restore --staged -- @changes
            throw
        }
        if (Invoke-BuildGit diff --cached --name-only) {
            Invoke-BuildGit commit --quiet -m "Build App Volume Controller $version"
        }
    }
    $head = Invoke-BuildGit rev-parse HEAD
    if ($head -eq $remote) { Write-Output "Build $version already published ($head)."; return }
    Invoke-BuildGit push --porcelain origin HEAD:refs/heads/main
    $published = Invoke-BuildGit ls-remote --exit-code origin refs/heads/main
    if (($published -split '\s+')[0] -ne $head) { throw 'Could not verify the published commit on main.' }
    Write-Output "Published build $version to main ($head)."
}
finally {
    $env:GIT_TERMINAL_PROMPT = $oldTerminal
    $env:GCM_INTERACTIVE = $oldManager
}
