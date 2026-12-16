<#
.SYNOPSIS
    Offline AGS v4.0 audio mastering and loudness verification utility for SE220_ThietKeGame_.
.DESCRIPTION
    - Scans WAV assets in Assets/_Project/Audio/ReferenceFeedback and Assets/_Project/Features/BossDeath/Audio.
    - Masters any WAV exceeding -3.0 dBFS peak down to <= -3.2 dBFS peak (44100 Hz, 16-bit PCM RIFF/WAVE).
      Applies a 60 Hz high-pass filter before peak measurement on short non-looping SFX (< 1.5s) to clear sub-bass DC mud.
    - Resamples 48000 Hz BossDeath OGG tracks (DeathArena_intro.ogg, DeathArena_loop.ogg) to 44100 Hz and attenuates
      hot music loops to target -16.0 LUFS integrated / <= -1.0 dBTP true peak without dynamic pumping.
    - Logs EBU R128 integrated LUFS and true peak for all project OGG files.
    - Verifies every modified file via `python .ags/cli.py media check audio <file> --no-receipt` before atomic replace,
      preserving exact filenames so Unity .meta GUIDs never change.
.EXAMPLE
    pwsh -NoProfile -File tools/MasterAudioAssets.ps1
    pwsh -NoProfile -File tools/MasterAudioAssets.ps1 -VerifyOnly
#>
[CmdletBinding()]
param(
    [switch]$VerifyOnly,
    [double]$MaxAllowedPeakDbfs = -3.0,
    [double]$TargetPeakDbfs = -3.2,
    [double]$TargetMusicLufs = -16.0,
    [double]$MaxTruePeakDbtp = -1.0,
    [int]$TargetSampleRateHz = 44100
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$agsCli = Join-Path $repoRoot '.ags\cli.py'
if (-not (Test-Path $agsCli)) {
    $fallbackAgsCli = 'D:\thietkegame\.ags\cli.py'
    if (Test-Path $fallbackAgsCli) {
        $agsCli = $fallbackAgsCli
    }
}

if (-not (Get-Command ffmpeg -ErrorAction SilentlyContinue)) {
    throw "ffmpeg is required on PATH to master and measure audio assets."
}
if (-not (Test-Path $agsCli)) {
    throw "AGS CLI not found at $agsCli"
}

function Invoke-AgsAudioCheck {
    param([string]$FilePath)
    $jsonText = & python $agsCli media check audio $FilePath --no-receipt 2>&1
    if ($LASTEXITCODE -ne 0) {
        return [pscustomobject]@{ status = 'FAIL'; raw = ($jsonText -join "`n"); metrics = $null; issues = @('CLI returned non-zero') }
    }
    return ($jsonText -join "`n") | ConvertFrom-Json
}

function Measure-MaxVolumeDb {
    param(
        [string]$FilePath,
        [string]$PreFilter = ''
    )
    # Use 32-bit float pipeline + astats so peaks > 0 dBFS after IIR HPF are measured unclipped.
    $af = if ([string]::IsNullOrWhiteSpace($PreFilter)) {
        'aformat=sample_fmts=fltp,astats=metadata=0:reset=0'
    } else {
        "aformat=sample_fmts=fltp,$PreFilter,astats=metadata=0:reset=0"
    }
    $out = (& ffmpeg -hide_banner -nostats -i $FilePath -af $af -f null - 2>&1) -join "`n"
    $overallIdx = $out.LastIndexOf('Overall')
    $tail = if ($overallIdx -ge 0) { $out.Substring($overallIdx) } else { $out }
    $match = [regex]::Match($tail, 'Peak level dB:\s*(-?[0-9]+(?:\.[0-9]+)?)')
    if (-not $match.Success) {
        throw "Could not parse Peak level dB from ffmpeg astats for $FilePath"
    }
    return [double]$match.Groups[1].Value
}

function Measure-EbuR128 {
    param([string]$FilePath)
    $out = (& ffmpeg -hide_banner -nostats -i $FilePath -af 'ebur128=peak=true' -f null - 2>&1) -join "`n"
    $summaryIdx = $out.LastIndexOf('Summary:')
    $tail = if ($summaryIdx -ge 0) { $out.Substring($summaryIdx) } else { $out }
    $iMatch = [regex]::Match($tail, 'I:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*LUFS')
    $lraMatch = [regex]::Match($tail, 'LRA:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*LU')
    $tpMatch = [regex]::Match($tail, 'True peak:[\s\S]*?Peak:\s*(-?[0-9]+(?:\.[0-9]+)?)\s*dBFS')
    if (-not $iMatch.Success -or -not $tpMatch.Success) {
        throw "Could not parse EBU R128 summary for $FilePath"
    }
    return [pscustomobject]@{
        IntegratedLufs = [double]$iMatch.Groups[1].Value
        LraLu          = if ($lraMatch.Success) { [double]$lraMatch.Groups[1].Value } else { 0.0 }
        TruePeakDbtp   = [double]$tpMatch.Groups[1].Value
    }
}

$wavFolders = @(
    (Join-Path $repoRoot 'Assets\_Project\Audio\ReferenceFeedback'),
    (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio'),
    (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\Phase2')
)

$wavFiles = @()
foreach ($folder in $wavFolders) {
    if (Test-Path $folder) {
        $wavFiles += Get-ChildItem -Path $folder -Filter '*.wav' -File | Sort-Object Name
    }
}

$tempDir = Join-Path ([System.IO.Path]::GetTempPath()) ("ags_audio_master_" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

$modifiedCount = 0
$wavReport = @()
$oggReport = @()

try {
    Write-Host "=== WAV Mastering & Verification ($($wavFiles.Count) files) ==="
    foreach ($file in $wavFiles) {
        $rel = [System.IO.Path]::GetRelativePath($repoRoot, $file.FullName).Replace('\', '/')
        $before = Invoke-AgsAudioCheck -FilePath $file.FullName
        if ($before.status -ne 'PASS') {
            throw "Baseline audio check failed for $rel`: $($before.issues -join '; ')"
        }

        $peakBefore = [double]$before.metrics.peak_dbfs
        $rateBefore = [int]$before.metrics.sample_rate_hz
        $durMs = [double]$before.metrics.duration_ms
        $isLoop = $file.Name -match '(?i)loop|ambient'
        $isShortSfx = ($durMs -lt 1500.0) -and (-not $isLoop)
        $needsMaster = ($peakBefore -gt $MaxAllowedPeakDbfs) -or ($rateBefore -ne $TargetSampleRateHz)

        if (-not $VerifyOnly -and $needsMaster) {
            $preFilter = if ($isShortSfx) { 'highpass=f=60' } else { '' }
            $measuredPeak = Measure-MaxVolumeDb -FilePath $file.FullName -PreFilter $preFilter
            $gainDb = [math]::Round($TargetPeakDbfs - $measuredPeak, 3)
            if ($gainDb -gt 0.0) {
                $gainDb = 0.0
            }

            $filterChain = if ($isShortSfx) {
                "aformat=sample_fmts=fltp,highpass=f=60,volume=${gainDb}dB"
            } else {
                "aformat=sample_fmts=fltp,volume=${gainDb}dB"
            }

            $tmpOut = Join-Path $tempDir $file.Name
            & ffmpeg -hide_banner -loglevel error -y -i $file.FullName `
                -af $filterChain -ar $TargetSampleRateHz -c:a pcm_s16le `
                -map_metadata -1 -fflags +bitexact $tmpOut
            if ($LASTEXITCODE -ne 0 -or -not (Test-Path $tmpOut)) {
                throw "ffmpeg failed while mastering $rel"
            }

            $after = Invoke-AgsAudioCheck -FilePath $tmpOut
            if ($after.status -ne 'PASS') {
                throw "Mastered WAV failed AGS audio check ($rel): $($after.issues -join '; ')"
            }
            if ([double]$after.metrics.peak_dbfs -gt $MaxAllowedPeakDbfs) {
                throw "Mastered WAV still exceeds $MaxAllowedPeakDbfs dBFS ($rel): $($after.metrics.peak_dbfs) dBFS"
            }
            if ([int]$after.metrics.sample_rate_hz -ne $TargetSampleRateHz) {
                throw "Mastered WAV sample rate mismatch ($rel): $($after.metrics.sample_rate_hz) Hz"
            }
            if ([double]$after.metrics.leading_silence_ms -gt 25.0) {
                throw "Mastered WAV leading silence > 25ms ($rel): $($after.metrics.leading_silence_ms) ms"
            }

            [System.IO.File]::Copy($tmpOut, $file.FullName, $true)
            $modifiedCount++
            $wavReport += [pscustomobject]@{
                File            = $rel
                Action          = if ($isShortSfx) { "MASTERED (HPF60 + ${gainDb}dB)" } else { "MASTERED (${gainDb}dB)" }
                PeakBefore      = $peakBefore
                PeakAfter       = [double]$after.metrics.peak_dbfs
                RmsAfter        = [double]$after.metrics.rms_dbfs
                SampleRateHz    = [int]$after.metrics.sample_rate_hz
                LeadSilenceMs   = [double]$after.metrics.leading_silence_ms
                LoopSeamDelta   = [double]$after.metrics.loop_seam_delta
                Status          = $after.status
            }
        }
        else {
            $wavReport += [pscustomobject]@{
                File            = $rel
                Action          = 'OK (unchanged)'
                PeakBefore      = $peakBefore
                PeakAfter       = $peakBefore
                RmsAfter        = [double]$before.metrics.rms_dbfs
                SampleRateHz    = $rateBefore
                LeadSilenceMs   = [double]$before.metrics.leading_silence_ms
                LoopSeamDelta   = [double]$before.metrics.loop_seam_delta
                Status          = $before.status
            }
        }
    }

    $oggFiles = @(
        @{ Path = (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\DeathArena_intro.ogg'); Role = 'music_intro'; TargetLufs = -18.5; MaxTp = -1.5; ResampleIfNeeded = $true; AttenuateHotMusic = $false },
        @{ Path = (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\DeathArena_loop.ogg');  Role = 'music_loop';  TargetLufs = -16.0; MaxTp = -1.0; ResampleIfNeeded = $true; AttenuateHotMusic = $true  },
        @{ Path = (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\death_arena_amb.ogg');  Role = 'ambience';    TargetLufs = -22.0; MaxTp = -3.0; ResampleIfNeeded = $false; AttenuateHotMusic = $false }
    )
    $p2Oggs = @(
        @{ Path = (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\Phase2\mus_boss2_eclipse_intro_01.ogg');   Role = 'music_intro';     TargetLufs = -17.2; MaxTp = -2.5; ResampleIfNeeded = $true; AttenuateHotMusic = $false },
        @{ Path = (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\Phase2\mus_boss2_eclipse_loop_01.ogg');    Role = 'music_loop';      TargetLufs = -16.5; MaxTp = -2.5; ResampleIfNeeded = $true; AttenuateHotMusic = $false },
        @{ Path = (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\Phase2\mus_boss2_overdrive_stem_01.ogg');  Role = 'music_overdrive'; TargetLufs = -17.5; MaxTp = -4.0; ResampleIfNeeded = $true; AttenuateHotMusic = $false },
        @{ Path = (Join-Path $repoRoot 'Assets\_Project\Features\BossDeath\Audio\Phase2\amb_boss2_eclipse_storm_01.ogg');   Role = 'ambience';        TargetLufs = -23.5; MaxTp = -4.0; ResampleIfNeeded = $true; AttenuateHotMusic = $false }
    )
    foreach ($p2 in $p2Oggs) {
        if (Test-Path $p2.Path) { $oggFiles += $p2 }
    }

    Write-Host "`n=== OGG Resampling & EBU R128 Loudness Verification ($($oggFiles.Count) files) ==="
    foreach ($spec in $oggFiles) {
        $oggPath = $spec.Path
        if (-not (Test-Path $oggPath)) {
            throw "Expected OGG file missing: $oggPath"
        }
        $rel = [System.IO.Path]::GetRelativePath($repoRoot, $oggPath).Replace('\', '/')
        $beforeCheck = Invoke-AgsAudioCheck -FilePath $oggPath
        if ($beforeCheck.status -ne 'PASS') {
            throw "Baseline OGG check failed for $rel"
        }
        $ebuBefore = Measure-EbuR128 -FilePath $oggPath
        $rateBefore = [int]$beforeCheck.metrics.sample_rate_hz

        $needsResample = $spec.ResampleIfNeeded -and ($rateBefore -ne $TargetSampleRateHz)
        $needsAtten = $spec.AttenuateHotMusic -and (
            ($ebuBefore.IntegratedLufs -gt ($TargetMusicLufs + 0.5)) -or
            ($ebuBefore.TruePeakDbtp -gt $MaxTruePeakDbtp)
        )

        if (-not $VerifyOnly -and ($needsResample -or $needsAtten)) {
            $gainDb = 0.0
            if ($spec.AttenuateHotMusic) {
                $gainForLufs = $TargetMusicLufs - $ebuBefore.IntegratedLufs
                $gainForPeak = ($MaxTruePeakDbtp - 0.5) - $ebuBefore.TruePeakDbtp
                $gainDb = [math]::Round([math]::Min(0.0, [math]::Min($gainForLufs, $gainForPeak)), 2)
            }

            $tmpOgg = Join-Path $tempDir ([System.IO.Path]::GetFileName($oggPath))
            $argsList = @('-hide_banner', '-loglevel', 'error', '-y', '-i', $oggPath)
            if ($gainDb -lt -0.05) {
                $argsList += @('-af', "volume=${gainDb}dB")
            }
            $argsList += @('-ar', "$TargetSampleRateHz", '-c:a', 'libvorbis', '-q:a', '6', $tmpOgg)

            & ffmpeg @argsList
            if ($LASTEXITCODE -ne 0 -or -not (Test-Path $tmpOgg)) {
                throw "ffmpeg failed while mastering OGG $rel"
            }

            $afterCheck = Invoke-AgsAudioCheck -FilePath $tmpOgg
            if ($afterCheck.status -ne 'PASS' -or [int]$afterCheck.metrics.sample_rate_hz -ne $TargetSampleRateHz) {
                throw "Mastered OGG failed AGS check ($rel): status=$($afterCheck.status) rate=$($afterCheck.metrics.sample_rate_hz)"
            }
            $ebuAfter = Measure-EbuR128 -FilePath $tmpOgg
            if ($ebuAfter.TruePeakDbtp -gt $MaxTruePeakDbtp) {
                throw "Mastered OGG exceeds true peak ceiling ($rel): $($ebuAfter.TruePeakDbtp) dBTP"
            }

            [System.IO.File]::Copy($tmpOgg, $oggPath, $true)
            $modifiedCount++
            $oggReport += [pscustomobject]@{
                File            = $rel
                Role            = $spec.Role
                Action          = if ($gainDb -lt -0.05) { "RESAMPLED 44.1kHz + ${gainDb}dB" } else { 'RESAMPLED 44.1kHz' }
                SampleRateHz    = [int]$afterCheck.metrics.sample_rate_hz
                LufsBefore      = $ebuBefore.IntegratedLufs
                LufsAfter       = $ebuAfter.IntegratedLufs
                TruePeakAfter   = $ebuAfter.TruePeakDbtp
                LraLu           = $ebuAfter.LraLu
                Status          = $afterCheck.status
            }
        }
        else {
            $oggReport += [pscustomobject]@{
                File            = $rel
                Role            = $spec.Role
                Action          = 'MEASURED (unchanged)'
                SampleRateHz    = $rateBefore
                LufsBefore      = $ebuBefore.IntegratedLufs
                LufsAfter       = $ebuBefore.IntegratedLufs
                TruePeakAfter   = $ebuBefore.TruePeakDbtp
                LraLu           = $ebuBefore.LraLu
                Status          = $beforeCheck.status
            }
        }
    }

    Write-Host "`n--- WAV Summary ---"
    $wavReport | Format-Table -AutoSize | Out-String | Write-Host
    Write-Host "--- OGG Summary ---"
    $oggReport | Format-Table -AutoSize | Out-String | Write-Host
    Write-Host "Total audio files modified: $modifiedCount"
}
finally {
    if (Test-Path $tempDir) {
        Remove-Item -Path $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
