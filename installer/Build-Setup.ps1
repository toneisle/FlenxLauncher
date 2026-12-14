param(
    [Parameter(Mandatory)][string]$GameFolder,
    [Parameter(Mandatory)][string]$PayloadPath
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameFolder).Path
$payload = [IO.Path]::GetFullPath($PayloadPath)
& (Join-Path $project 'Build.ps1')
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$stream = [IO.File]::Create($payload)
$zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
try {
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $project 'FlenxLauncher.exe'), 'FlenxLauncher.exe', [IO.Compression.CompressionLevel]::Fastest) | Out-Null
    foreach ($file in [IO.Directory]::EnumerateFiles($game, '*', [IO.SearchOption]::AllDirectories)) {
        $relative = $file.Substring($game.Length + 1).Replace('\', '/')
        if ($relative -eq 'imgui.ini') { continue }
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file, ('Game/' + $relative), [IO.Compression.CompressionLevel]::Fastest) | Out-Null
    }
} finally {
    $zip.Dispose()
    $stream.Dispose()
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path (Split-Path -Parent $project) 'FlenxLauncher-Setup.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$output" "/resource:$payload,payload.zip" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:Microsoft.CSharp.dll (Join-Path $PSScriptRoot 'Setup.cs')
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o instalador.' }
