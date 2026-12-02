# أيقونة Findo: عدسة على شكل شخصية صغيرة بعينين تبحثان، فوق مربع مدوّر بلون البرنامج المرجاني
# تُشغَّل مرة واحدة وتحفظ app.ico في المشروع. مع -Preview تحفظ أيضاً صورة معاينة لكل الأحجام
param([string]$Preview)
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot "app.ico"
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @()

function C($hex, $a = 255) { $c = [Drawing.ColorTranslator]::FromHtml($hex); [Drawing.Color]::FromArgb($a, $c) }
function F($v) { [single]$v }
function Circle($g, $brush, $x, $y, $r) { $g.FillEllipse($brush, (F ($x - $r)), (F ($y - $r)), (F (2 * $r)), (F (2 * $r))) }

function Draw-Icon($s) {
    $bmp = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $ink = C "#2A1F33"

    # الخلفية: مربع بزوايا مدوّرة وتدرّج مرجاني من أعلى لأسفل
    $m = if ($s -le 24) { 0 } else { 0.04 * $s }
    $w = $s - 2 * $m; $rad = 0.24 * $w
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    $path.AddArc((F $m), (F $m), (F (2 * $rad)), (F (2 * $rad)), 180, 90)
    $path.AddArc((F ($m + $w - 2 * $rad)), (F $m), (F (2 * $rad)), (F (2 * $rad)), 270, 90)
    $path.AddArc((F ($m + $w - 2 * $rad)), (F ($m + $w - 2 * $rad)), (F (2 * $rad)), (F (2 * $rad)), 0, 90)
    $path.AddArc((F $m), (F ($m + $w - 2 * $rad)), (F (2 * $rad)), (F (2 * $rad)), 90, 90)
    $path.CloseFigure()
    $bgRect = New-Object Drawing.RectangleF (F $m), (F $m), (F $w), (F $w)
    $bg = New-Object Drawing.Drawing2D.LinearGradientBrush $bgRect, (C "#F2956E"), (C "#C8553D"), 90.0
    $g.FillPath($bg, $path)

    # العدسة والمقبض
    $cx = 0.44 * $s; $cy = 0.43 * $s; $r = 0.25 * $s
    if ($s -le 24) { $cx = 0.42 * $s; $cy = 0.42 * $s; $r = 0.30 * $s } # عدسة أكبر في الأحجام الصغيرة حتى تظهر العينان
    $ring = [Math]::Max(1.5, 0.075 * $s)
    $hp = New-Object Drawing.Pen $ink, ([single][Math]::Max(2.4, 0.13 * $s))
    $hp.StartCap = 'Round'; $hp.EndCap = 'Round'
    $d = ($r + $ring * 0.4) * 0.7071
    $g.DrawLine($hp, (F ($cx + $d)), (F ($cy + $d)), (F (0.80 * $s)), (F (0.80 * $s)))
    Circle $g (New-Object Drawing.SolidBrush (C "#FFFFFF")) $cx $cy $r
    $rp = New-Object Drawing.Pen $ink, ([single]$ring)
    $g.DrawEllipse($rp, (F ($cx - $r)), (F ($cy - $r)), (F (2 * $r)), (F (2 * $r)))

    # العينان تنظران إلى أعلى اليمين (تبحثان). في 16 بكسل نقطتان فقط
    $inkB = New-Object Drawing.SolidBrush $ink
    $ex = 0.40 * $r; $ey = $cy - 0.05 * $r
    $er = [Math]::Max(0.9, 0.24 * $r)
    $px = 0.07 * $r; $py = -0.07 * $r
    Circle $g $inkB ($cx - $ex + $px) ($ey + $py) $er
    Circle $g $inkB ($cx + $ex + $px) ($ey + $py) $er
    if ($s -ge 32) {
        # لمعة صغيرة في كل عين، وابتسامة خفيفة
        $wB = New-Object Drawing.SolidBrush (C "#FFFFFF")
        $gr = 0.34 * $er
        Circle $g $wB ($cx - $ex + $px + 0.35 * $er) ($ey + $py - 0.35 * $er) $gr
        Circle $g $wB ($cx + $ex + $px + 0.35 * $er) ($ey + $py - 0.35 * $er) $gr
        $sp = New-Object Drawing.Pen $ink, ([single](0.055 * $s))
        $sp.StartCap = 'Round'; $sp.EndCap = 'Round'
        $sr = 0.30 * $r
        $g.DrawArc($sp, (F ($cx - $sr + $px)), (F ($cy + 0.05 * $r)), (F (2 * $sr)), (F (1.3 * $sr)), 30, 120)
    }
    # نجمة صغيرة (وجدتُه!) في الزاوية العليا اليمنى للأحجام الكبيرة
    if ($s -ge 40) {
        $st = New-Object Drawing.SolidBrush (C "#FFF3D6")
        $sx = 0.80 * $s; $sy = 0.20 * $s; $so = 0.085 * $s; $si = 0.022 * $s
        $pts = for ($k = 0; $k -lt 8; $k++) { $a = [Math]::PI / 4 * $k - [Math]::PI / 2; $rr = if ($k % 2) { $si } else { $so }; New-Object Drawing.PointF (F ($sx + $rr * [Math]::Cos($a))), (F ($sy + $rr * [Math]::Sin($a))) }
        $g.FillPolygon($st, [Drawing.PointF[]]$pts)
    }
    $g.Dispose()
    $bmp
}

$bmps = foreach ($s in $sizes) { Draw-Icon $s }

if ($Preview) {
    # معاينة: كل الأحجام بحجمها الحقيقي على خلفية فاتحة وداكنة، ثم 256 مكبّرة
    $pw = 900; $ph = 420
    $pv = New-Object Drawing.Bitmap $pw, $ph
    $pg = [Drawing.Graphics]::FromImage($pv)
    $pg.FillRectangle((New-Object Drawing.SolidBrush (C "#F4F6F8")), 0, 0, $pw, 140)
    $pg.FillRectangle((New-Object Drawing.SolidBrush (C "#202020")), 0, 140, $pw, 140)
    $pg.FillRectangle((New-Object Drawing.SolidBrush (C "#FFFFFF")), 0, 280, $pw, 140)
    $x = 10
    for ($i = 0; $i -lt $sizes.Count - 2; $i++) { $b = $bmps[$i]; $pg.DrawImage($b, $x, 20); $pg.DrawImage($b, $x, 160); $x += $b.Width + 14 }
    $pg.InterpolationMode = 'NearestNeighbor'
    $pg.DrawImage($bmps[0], 10, 300, 96, 96); $pg.DrawImage($bmps[3], 120, 300, 96, 96)
    $pg.InterpolationMode = 'HighQualityBicubic'
    $pg.DrawImage($bmps[$sizes.Count - 1], 620, 10, 256, 256)
    $pg.DrawImage($bmps[$sizes.Count - 2], 480, 150, 128, 128)
    $pg.Dispose(); $pv.Save($Preview); $pv.Dispose()
}

foreach ($bmp in $bmps) {
    $s = $bmp.Width
    $ms = New-Object IO.MemoryStream
    if ($s -ge 256) { $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png) }
    else {
        # صيغة DIB التقليدية: ترويسة + بكسلات BGRA من الأسفل للأعلى + قناع AND فارغ
        $bw = New-Object IO.BinaryWriter $ms
        $bw.Write([uint32]40); $bw.Write([int32]$s); $bw.Write([int32]($s * 2)); $bw.Write([uint16]1); $bw.Write([uint16]32)
        $bw.Write([uint32]0); $bw.Write([uint32]0); $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([uint32]0); $bw.Write([uint32]0)
        for ($y = $s - 1; $y -ge 0; $y--) { for ($x = 0; $x -lt $s; $x++) { $p = $bmp.GetPixel($x, $y); $bw.Write([byte]$p.B); $bw.Write([byte]$p.G); $bw.Write([byte]$p.R); $bw.Write([byte]$p.A) } }
        $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
        $bw.Write((New-Object byte[] ($maskRow * $s)))
        $bw.Flush()
    }
    $pngs += , $ms.ToArray()
    $bmp.Dispose()
}

# ملف ICO بصور PNG داخلية (مدعوم منذ ويندوز فيستا)
$fs = [IO.File]::Create($out)
$w = New-Object IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = $pngs[$i]
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$d.Length); $w.Write([uint32]$offset)
    $offset += $d.Length
}
foreach ($d in $pngs) { $w.Write($d) }
$w.Close()
"icon: $out"
