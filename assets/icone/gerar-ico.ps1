# Gera assets/icone/killpilot.ico (16, 24, 32, 48 e 256 px) seguindo o DESIGN.md:
#   16: derivado do desenho de 32 sem o rosto (o killpilot-16.svg do pacote é um molde quebrado)
#   32: SVG desenhado à mão, renderizado no tamanho exato pelo Edge (sem escala)
#   24: o desenho de 32 px em 24 px
#   48 e 256: reduções da arte original
# Requisitos: Microsoft Edge e Windows PowerShell 5.1 (System.Drawing).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$pasta = $PSScriptRoot
$tmp = Join-Path ([IO.Path]::GetTempPath()) 'killpilot-ico'
New-Item -ItemType Directory -Force $tmp | Out-Null
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"

function Render-Svg([string]$svg, [int]$tam) {
    $html = Join-Path $tmp "r$tam-$([IO.Path]::GetFileNameWithoutExtension($svg)).html"
    $png = [IO.Path]::ChangeExtension($html, '.png')
    $uri = ([Uri](Resolve-Path $svg).Path).AbsoluteUri
    "<html><body style='margin:0;background:transparent'><img src='$uri' style='position:absolute;left:0;top:0;width:${tam}px;height:${tam}px'></body></html>" | Set-Content $html -Encoding UTF8
    & $edge --headless --disable-gpu --hide-scrollbars --force-device-scale-factor=1 --default-background-color=00000000 `
        --window-size=400,400 --screenshot="$png" ([Uri]$html).AbsoluteUri | Out-Null
    $grande = [Drawing.Bitmap]::FromFile($png)
    $bmp = $grande.Clone([Drawing.Rectangle]::new(0, 0, $tam, $tam), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $grande.Dispose()
    return $bmp
}

function Reduzir([string]$origem, [int]$tam) {
    $src = [Drawing.Image]::FromFile($origem)
    $bmp = New-Object Drawing.Bitmap $tam, $tam, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'HighQuality'; $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($src, 0, 0, $tam, $tam); $g.Dispose(); $src.Dispose()
    return $bmp
}

$original = Join-Path $pasta 'killpilot-256-plus-original.png'
$imagens = [ordered]@{
    '16'  = Render-Svg (Join-Path $pasta 'killpilot-16-derivado.svg') 16
    '24'  = Render-Svg (Join-Path $pasta 'killpilot-32.svg') 24
    '32'  = Render-Svg (Join-Path $pasta 'killpilot-32.svg') 32
    '48'  = Reduzir $original 48
    '256' = Reduzir $original 256
}

# Monta o .ico com cada imagem em PNG.
$blobs = @{}
foreach ($t in $imagens.Keys) {
    $ms = New-Object IO.MemoryStream
    $imagens[$t].Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $blobs[$t] = $ms.ToArray(); $ms.Dispose()
}
$saida = Join-Path $pasta 'killpilot.ico'
$fs = [IO.File]::Create($saida); $bw = New-Object IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$imagens.Count)
$offset = 6 + 16 * $imagens.Count
foreach ($t in $imagens.Keys) {
    $b = if ($t -eq "256") { 0 } else { [int]$t }
    $bw.Write([byte]$b); $bw.Write([byte]$b); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$blobs[$t].Length); $bw.Write([uint32]$offset)
    $offset += $blobs[$t].Length
}
foreach ($t in $imagens.Keys) { $bw.Write($blobs[$t]) }
$bw.Close(); $fs.Close()
# Cópias PNG de cada tamanho para conferência visual.
foreach ($t in $imagens.Keys) { [IO.File]::WriteAllBytes((Join-Path $tmp "icone-$t.png"), $blobs[$t]) }
"Gerado: $saida"
