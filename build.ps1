$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$distDir = Join-Path $root 'dist'
$thirdParty = Join-Path $root 'third_party\webview2'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'

if (-not (Test-Path $csc)) {
    throw "找不到 .NET Framework 编译器：$csc"
}

if (Test-Path $distDir) {
    Remove-Item $distDir -Recurse -Force
}
New-Item -ItemType Directory -Path $distDir | Out-Null

Copy-Item (Join-Path $thirdParty 'Microsoft.Web.WebView2.Core.dll') $distDir
Copy-Item (Join-Path $thirdParty 'Microsoft.Web.WebView2.WinForms.dll') $distDir
Copy-Item (Join-Path $thirdParty 'WebView2Loader.dll') $distDir
Copy-Item (Join-Path $thirdParty 'LICENSE.txt') (Join-Path $distDir 'NOTICE-WebView2.txt')

$documents = @(
    @{ Source = 'README.md'; Target = 'README.md' },
    @{ Source = 'LICENSE'; Target = 'LICENSE.txt' },
    @{ Source = 'NOTICE.md'; Target = 'NOTICE.md' }
)
foreach ($document in $documents) {
    $source = Join-Path $root $document.Source
    if (-not (Test-Path -LiteralPath $source)) {
        throw "Missing required document: $($document.Source)"
    }
    Copy-Item -LiteralPath $source -Destination (Join-Path $distDir $document.Target)
}

$exe = Join-Path $distDir 'DSH WSL Shell.exe'
$references = @(
    (Join-Path $framework 'System.dll'),
    (Join-Path $framework 'System.Core.dll'),
    (Join-Path $framework 'System.Drawing.dll'),
    (Join-Path $framework 'System.Windows.Forms.dll'),
    (Join-Path $framework 'System.Runtime.Serialization.dll'),
    (Join-Path $distDir 'Microsoft.Web.WebView2.Core.dll'),
    (Join-Path $distDir 'Microsoft.Web.WebView2.WinForms.dll')
)

$compilerArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/codepage:65001',
    ('/win32icon:"' + (Join-Path $root 'assets\app.ico') + '"'),
    ('/win32manifest:"' + (Join-Path $srcDir 'app.manifest') + '"'),
    ('/out:"' + $exe + '"')
)
foreach ($reference in $references) {
    $compilerArgs += ('/r:"' + $reference + '"')
}
$compilerArgs += ('/resource:"' + (Join-Path $root 'ui\splash.html') + '",Splash.html')
$compilerArgs += ('/resource:"' + (Join-Path $root 'ui\error.html') + '",Error.html')
$compilerArgs += ('/resource:"' + (Join-Path $root 'assets\app.ico') + '",AppIcon.ico')

$sources = Get-ChildItem (Join-Path $srcDir '*.cs') | Sort-Object Name | ForEach-Object { '"' + $_.FullName + '"' }
$compilerArgs += $sources

& $csc $compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc failed with exit code $LASTEXITCODE"
}

Write-Output ''
Write-Output "Built: $exe"
Get-ChildItem $distDir | Sort-Object Name | Format-Table Name, @{ Name = 'Size'; Expression = { '{0:N0} B' -f $_.Length } } -AutoSize
