$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'

$outExe = Join-Path $root 'dist\StickyNote.exe'
$iconPath = Join-Path $root 'assets\app.ico'
$manifestPath = Join-Path $root 'assets\app.manifest'

$sources = @(
    (Join-Path $root 'src\Models.cs'),
    (Join-Path $root 'src\NoteStorage.cs'),
    (Join-Path $root 'src\StickyNoteWindow.cs'),
    (Join-Path $root 'src\App.cs')
)

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/utf8output',
    "/out:$outExe",
    "/win32icon:$iconPath",
    "/win32manifest:$manifestPath",
    "/reference:$fw\WPF\PresentationFramework.dll",
    "/reference:$fw\WPF\PresentationCore.dll",
    "/reference:$fw\WPF\WindowsBase.dll",
    "/reference:$fw\System.Xaml.dll",
    "/reference:$fw\System.Windows.Forms.dll",
    "/reference:$fw\System.Drawing.dll",
    "/reference:$fw\System.Web.Extensions.dll"
) + $sources

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$info = Get-Item $outExe
Write-Host ("Built successfully: {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB)) -ForegroundColor Green
