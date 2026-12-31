$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $root 'artifacts\transcribe-smoke'
[void][IO.Directory]::CreateDirectory($dir)
Add-Type -AssemblyName System.Speech
$voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
try {
    $voice.SetOutputToWaveFile((Join-Path $dir 'demo.wav'))
    if ($voice.Voice.Culture.Name -like 'zh*') { $voice.Speak('你好，欢迎使用映集。这是一次本地视频语音识别测试。') }
    else { $voice.Speak('Welcome to the local speech recognition test. This is a sample video.') }
} finally { $voice.Dispose() }
@'
import sys
from pathlib import Path
import av
import numpy as np

folder = Path(sys.argv[1])
with av.open(str(folder/'demo.wav')) as src, av.open(str(folder/'demo.mp4'),'w') as dst:
    audio = dst.add_stream('aac', rate=24000)
    video = dst.add_stream('mpeg4', rate=5)
    video.width, video.height, video.pix_fmt = 160, 90, 'yuv420p'
    for i in range(35):
        frame = av.VideoFrame.from_ndarray(np.zeros((90,160,3), dtype=np.uint8), format='rgb24')
        frame.pts = i
        dst.mux(video.encode(frame))
    dst.mux(video.encode())
    for frame in src.decode(audio=0):
        dst.mux(audio.encode(frame))
    dst.mux(audio.encode())
'@ | & (Join-Path $root '.venv\Scripts\python.exe') - $dir
if ($LASTEXITCODE -ne 0) { throw 'Speech fixture generation failed.' }
