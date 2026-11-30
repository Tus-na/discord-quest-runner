param(
    [string]$Game,
    [int]$Minutes = 0,
    [switch]$Refresh,
    [switch]$ListOnly
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$ApiUrl = "https://discord.com/api/v9/applications/detectable"
$RepoRoot = Split-Path -Path $PSScriptRoot -Parent
$TimerSource = Join-Path $RepoRoot "src\timer.cs"
$WorkRoot = Join-Path $env:TEMP "discord-quest-runner"
$CacheFile = Join-Path $WorkRoot "detectable.json"
$BaseExe = Join-Path $WorkRoot "base_timer.exe"
$CacheMaxHours = 6

function Ensure-Directory {
    param([string]$Path)
    if (-not (Test-Path $Path)) {
        New-Item -ItemType Directory -Path $Path -Force | Out-Null
    }
}

function Ensure-BaseTimer {
    if (-not (Test-Path $TimerSource)) {
        throw "Khong tim thay file nguon: $TimerSource"
    }

    $needsBuild = -not (Test-Path $BaseExe)
    if (-not $needsBuild) {
        $srcTime = (Get-Item $TimerSource).LastWriteTimeUtc
        $exeTime = (Get-Item $BaseExe).LastWriteTimeUtc
        if ($srcTime -gt $exeTime) {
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

        Write-Host "[*] Dang bien dich timer.cs..." -ForegroundColor Cyan
        & $csc /nologo /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$BaseExe" $TimerSource
        if ($LASTEXITCODE -ne 0) {
            throw "Bien dich timer.cs that bai."
        }
    }
}

function Get-DetectableGames {
    $useCache = $false
    if ((Test-Path $CacheFile) -and (-not $Refresh)) {
        $age = (Get-Date).ToUniversalTime() - (Get-Item $CacheFile).LastWriteTimeUtc
        if ($age.TotalHours -lt $CacheMaxHours) {
            $useCache = $true
        }
    }

    if (-not $useCache) {
        Write-Host "[*] Dang tai danh sach game tu Discord detectable API..." -ForegroundColor Cyan
        $resp = Invoke-WebRequest -Uri $ApiUrl -Headers @{ "User-Agent" = "Mozilla/5.0" } -TimeoutSec 30 -UseBasicParsing
        [System.IO.File]::WriteAllText($CacheFile, $resp.Content, [System.Text.Encoding]::UTF8)
    }
    else {
        Write-Host "[*] Dang dung cache detectable API (dung -Refresh de tai moi)..." -ForegroundColor DarkGray
    }

    $raw = [System.IO.File]::ReadAllText($CacheFile, [System.Text.Encoding]::UTF8)
    return ($raw | ConvertFrom-Json)
}

function Sanitize-ExeRelativePath {
    param([string]$ExeName)
    $clean = $ExeName.Trim()
    # Discord detectable API uses leading '>' for exact executable name matches.
    $clean = $clean -replace '^>+', ''
    $clean = $clean -replace '^(\.\.[/\\])+', ''
    $clean = $clean -replace '^[/\\]+', ''
    $clean = $clean -replace '/', '\'
    $clean = $clean -replace '[\*\?"<>\|:]', ''
    return $clean
}

Ensure-Directory -Path $WorkRoot

if ([string]::IsNullOrWhiteSpace($Game)) {
    $Game = Read-Host "Nhap ten game tren Discord Quest (vi du: Valorant)"
}
$keyword = $Game.Trim().ToLowerInvariant()
if ([string]::IsNullOrWhiteSpace($keyword)) {
    Write-Host "[!] Ten game khong duoc de trong." -ForegroundColor Red
    exit 1
}

$allApps = Get-DetectableGames

$matches = New-Object System.Collections.ArrayList
foreach ($app in $allApps) {
    $appName = [string]$app.name
    if ([string]::IsNullOrWhiteSpace($appName)) { continue }
    if ($appName.ToLowerInvariant().Contains($keyword)) {
        $winExes = @()
        if ($null -ne $app.executables) {
            $winExes = @(
                $app.executables |
                Where-Object { $_.os -eq "win32" -and $_.name -and $_.name.ToLowerInvariant().EndsWith(".exe") } |
                Sort-Object -Property @{ Expression = { [bool]$_.is_launcher }; Ascending = $true }
            )
        }
        if ($winExes.Count -gt 0) {
            $score = 2
            if ($appName.ToLowerInvariant() -eq $keyword) { $score = 0 }
            elseif ($appName.ToLowerInvariant().StartsWith($keyword)) { $score = 1 }

            [void]$matches.Add([PSCustomObject]@{
                Score       = $score
                Id          = $app.id
                Name        = $appName
                Executables = $winExes
            })
        }
    }
}

$sortedMatches = @($matches | Sort-Object -Property Score, Name | Select-Object -First 20)
if ($sortedMatches.Count -eq 0) {
    Write-Host "[!] Khong tim thay game nao khop voi '$Game' co file .exe Windows." -ForegroundColor Yellow
    exit 1
}

Write-Host ""
Write-Host "Ket qua tim thay ($($sortedMatches.Count) game):" -ForegroundColor Green
for ($i = 0; $i -lt $sortedMatches.Count; $i++) {
    $item = $sortedMatches[$i]
    $firstExe = Sanitize-ExeRelativePath -ExeName $item.Executables[0].name
    Write-Host ("  [{0}] {1}  ->  {2} ({3} exe)" -f ($i + 1), $item.Name, $firstExe, $item.Executables.Count)
}

if ($ListOnly) {
    exit 0
}

$selectedGame = $null
if ($sortedMatches.Count -eq 1) {
    $selectedGame = $sortedMatches[0]
}
else {
    $choice = Read-Host "`nChon so thu tu game [mac dinh: 1]"
    if ([string]::IsNullOrWhiteSpace($choice)) {
        $selectedGame = $sortedMatches[0]
    }
    else {
        $idx = 0
        if (-not [int]::TryParse($choice, [ref]$idx) -or $idx -lt 1 -or $idx -gt $sortedMatches.Count) {
            Write-Host "[!] Lua chon khong hop le." -ForegroundColor Red
            exit 1
        }
        $selectedGame = $sortedMatches[$idx - 1]
    }
}

$exeOptions = New-Object System.Collections.ArrayList
$seenPaths = @{}
foreach ($exe in $selectedGame.Executables) {
    $rel = Sanitize-ExeRelativePath -ExeName $exe.name
    if (-not [string]::IsNullOrWhiteSpace($rel) -and (-not $seenPaths.ContainsKey($rel.ToLowerInvariant()))) {
        $seenPaths[$rel.ToLowerInvariant()] = $true
        [void]$exeOptions.Add([PSCustomObject]@{
            RelativePath = $rel
            IsLauncher   = [bool]$exe.is_launcher
        })
    }
}

if ($exeOptions.Count -eq 0) {
    Write-Host "[!] Khong co duong dan .exe hop le cho game nay." -ForegroundColor Red
    exit 1
}

$selectedExe = $exeOptions[0]
if ($exeOptions.Count -gt 1) {
    Write-Host ""
    Write-Host "Game '$($selectedGame.Name)' co $($exeOptions.Count) file .exe:" -ForegroundColor Cyan
    for ($j = 0; $j -lt $exeOptions.Count; $j++) {
        $tag = if ($exeOptions[$j].IsLauncher) { "[launcher]" } else { "[game]" }
        Write-Host ("  [{0}] {1} {2}" -f ($j + 1), $exeOptions[$j].RelativePath, $tag)
    }
    $exeChoice = Read-Host "Chon file .exe muon gia lap [mac dinh: 1]"
    if (-not [string]::IsNullOrWhiteSpace($exeChoice)) {
        $eIdx = 0
        if (-not [int]::TryParse($exeChoice, [ref]$eIdx) -or $eIdx -lt 1 -or $eIdx -gt $exeOptions.Count) {
            Write-Host "[!] Lua chon khong hop le." -ForegroundColor Red
            exit 1
        }
        $selectedExe = $exeOptions[$eIdx - 1]
    }
}

if ($Minutes -le 0) {
    $minInput = Read-Host "Nhap so phut dem nguoc [mac dinh: 15]"
    if ([string]::IsNullOrWhiteSpace($minInput)) {
        $Minutes = 15
    }
    else {
        $parsedMin = 0
        if (-not [int]::TryParse($minInput, [ref]$parsedMin) -or $parsedMin -le 0) {
            Write-Host "[!] So phut khong hop le." -ForegroundColor Red
            exit 1
        }
        $Minutes = $parsedMin
    }
}

Ensure-BaseTimer

$runDir = Join-Path $WorkRoot ("run_" + [System.Guid]::NewGuid().ToString("N").Substring(0, 8))
$targetExe = Join-Path $runDir $selectedExe.RelativePath
$targetParent = Split-Path -Path $targetExe -Parent

try {
    Ensure-Directory -Path $targetParent
    Copy-Item -Path $BaseExe -Destination $targetExe -Force

    Write-Host ""
    Write-Host "[+] Game    : $($selectedGame.Name) (ID: $($selectedGame.Id))" -ForegroundColor Green
    Write-Host "[+] Duong dan: $targetExe" -ForegroundColor Green
    Write-Host "[+] Thoi gian: $Minutes phut" -ForegroundColor Green
    Write-Host "[*] Dang khoi chay... (dong cua so timer de ket thuc va tu don dep)" -ForegroundColor Cyan

    $proc = Start-Process -FilePath $targetExe -ArgumentList "$Minutes" -PassThru
    $proc.WaitForExit()
}
finally {
    if (Test-Path $runDir) {
        Start-Sleep -Milliseconds 300
        Remove-Item -Path $runDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host "[*] Da don dep thu muc tam." -ForegroundColor DarkGray
}
