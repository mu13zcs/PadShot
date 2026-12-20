param([switch]$Test)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.x (x64) with csc.exe.' }
Push-Location $PSScriptRoot
try {
    [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'build')) | Out-Null
    $flags = @('/nologo', '/codepage:65001', '/platform:x64', '/optimize+')
    & $compiler @flags /target:winexe /out:build\PadShot.exe src\Pad.cs src\Shot.cs src\Main.cs
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    if ($Test) {
        & $compiler @flags /target:exe /out:build\Checks.exe src\Shot.cs tests\Checks.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
        & .\build\Checks.exe
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    }
    Get-FileHash -LiteralPath .\build\PadShot.exe -Algorithm SHA256
} finally {
    Pop-Location
}
