# Speaks the tutorial with a voice of Windows and writes narration.wav, with every line at its place in the film.
# If ffmpeg is installed, it also makes KarshCMS-Tutorial-Voice.mp4.
param([string]$Voice = '')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$here = $PSScriptRoot
$speak = New-Object System.Speech.Synthesis.SpeechSynthesizer
$voices = $speak.GetInstalledVoices() | Where-Object { $_.Enabled } | ForEach-Object { $_.VoiceInfo }
if (-not $Voice) { $Voice = ($voices | Where-Object { $_.Culture.Name -eq 'en-IN' } | Select-Object -First 1).Name }
if (-not $Voice) { $Voice = ($voices | Where-Object { $_.Culture.Name -like 'en*' } | Select-Object -First 1).Name }
if (-not $Voice) { Write-Host 'No English voice is installed. Add one in Windows: Settings, Time and language, Speech.' -ForegroundColor Red; exit 1 }
$speak.SelectVoice($Voice)
Write-Host "Voice: $Voice. Others: $(($voices | ForEach-Object Name) -join ', ')"
$rate = 44100
$form = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo($rate, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
$lines = Get-Content (Join-Path $here 'lines.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$last = $lines[$lines.Count - 1]
$all = New-Object byte[] ([int](($last.at + $last.max + 3) * $rate) * 2)
$n = 0
foreach ($l in $lines) {
    # A line that takes too long is spoken again a little faster.
    foreach ($fast in 0, 1, 2, 3, 4, 5) {
        $mem = New-Object System.IO.MemoryStream
        $speak.Rate = $fast
        $speak.SetOutputToAudioStream($mem, $form)
        $speak.Speak($l.say.Replace('Karsh CMS', 'Karsh C M S'))
        $speak.SetOutputToNull()
        $pcm = $mem.ToArray()
        if ($pcm.Length / 2 / $rate -le $l.max + 0.3) { break }
    }
    $at = [int]($l.at * $rate) * 2
    [Array]::Copy($pcm, 0, $all, $at, [Math]::Min($pcm.Length, $all.Length - $at))
    $n++; Write-Progress -Activity 'Speaking' -Status $l.say -PercentComplete (100 * $n / $lines.Count)
}
$file = Join-Path $here 'narration.wav'
$out = New-Object System.IO.BinaryWriter([System.IO.File]::Create($file))
$out.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $out.Write([int](36 + $all.Length)); $out.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt ')); $out.Write([int]16); $out.Write([int16]1); $out.Write([int16]1)
$out.Write([int]$rate); $out.Write([int]($rate * 2)); $out.Write([int16]2); $out.Write([int16]16); $out.Write([Text.Encoding]::ASCII.GetBytes('data')); $out.Write([int]$all.Length); $out.Write($all); $out.Close()
Write-Host "Ready: $file" -ForegroundColor Green
if (Get-Command ffmpeg -ErrorAction SilentlyContinue) {
    & ffmpeg -y -loglevel error -i (Join-Path $here 'KarshCMS-Tutorial.mp4') -i $file -filter_complex '[0:a]volume=0.35[m];[1:a]volume=1.6[v];[m][v]amix=inputs=2:duration=first:normalize=0[a]' -map 0:v -map '[a]' -c:v copy -c:a aac -b:a 192k (Join-Path $here 'KarshCMS-Tutorial-Voice.mp4')
    if ($LASTEXITCODE -eq 0) { Write-Host 'Ready: KarshCMS-Tutorial-Voice.mp4' -ForegroundColor Green }
} else { Write-Host 'Tell Claude "voice is ready" to put it into the film.' }
