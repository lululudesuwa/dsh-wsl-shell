param(
    [string]$DotNetPath = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'DshWslShell.csproj'
$distDir = Join-Path $root 'dist'
$webView2License = Join-Path $root 'third_party\webview2\LICENSE.txt'

if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "找不到项目文件：$project"
}
if (-not (Test-Path -LiteralPath $webView2License -PathType Leaf)) {
    throw "缺少 WebView2 许可文件：$webView2License"
}

function Resolve-DotNet {
    param([string]$RequestedPath)

    $candidates = New-Object System.Collections.Generic.List[string]
    if (-not [string]::IsNullOrWhiteSpace($RequestedPath)) {
        $candidates.Add($RequestedPath)
    }
    if (-not [string]::IsNullOrWhiteSpace($env:DOTNET_ROOT)) {
        $candidates.Add((Join-Path $env:DOTNET_ROOT 'dotnet.exe'))
    }
    if (-not [string]::IsNullOrWhiteSpace($env:USERPROFILE)) {
        $candidates.Add((Join-Path (Join-Path $env:USERPROFILE '.dotnet') 'dotnet.exe'))
    }
    if (-not [string]::IsNullOrWhiteSpace($env:LOCALAPPDATA)) {
        $candidates.Add((Join-Path (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet') 'dotnet.exe'))
    }
    $command = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($null -ne $command -and -not [string]::IsNullOrWhiteSpace($command.Path)) {
        $candidates.Add($command.Path)
    }
    $candidates.Add('C:\Program Files\dotnet\dotnet.exe')

    foreach ($candidate in $candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate) -or -not (Test-Path -LiteralPath $candidate -PathType Leaf)) {
            continue
        }
        $sdkList = & $candidate --list-sdks 2>&1
        if ($LASTEXITCODE -eq 0 -and $null -ne ($sdkList | Where-Object { $_ -match '^\d+\.\d+\.\d+' })) {
            return $candidate
        }
    }
    throw '找不到带 .NET SDK 的 dotnet.exe。请安装 .NET 8 SDK（https://dotnet.microsoft.com/download/dotnet/8.0），或通过 -DotNetPath 指定 dotnet.exe 的路径。'
}

$dotnet = Resolve-DotNet -RequestedPath $DotNetPath

if (Test-Path -LiteralPath $distDir) {
    Remove-Item -LiteralPath $distDir -Recurse -Force
}

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

Write-Output "Using dotnet: $dotnet"
Write-Output "Publishing $project -> $distDir"
& $dotnet publish $project -c Release -r win-x64 --self-contained true -o $distDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$documents = @(
    @{ Source = 'README.md'; Target = 'README.md' },
    @{ Source = 'LICENSE'; Target = 'LICENSE.txt' },
    @{ Source = 'NOTICE.md'; Target = 'NOTICE.md' }
)
foreach ($document in $documents) {
    $source = Join-Path $root $document.Source
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
        throw "Missing required document: $($document.Source)"
    }
    Copy-Item -LiteralPath $source -Destination (Join-Path $distDir $document.Target)
}
Copy-Item -LiteralPath $webView2License -Destination (Join-Path $distDir 'NOTICE-WebView2.txt')

Write-Output ''
Write-Output "Published: $distDir"
Get-ChildItem -LiteralPath $distDir -File | Sort-Object Name | Format-Table Name, @{ Name = 'Size'; Expression = { '{0:N0} B' -f $_.Length } } -AutoSize
