[CmdletBinding()]
param(
    [string]$ExpectedTag = '',
    [switch]$SkipBuild,
    [switch]$SkipInstaller,
    [string]$IsccPath = '',
    [string]$DotNetPath = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
$artifactsDir = Join-Path $root 'artifacts'
$assemblyInfoPath = Join-Path $srcDir 'AssemblyInfo.cs'
$changelogPath = Join-Path $root 'CHANGELOG.md'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Get-AssemblyValue {
    param([string]$Text, [string]$Name)
    $pattern = '\[assembly:\s*' + [regex]::Escape($Name) + '\("([^"]+)"\)\]'
    $match = [regex]::Match($Text, $pattern)
    if (-not $match.Success) {
        throw "src\AssemblyInfo.cs is missing $Name."
    }
    return $match.Groups[1].Value
}

function Write-Utf8File {
    param([string]$Path, [string]$Content)
    [System.IO.File]::WriteAllText($Path, $Content, $utf8NoBom)
}

$assemblyInfo = Get-Content -LiteralPath $assemblyInfoPath -Raw -Encoding UTF8
$assemblyVersion = Get-AssemblyValue -Text $assemblyInfo -Name 'AssemblyVersion'
$fileVersion = Get-AssemblyValue -Text $assemblyInfo -Name 'AssemblyFileVersion'
$informationalVersion = Get-AssemblyValue -Text $assemblyInfo -Name 'AssemblyInformationalVersion'

if ($informationalVersion -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z.-]+)?$') {
    throw "AssemblyInformationalVersion '$informationalVersion' is not a SemVer version (MAJOR.MINOR.PATCH[-PRERELEASE])."
}
$baseVersion = $informationalVersion.Split('-')[0]
$expectedAssemblyVersion = $baseVersion + '.0'
if ($assemblyVersion -ne $expectedAssemblyVersion) {
    throw "AssemblyVersion '$assemblyVersion' must be '$expectedAssemblyVersion' for version $informationalVersion."
}
if ($fileVersion -ne $expectedAssemblyVersion) {
    throw "AssemblyFileVersion '$fileVersion' must be '$expectedAssemblyVersion' for version $informationalVersion."
}

$tag = 'v' + $informationalVersion
if (-not [string]::IsNullOrWhiteSpace($ExpectedTag)) {
    if ($ExpectedTag -cne $tag) {
        throw "Tag '$ExpectedTag' does not match version '$informationalVersion' (expected '$tag'). Update src\AssemblyInfo.cs and CHANGELOG.md before tagging."
    }
}

$changelog = Get-Content -LiteralPath $changelogPath -Raw -Encoding UTF8
$versionHeadingPattern = '(?m)^## \[' + [regex]::Escape($informationalVersion) + '\] - \d{4}-\d{2}-\d{2}[ \t]*$'
$versionHeading = [regex]::Match($changelog, $versionHeadingPattern)
if (-not $versionHeading.Success) {
    throw "CHANGELOG.md is missing a '## [$informationalVersion] - YYYY-MM-DD' section."
}
$sectionRest = $changelog.Substring($versionHeading.Index + $versionHeading.Length)
$nextHeading = [regex]::Match($sectionRest, '(?m)^## \[')
if ($nextHeading.Success) {
    $changelogSection = $sectionRest.Substring(0, $nextHeading.Index).Trim()
} else {
    $changelogSection = $sectionRest.Trim()
}
if ([string]::IsNullOrWhiteSpace($changelogSection)) {
    throw "CHANGELOG.md section for $informationalVersion is empty."
}

if (-not [string]::IsNullOrWhiteSpace($ExpectedTag)) {
    $unreleasedHeading = [regex]::Match($changelog, '(?m)^## \[Unreleased\][ \t]*$')
    if ($unreleasedHeading.Success) {
        $unreleasedRest = $changelog.Substring($unreleasedHeading.Index + $unreleasedHeading.Length)
        $unreleasedNext = [regex]::Match($unreleasedRest, '(?m)^## \[')
        if ($unreleasedNext.Success) {
            $unreleasedBody = $unreleasedRest.Substring(0, $unreleasedNext.Index).Trim()
        } else {
            $unreleasedBody = $unreleasedRest.Trim()
        }
        if (-not [string]::IsNullOrWhiteSpace($unreleasedBody)) {
            throw "CHANGELOG.md still has [Unreleased] entries. Move them into [$informationalVersion] before tagging."
        }
    }
}

if (-not $SkipBuild) {
    if ([string]::IsNullOrWhiteSpace($DotNetPath)) {
        & (Join-Path $root 'build.ps1')
    } else {
        & (Join-Path $root 'build.ps1') -DotNetPath $DotNetPath
    }
}

$requiredDist = @(
    'DSH WSL Shell.exe',
    'DSH WSL Shell.dll',
    'DSH WSL Shell.runtimeconfig.json',
    'WebView2Loader.dll',
    'Microsoft.Web.WebView2.Core.dll',
    'Microsoft.Web.WebView2.WinForms.dll',
    'Microsoft.Web.WebView2.Wpf.dll',
    'NOTICE-WebView2.txt',
    'NOTICE.md',
    'LICENSE.txt',
    'README.md'
)
foreach ($file in $requiredDist) {
    $path = Join-Path $distDir $file
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing build output: dist\$file"
    }
}

$exePath = Join-Path $distDir 'DSH WSL Shell.exe'
$exeVersion = (Get-Item -LiteralPath $exePath).VersionInfo
if ($exeVersion.FileVersion -ne $assemblyVersion) {
    throw "Built exe FileVersion '$($exeVersion.FileVersion)' does not match $assemblyVersion. Rebuild the project."
}
if ($exeVersion.ProductVersion -ne $informationalVersion) {
    throw "Built exe ProductVersion '$($exeVersion.ProductVersion)' does not match $informationalVersion. Rebuild the project."
}

if (Test-Path -LiteralPath $artifactsDir) {
    Remove-Item -LiteralPath $artifactsDir -Recurse -Force
}
New-Item -ItemType Directory -Path $artifactsDir | Out-Null

$zipName = "dsh-wsl-shell-$tag-windows-x64.zip"
$zipPath = Join-Path $artifactsDir $zipName
Compress-Archive -Path (Join-Path $distDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

$setupName = "dsh-wsl-shell-$tag-windows-x64-setup.exe"
$setupPath = Join-Path $artifactsDir $setupName
if (-not $SkipInstaller) {
    $isccCandidates = @()
    if (-not [string]::IsNullOrWhiteSpace($IsccPath)) { $isccCandidates += $IsccPath }
    if (-not [string]::IsNullOrWhiteSpace($env:ISCC_PATH)) { $isccCandidates += $env:ISCC_PATH }
    $isccCandidates += @(
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe'
    )
    if (-not [string]::IsNullOrWhiteSpace($env:LOCALAPPDATA)) {
        $isccCandidates += (Join-Path (Join-Path $env:LOCALAPPDATA 'Programs') 'Inno Setup 6\ISCC.exe')
    }
    $isccCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($null -ne $isccCommand) {
        foreach ($candidateCommand in @($isccCommand)) {
            if (-not [string]::IsNullOrWhiteSpace($candidateCommand.Path)) {
                $isccCandidates += $candidateCommand.Path
            }
        }
    }
    $resolvedIscc = $null
    foreach ($candidate in $isccCandidates) {
        if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            $resolvedIscc = $candidate
            break
        }
    }
    if ($null -eq $resolvedIscc) {
        throw 'Inno Setup 6 (ISCC.exe) was not found. Install Inno Setup 6.3+ and retry, pass -IsccPath, set ISCC_PATH, or use -SkipInstaller for the portable zip only.'
    }

    Push-Location -LiteralPath $root
    try {
        & $resolvedIscc `
            '/Qp' `
            "/DMyAppVersion=$informationalVersion" `
            "/DMyAppVersionTag=$tag" `
            "/DMyAppVersion4=$assemblyVersion" `
            (Join-Path $root 'installer.iss')
        if ($LASTEXITCODE -ne 0) {
            throw "ISCC failed with exit code $LASTEXITCODE"
        }
    } finally {
        Pop-Location
    }
    if (-not (Test-Path -LiteralPath $setupPath -PathType Leaf)) {
        throw "Missing installer output: artifacts\$setupName"
    }
}

$checksumTargets = @($zipPath)
if (-not $SkipInstaller) { $checksumTargets += $setupPath }
$checksumLines = @()
foreach ($target in $checksumTargets) {
    $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    $checksumLines += ($hash + '  ' + (Split-Path -Leaf $target))
}
$checksumPath = Join-Path $artifactsDir 'SHA256SUMS.txt'
Write-Utf8File -Path $checksumPath -Content (($checksumLines -join "`n") + "`n")

$noteLines = @()
$noteLines += '## 下载'
$noteLines += ''
if (-not $SkipInstaller) {
    $noteLines += ('- `' + $setupName + '`：Windows 安装包（推荐；按当前用户安装，无需管理员权限）')
}
$noteLines += ('- `' + $zipName + '`：便携版 zip（解压到 Windows 本地目录后运行 `DSH WSL Shell.exe`）')
$noteLines += '- `SHA256SUMS.txt`：上述文件的 SHA-256 校验和'
$noteLines += ''
$noteLines += ('## ' + $informationalVersion + ' 变更')
$noteLines += ''
$releaseNotesPath = Join-Path $artifactsDir 'release-notes.md'
Write-Utf8File -Path $releaseNotesPath -Content (($noteLines -join "`n") + "`n" + $changelogSection + "`n")

Write-Output ''
Write-Output "Packaged DSH WSL Shell $informationalVersion"
Get-ChildItem -LiteralPath $artifactsDir | Sort-Object Name | Format-Table Name, @{ Name = 'Size'; Expression = { '{0:N0} B' -f $_.Length } } -AutoSize
foreach ($line in $checksumLines) {
    Write-Output $line
}
