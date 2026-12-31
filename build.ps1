param([switch]$Test,[switch]$SideBySide)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    New-Item -ItemType Directory -Force bin | Out-Null
    $target = if ($SideBySide) { "bin\SxL.Lidar.Settings.exe" } else { "bin\SxL.Lidar.exe" }
    & $compiler /nologo /r:System.Web.Extensions.dll /codepage:65001 /optimize+ /target:winexe "/out:$target" Core\*.cs Desktop\*.cs
    if ($LASTEXITCODE) { throw "Desktop build failed" }
    if ($Test) {
        & $compiler /nologo /r:System.Web.Extensions.dll /codepage:65001 /main:Checks /out:bin\Checks.exe Core\*.cs Desktop\*.cs Tests\*.cs
        if ($LASTEXITCODE) { throw "Test build failed" }
        & .\bin\Checks.exe
        if ($LASTEXITCODE) { throw "Checks failed" }
    }
} finally { Pop-Location }
