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
$LocalGamesFile = Join-Path $RepoRoot "games.json"
$WorkRoot = Join-Path $env:TEMP "discord-quest-runner"
$CacheFile = Join-Path $WorkRoot "detectable.json"
$IndexCacheFile = Join-Path $WorkRoot "index_cache.tsv"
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

function Get-Acronym {
    param([string]$Text)
    $words = [regex]::Matches($Text.ToLowerInvariant(), '[a-z0-9]+')
    if ($words.Count -lt 2) { return "" }
    $sb = New-Object System.Text.StringBuilder
    foreach ($w in $words) {
        [void]$sb.Append($w.Value[0])
    }
    return $sb.ToString()
}

function Parse-JsonFast {
    param([string]$RawJson)
    if ($PSVersionTable.PSEdition -eq "Desktop") {
        Add-Type -AssemblyName System.Web.Extensions
        $ser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
        $ser.MaxJsonLength = [int]::MaxValue
        return $ser.DeserializeObject($RawJson)
    }
    return ($RawJson | ConvertFrom-Json -AsHashtable)
}

function Get-DetectableRaw {
    param([ref]$WasRefreshed)
    $useCache = $false
    if ((Test-Path $CacheFile) -and (-not $Refresh)) {
        $age = (Get-Date).ToUniversalTime() - (Get-Item $CacheFile).LastWriteTimeUtc
        if ($age.TotalHours -lt $CacheMaxHours) {
            $useCache = $true
        }
    }

    if (-not $useCache) {
        Write-Host "[*] Dang tai danh sach game tu Discord detectable API..." -ForegroundColor Cyan
        try {
            $resp = Invoke-WebRequest -Uri $ApiUrl -Headers @{ "User-Agent" = "Mozilla/5.0" } -TimeoutSec 30 -UseBasicParsing
            [System.IO.File]::WriteAllText($CacheFile, $resp.Content, [System.Text.Encoding]::UTF8)
            $WasRefreshed.Value = $true
        }
        catch {
            if (Test-Path $CacheFile) {
                Write-Host "[!] Khong ket noi duoc API, dang dung ban cache cu." -ForegroundColor Yellow
            }
            else {
                Write-Host "[!] Khong ket noi duoc API, chi dung danh sach tu games.json." -ForegroundColor Yellow
                return @()
            }
        }
    }
    else {
        Write-Host "[*] Dang dung cache detectable API (dung -Refresh de tai moi)..." -ForegroundColor DarkGray
    }

    $raw = [System.IO.File]::ReadAllText($CacheFile, [System.Text.Encoding]::UTF8)
    return (Parse-JsonFast -RawJson $raw)
}

function Build-GameIndex {
    $wasRefreshed = $false
    $cacheFresh = $false
    if ((Test-Path $CacheFile) -and (-not $Refresh)) {
        $age = (Get-Date).ToUniversalTime() - (Get-Item $CacheFile).LastWriteTimeUtc
        if ($age.TotalHours -lt $CacheMaxHours) {
            $cacheFresh = $true
        }
    }

    # Load pre-built TSV index if newer than both detectable.json and games.json
    if ($cacheFresh -and (Test-Path $IndexCacheFile)) {
        $idxTime = (Get-Item $IndexCacheFile).LastWriteTimeUtc
        $apiTime = (Get-Item $CacheFile).LastWriteTimeUtc
        $localTime = if (Test-Path $LocalGamesFile) { (Get-Item $LocalGamesFile).LastWriteTimeUtc } else { [datetime]::MinValue }
        if ($idxTime -ge $apiTime -and $idxTime -ge $localTime) {
            Write-Host "[*] Dang nap danh sach game tu cache..." -ForegroundColor DarkGray
            $cachedLines = [System.IO.File]::ReadAllLines($IndexCacheFile, [System.Text.Encoding]::UTF8)
            $fastIndex = New-Object System.Collections.Generic.List[object] ($cachedLines.Length)
            foreach ($line in $cachedLines) {
                if ([string]::IsNullOrWhiteSpace($line)) { continue }
                $cols = $line -split "`t", 5
                if ($cols.Count -lt 5) { continue }
                $exePairs = $cols[4] -split ";"
                $exeList = New-Object System.Collections.Generic.List[object] ($exePairs.Length)
                foreach ($ep in $exePairs) {
                    $parts = $ep -split "\|", 2
                    if ($parts.Count -eq 2 -and $parts[0] -ne "") {
                        [void]$exeList.Add([PSCustomObject]@{
                            RelativePath = $parts[0]
                            IsLauncher   = ($parts[1] -eq "1")
                        })
                    }
                }
                if ($exeList.Count -gt 0) {
                    [void]$fastIndex.Add([PSCustomObject]@{
                        Id          = $cols[0]
                        Name        = $cols[1]
                        NameLower   = $cols[1].ToLowerInvariant()
                        Acronym     = $cols[2]
                        Source      = $cols[3]
                        Executables = $exeList.ToArray()
                    })
                }
            }
            if ($fastIndex.Count -gt 0) {
                return $fastIndex.ToArray()
            }
        }
    }

    $allApps = Get-DetectableRaw -WasRefreshed ([ref]$wasRefreshed)
    $index = New-Object System.Collections.Generic.List[object]
    $nameMap = @{}

    foreach ($app in $allApps) {
        $appName = [string]$app["name"]
        if ([string]::IsNullOrWhiteSpace($appName)) { continue }
        $rawExecs = $app["executables"]
        if ($null -eq $rawExecs) { continue }

        $winExes = New-Object System.Collections.Generic.List[object]
        $seen = @{}
        $nonLaunchers = New-Object System.Collections.Generic.List[object]
        $launchers = New-Object System.Collections.Generic.List[object]

        foreach ($exe in $rawExecs) {
            if ($exe["os"] -ne "win32") { continue }
            $exeName = [string]$exe["name"]
            if (-not $exeName -or (-not $exeName.ToLowerInvariant().EndsWith(".exe"))) { continue }
            $rel = Sanitize-ExeRelativePath -ExeName $exeName
            if ([string]::IsNullOrWhiteSpace($rel)) { continue }
            $key = $rel.ToLowerInvariant()
            if ($seen.ContainsKey($key)) { continue }
            $seen[$key] = $true

            $isL = [bool]$exe["is_launcher"]
            $obj = [PSCustomObject]@{
                RelativePath = $rel
                IsLauncher   = $isL
            }
            if ($isL) { [void]$launchers.Add($obj) } else { [void]$nonLaunchers.Add($obj) }
        }

        foreach ($o in $nonLaunchers) { [void]$winExes.Add($o) }
        foreach ($o in $launchers) { [void]$winExes.Add($o) }

        if ($winExes.Count -gt 0) {
            $lower = $appName.ToLowerInvariant()
            $entry = [PSCustomObject]@{
                Id          = [string]$app["id"]
                Name        = $appName
                NameLower   = $lower
                Acronym     = (Get-Acronym -Text $appName)
                Executables = $winExes.ToArray()
                Source      = "API"
            }
            [void]$index.Add($entry)
            if (-not $nameMap.ContainsKey($lower)) {
                $nameMap[$lower] = $entry
            }
        }
    }

    if (Test-Path $LocalGamesFile) {
        $localGames = Parse-JsonFast -RawJson ([System.IO.File]::ReadAllText($LocalGamesFile, [System.Text.Encoding]::UTF8))
        foreach ($lg in $localGames) {
            $branch = [string]$lg["branch"]
            if ([string]::IsNullOrWhiteSpace($branch)) { continue }

            $displayName = ($branch -replace '-', ' ')
            $displayName = (Get-Culture).TextInfo.ToTitleCase($displayName)
            $lower = $displayName.ToLowerInvariant()
            $paths = @($lg["exe_path"])

            if ($nameMap.ContainsKey($lower)) {
                $existing = $nameMap[$lower]
                $merged = New-Object System.Collections.Generic.List[object]
                $seen = @{}
                foreach ($e in $existing.Executables) {
                    $seen[$e.RelativePath.ToLowerInvariant()] = $true
                    [void]$merged.Add($e)
                }
                foreach ($p in $paths) {
                    $rel = Sanitize-ExeRelativePath -ExeName ([string]$p)
                    if (-not [string]::IsNullOrWhiteSpace($rel) -and (-not $seen.ContainsKey($rel.ToLowerInvariant()))) {
                        $seen[$rel.ToLowerInvariant()] = $true
                        [void]$merged.Add([PSCustomObject]@{
                            RelativePath = $rel
                            IsLauncher   = $false
                        })
                    }
                }
                $existing.Executables = $merged.ToArray()
            }
            else {
                $localExes = New-Object System.Collections.Generic.List[object]
                foreach ($p in $paths) {
                    $rel = Sanitize-ExeRelativePath -ExeName ([string]$p)
                    if (-not [string]::IsNullOrWhiteSpace($rel)) {
                        [void]$localExes.Add([PSCustomObject]@{
                            RelativePath = $rel
                            IsLauncher   = $false
                        })
                    }
                }
                if ($localExes.Count -gt 0) {
                    $entry = [PSCustomObject]@{
                        Id          = "local:$branch"
                        Name        = $displayName
                        NameLower   = $lower
                        Acronym     = (Get-Acronym -Text $displayName)
                        Executables = $localExes.ToArray()
                        Source      = "games.json"
                    }
                    [void]$index.Add($entry)
                    $nameMap[$lower] = $entry
                }
            }
        }
    }

    # Write compact TSV index cache for sub-second startup on subsequent runs.
    $tsvLines = New-Object System.Collections.Generic.List[string] ($index.Count)
    foreach ($item in $index) {
        $safeName = $item.Name -replace "[\t\r\n]", " "
        $exeChunks = New-Object System.Collections.Generic.List[string] ($item.Executables.Count)
        foreach ($e in $item.Executables) {
            $safeExe = $e.RelativePath -replace "[\t\r\n;|]", ""
            $flag = if ($e.IsLauncher) { "1" } else { "0" }
            [void]$exeChunks.Add("$safeExe|$flag")
        }
        [void]$tsvLines.Add(("{0}`t{1}`t{2}`t{3}`t{4}" -f $item.Id, $safeName, $item.Acronym, $item.Source, ($exeChunks -join ";")))
    }
    [System.IO.File]::WriteAllLines($IndexCacheFile, $tsvLines.ToArray(), [System.Text.Encoding]::UTF8)

    return $index.ToArray()
}

function Get-EditDistance {
    param(
        [string]$S,
        [string]$T
    )
    $n = $S.Length
    $m = $T.Length
    if ($n -eq 0) { return $m }
    if ($m -eq 0) { return $n }

    $prev = New-Object int[] ($m + 1)
    $curr = New-Object int[] ($m + 1)
    for ($j = 0; $j -le $m; $j++) { $prev[$j] = $j }

    for ($i = 1; $i -le $n; $i++) {
        $curr[0] = $i
        $sc = $S[$i - 1]
        for ($j = 1; $j -le $m; $j++) {
            $cost = if ($sc -eq $T[$j - 1]) { 0 } else { 1 }
            $del = $prev[$j] + 1
            $ins = $curr[$j - 1] + 1
            $sub = $prev[$j - 1] + $cost
            $min = if ($del -lt $ins) { $del } else { $ins }
            if ($sub -lt $min) { $min = $sub }
            $curr[$j] = $min
        }
        $tmp = $prev; $prev = $curr; $curr = $tmp
    }
    return $prev[$m]
}

function Test-Subsequence {
    param(
        [string]$Needle,
        [string]$Haystack
    )
    $ni = 0
    $nl = $Needle.Length
    $hl = $Haystack.Length
    if ($nl -eq 0) { return $true }
    if ($nl -gt $hl) { return $false }
    for ($hi = 0; $hi -lt $hl; $hi++) {
        if ($Haystack[$hi] -eq $Needle[$ni]) {
            $ni++
            if ($ni -eq $nl) { return $true }
        }
    }
    return $false
}

function Search-Games {
    param(
        [object[]]$Index,
        [string]$Query,
        [int]$Limit = 10
    )

    $q = $Query.Trim().ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($q)) {
        return [PSCustomObject]@{
            IsFuzzy = $false
            Items   = @($Index | Select-Object -First $Limit)
        }
    }

    $tokens = @($q -split '\s+' | Where-Object { $_ -ne "" })
    $direct = New-Object System.Collections.Generic.List[object]

    foreach ($item in $Index) {
        $nl = $item.NameLower
        $score = -1

        if ($nl -eq $q) {
            $score = 0
        }
        elseif ($nl.StartsWith($q)) {
            $score = 1
        }
        elseif ($item.Acronym -ne "" -and $item.Acronym -eq $q) {
            $score = 2
        }
        elseif ($nl.Contains($q)) {
            $score = 3
        }
        elseif ($item.Acronym -ne "" -and $item.Acronym.StartsWith($q)) {
            $score = 4
        }
        elseif ($tokens.Count -gt 1) {
            $allFound = $true
            foreach ($tok in $tokens) {
                if (-not $nl.Contains($tok)) {
                    $allFound = $false
                    break
                }
            }
            if ($allFound) { $score = 5 }
        }

        if ($score -ge 0) {
            [void]$direct.Add([PSCustomObject]@{
                Score = $score
                Item  = $item
            })
        }
    }

    if ($direct.Count -gt 0) {
        $topDirect = @(
            $direct |
            Sort-Object -Property Score, @{ Expression = { $_.Item.Name.Length } }, @{ Expression = { $_.Item.Name } } |
            Select-Object -First $Limit -ExpandProperty Item
        )
        return [PSCustomObject]@{
            IsFuzzy = $false
            Items   = $topDirect
        }
    }

    # Fuzzy fallback when no direct/token/acronym match is found.
    $qCompact = $q -replace '[^a-z0-9]', ''
    $fuzzyCandidates = New-Object System.Collections.Generic.List[object]

    foreach ($item in $Index) {
        $nl = $item.NameLower
        $lenDiff = [Math]::Abs($nl.Length - $q.Length)
        $isSub = ($qCompact.Length -ge 3) -and (Test-Subsequence -Needle $qCompact -Haystack $nl)

        if ($isSub -or $lenDiff -le [Math]::Max(3, [int]($q.Length * 0.5))) {
            if ($q.Length -ge 2 -and (-not $isSub)) {
                $firstCharMatch = ($nl[0] -eq $q[0]) -or ($nl.Contains($q.Substring(0, 2)))
                if (-not $firstCharMatch) { continue }
            }

            $targetForDist = if ($nl.Length -gt ($q.Length + 6) -and -not $isSub) {
                $nl.Substring(0, [Math]::Min($nl.Length, $q.Length + 3))
            } else {
                $nl
            }

            $dist = Get-EditDistance -S $q -T $targetForDist
            $maxAllowed = [Math]::Max(2, [int][Math]::Ceiling($q.Length * 0.45))
            if ($isSub -or $dist -le $maxAllowed) {
                $rank = if ($isSub) { $dist } else { $dist + 2 }
                [void]$fuzzyCandidates.Add([PSCustomObject]@{
                    Rank = $rank
                    Item = $item
                })
            }
        }
    }

    $topFuzzy = @(
        $fuzzyCandidates |
        Sort-Object -Property Rank, @{ Expression = { $_.Item.Name.Length } }, @{ Expression = { $_.Item.Name } } |
        Select-Object -First $Limit -ExpandProperty Item
    )

    return [PSCustomObject]@{
        IsFuzzy = $true
        Items   = $topFuzzy
    }
}

function Pad-Line {
    param(
        [string]$Text,
        [int]$Width
    )
    if ($Width -lt 10) { $Width = 80 }
    $maxLen = $Width - 1
    if ($Text.Length -gt $maxLen) {
        $Text = $Text.Substring(0, [Math]::Max(1, $maxLen - 3)) + "..."
    }
    return $Text.PadRight($maxLen)
}

function Select-GameInteractive {
    param([object[]]$Index)

    $maxRows = 10
    $query = ""
    $selectedIdx = 0
    $winWidth = 100
    try { $winWidth = [Console]::WindowWidth } catch { $winWidth = 100 }

    Write-Host ""
    Write-Host "Tim kiem nhanh: go ten game (hoac viet tat nhu lol, hsr, zzz), dung Mui ten Len/Xuong + Enter de chon, Tab de dien ten, Esc de xoa/thoat." -ForegroundColor Cyan

    # Reserve screen lines before recording cursor top so scrolling does not shift coordinates.
    $totalBlockLines = $maxRows + 3
    for ($r = 0; $r -lt $totalBlockLines; $r++) { Write-Host "" }
    $startTop = [Math]::Max(0, [Console]::CursorTop - $totalBlockLines)

    while ($true) {
        try { $winWidth = [Console]::WindowWidth } catch { $winWidth = 100 }
        $searchRes = Search-Games -Index $Index -Query $query -Limit $maxRows
        $items = @($searchRes.Items)
        if ($selectedIdx -ge $items.Count) { $selectedIdx = [Math]::Max(0, $items.Count - 1) }

        [Console]::SetCursorPosition(0, $startTop)
        $promptLine = Pad-Line -Text ("Tim game: " + $query + "_") -Width $winWidth
        Write-Host $promptLine -ForegroundColor White

        if ([string]::IsNullOrWhiteSpace($query)) {
            $statusText = "  Goi y ($($Index.Count) game/app san sang) - hay go ten game..."
            Write-Host (Pad-Line -Text $statusText -Width $winWidth) -ForegroundColor DarkGray
        }
        elseif ($items.Count -eq 0) {
            Write-Host (Pad-Line -Text "  Khong tim thay goi y nao cho '$query'. Hay thu tu khoa khac." -Width $winWidth) -ForegroundColor Yellow
        }
        elseif ($searchRes.IsFuzzy) {
            Write-Host (Pad-Line -Text "  Khong khop chinh xac '$query' - Goi y gan giong nhat:" -Width $winWidth) -ForegroundColor Yellow
        }
        else {
            Write-Host (Pad-Line -Text "  Ket qua khop ($($items.Count) hang dau):" -Width $winWidth) -ForegroundColor Green
        }

        for ($i = 0; $i -lt $maxRows; $i++) {
            if ($i -lt $items.Count) {
                $item = $items[$i]
                $prefix = if ($i -eq $selectedIdx) { "> " } else { "  " }
                $firstExe = $item.Executables[0].RelativePath
                $lineText = "{0}[{1}] {2}  ->  {3} ({4} exe)" -f $prefix, ($i + 1), $item.Name, $firstExe, $item.Executables.Count
                $padded = Pad-Line -Text $lineText -Width $winWidth
                if ($i -eq $selectedIdx) {
                    Write-Host $padded -ForegroundColor Black -BackgroundColor Cyan
                }
                else {
                    Write-Host $padded -ForegroundColor Gray
                }
            }
            else {
                Write-Host (Pad-Line -Text "" -Width $winWidth)
            }
        }

        Write-Host (Pad-Line -Text "" -Width $winWidth)

        $key = [Console]::ReadKey($true)
        # Drain rapid typing before re-rendering.
        while ($true) {
            if ($key.Key -eq [ConsoleKey]::Enter) {
                if ($items.Count -gt 0) {
                    [Console]::SetCursorPosition(0, $startTop + $totalBlockLines)
                    return $items[$selectedIdx]
                }
                break
            }
            elseif ($key.Key -eq [ConsoleKey]::Escape) {
                if ($query.Length -gt 0) {
                    $query = ""
                    $selectedIdx = 0
                }
                else {
                    [Console]::SetCursorPosition(0, $startTop + $totalBlockLines)
                    return $null
                }
            }
            elseif ($key.Key -eq [ConsoleKey]::UpArrow) {
                if ($items.Count -gt 0) {
                    $selectedIdx = if ($selectedIdx -le 0) { $items.Count - 1 } else { $selectedIdx - 1 }
                }
            }
            elseif ($key.Key -eq [ConsoleKey]::DownArrow) {
                if ($items.Count -gt 0) {
                    $selectedIdx = if ($selectedIdx -ge ($items.Count - 1)) { 0 } else { $selectedIdx + 1 }
                }
            }
            elseif ($key.Key -eq [ConsoleKey]::Tab) {
                if ($items.Count -gt 0) {
                    $query = $items[$selectedIdx].Name
                    $selectedIdx = 0
                }
            }
            elseif ($key.Key -eq [ConsoleKey]::Backspace) {
                if ($query.Length -gt 0) {
                    $query = $query.Substring(0, $query.Length - 1)
                    $selectedIdx = 0
                }
            }
            elseif (-not [char]::IsControl($key.KeyChar)) {
                $query += $key.KeyChar
                $selectedIdx = 0
            }

            if ([Console]::KeyAvailable) {
                $key = [Console]::ReadKey($true)
            }
            else {
                break
            }
        }
    }
}

Ensure-Directory -Path $WorkRoot
$gameIndex = Build-GameIndex
if ($gameIndex.Count -eq 0) {
    Write-Host "[!] Khong co du lieu game nao de tim kiem." -ForegroundColor Red
    exit 1
}

$selectedGame = $null

if ([string]::IsNullOrWhiteSpace($Game)) {
    if ($ListOnly) {
        Write-Host "[!] Can truyen -Game khi dung -ListOnly." -ForegroundColor Red
        exit 1
    }
    $selectedGame = Select-GameInteractive -Index $gameIndex
    if ($null -eq $selectedGame) {
        Write-Host "[*] Da huy." -ForegroundColor DarkGray
        exit 0
    }
}
else {
    $res = Search-Games -Index $gameIndex -Query $Game -Limit 15
    $found = @($res.Items)
    if ($found.Count -eq 0) {
        Write-Host "[!] Khong tim thay game hoac goi y nao cho '$Game'." -ForegroundColor Yellow
        exit 1
    }

    Write-Host ""
    if ($res.IsFuzzy) {
        Write-Host "Khong khop chinh xac '$Game'. Goi y gan giong nhat ($($found.Count) game):" -ForegroundColor Yellow
    }
    else {
        Write-Host "Ket qua tim thay ($($found.Count) game):" -ForegroundColor Green
    }

    for ($i = 0; $i -lt $found.Count; $i++) {
        $item = $found[$i]
        Write-Host ("  [{0}] {1}  ->  {2} ({3} exe)" -f ($i + 1), $item.Name, $item.Executables[0].RelativePath, $item.Executables.Count)
    }

    if ($ListOnly) {
        exit 0
    }

    if ($found.Count -eq 1 -and (-not $res.IsFuzzy)) {
        $selectedGame = $found[0]
    }
    else {
        $choice = Read-Host "`nChon so thu tu game [mac dinh: 1]"
        if ([string]::IsNullOrWhiteSpace($choice)) {
            $selectedGame = $found[0]
        }
        else {
            $idx = 0
            if (-not [int]::TryParse($choice, [ref]$idx) -or $idx -lt 1 -or $idx -gt $found.Count) {
                Write-Host "[!] Lua chon khong hop le." -ForegroundColor Red
                exit 1
            }
            $selectedGame = $found[$idx - 1]
        }
    }
}

$exeOptions = @($selectedGame.Executables)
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
    Write-Host "[+] Game     : $($selectedGame.Name) (ID: $($selectedGame.Id))" -ForegroundColor Green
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
