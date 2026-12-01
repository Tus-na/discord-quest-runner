$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Path $PSScriptRoot -Parent
$ManagerSource = Join-Path $RepoRoot "src\QuestManager.cs"
$ManagerExe = Join-Path $RepoRoot "QuestManager.exe"

if (-not (Test-Path $ManagerSource)) {
    throw "Khong tim thay file nguon: $ManagerSource"
}

$needsBuild = -not (Test-Path $ManagerExe)
if (-not $needsBuild) {
    if ((Get-Item $ManagerSource).LastWriteTimeUtc -gt (Get-Item $ManagerExe).LastWriteTimeUtc) {
        $needsBuild = $true
    }
}

if ($needsBuild) {
    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) {
        $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    }
    if (-not (Test-Path $csc)) {
        throw "Khong tim thay trinh bien dich csc.exe (.NET Framework 4.x)."
    }

    Write-Host "[*] Dang bien dich QuestManager.exe..." -ForegroundColor Cyan
    & $csc /nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "/out:$ManagerExe" $ManagerSource
    if ($LASTEXITCODE -ne 0) {
        throw "Bien dich QuestManager.cs that bai."
    }
}

Start-Process -FilePath $ManagerExe
