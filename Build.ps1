param([string]$OutputFile = (Join-Path $PSScriptRoot 'FlenxLauncher.exe'))

$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$compiler = Join-Path $framework 'csc.exe'
$references = 'WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll' |
    ForEach-Object { '/reference:' + (Join-Path $wpf $_) }
$target = '/out:' + $OutputFile
$layout = '/resource:' + (Join-Path $src 'MainWindow.xaml') + ',MainWindow.xaml'
$art = '/resource:' + (Join-Path $src 'assets\hero.png') + ',assets.hero.png'
$sources = Get-ChildItem -LiteralPath $src -Filter '*.cs' -File | Select-Object -ExpandProperty FullName
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output $target $layout $art `
    @references /reference:System.Xaml.dll /reference:System.Windows.Forms.dll @sources
if ($LASTEXITCODE -ne 0) { throw "A compilação falhou ($LASTEXITCODE)." }

