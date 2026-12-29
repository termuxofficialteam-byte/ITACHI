param([string]$OutDir = 'D:\test')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force $OutDir | Out-Null

foreach ($project in 'Itachi.Service', 'Itachi.Cli', 'Itachi.Spatial', 'Itachi.Control') {
    $path = Join-Path $root "src\$project"
    dotnet publish $path -c Release -r win-x64 --self-contained true -v minimal --nologo -p:DebugType=none -p:GenerateDocumentationFile=false -o $OutDir
    if ($LASTEXITCODE -ne 0) { throw "Publishing $project failed with exit code $LASTEXITCODE." }
}

$assets = Join-Path $OutDir 'assets'
New-Item -ItemType Directory -Force $assets | Out-Null
Copy-Item (Join-Path $root 'assets\itachi.ico') $assets -Force
Copy-Item (Join-Path $root 'assets\cues.json') $assets -Force
Copy-Item (Join-Path $root 'assets\fonts') $assets -Recurse -Force
Copy-Item (Join-Path $root 'assets\sounds') $assets -Recurse -Force
foreach ($folder in 'extension', 'cloud', 'docs') {
    $source = Join-Path $root $folder
    if (Test-Path $source) { Copy-Item $source $OutDir -Recurse -Force }
}
$models = Join-Path $root 'models\audio'
if (Test-Path $models) { Copy-Item $models (Join-Path $OutDir 'models') -Recurse -Force }

$exe = Join-Path $OutDir 'ItachiSpatial.exe'
if (-not (Test-Path $exe)) { throw "Expected main executable was not produced: $exe" }
$desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
$linkPath = Join-Path $desktop 'ITACHI.lnk'
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($linkPath)
$link.TargetPath = $exe
$link.WorkingDirectory = $OutDir
$link.IconLocation = (Join-Path $assets 'itachi.ico') + ',0'
$link.Description = 'ITACHI — Termux Developer'
$link.Save()
Write-Host "Published to $OutDir"
Write-Host "Executable: $exe"
Write-Host "Desktop shortcut: $linkPath"
