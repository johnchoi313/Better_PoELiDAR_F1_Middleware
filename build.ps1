param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    New-Item -ItemType Directory -Force bin | Out-Null
    $target = "bin\Better_PoELiDAR_F1_Middleware.exe"
    if ($Test) {
        & $compiler /nologo /r:System.Web.Extensions.dll /codepage:65001 /main:Checks /out:bin\Checks.exe Core\*.cs Desktop\*.cs Tests\*.cs
        if ($LASTEXITCODE) { throw "Test build failed" }
        try {
            & .\bin\Checks.exe
            if ($LASTEXITCODE) { throw "Checks failed" }
        } finally { Remove-Item -LiteralPath .\bin\Checks.exe }
    }
    & $compiler /nologo /r:System.Web.Extensions.dll /codepage:65001 /optimize+ /target:winexe /win32icon:images\icon.ico "/out:$target" Core\*.cs Desktop\*.cs
    if ($LASTEXITCODE) { throw "Desktop build failed" }
} finally { Pop-Location }
