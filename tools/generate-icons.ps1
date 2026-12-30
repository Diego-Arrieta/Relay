# Generates the minimalist Blue & Orange icon set for Stream.
# Draws each icon in a 32x32 logical space at 4x supersampling (128x128) and downsamples
# to 32x32 and 16x16 PNGs optimized for both AutoCAD Dark and Light ribbon themes.
Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path $PSScriptRoot -Parent
$outDir = Join-Path $repoRoot "src\Stream.UI\Resources\Icons"
if (-not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Path $outDir | Out-Null
}

# Minimalist Engineering Blue & Orange Palette
$C_BlueStroke  = [System.Drawing.Color]::FromArgb(255,  24,  92, 178) # #185CB2
$C_BlueMid     = [System.Drawing.Color]::FromArgb(255,  43, 125, 224) # #2B7DE0
$C_BlueLight   = [System.Drawing.Color]::FromArgb(255,  88, 160, 245) # #58A0F5
$C_BlueFill    = [System.Drawing.Color]::FromArgb(245, 218, 236, 255) # #DAECFF
$C_BlueFillAlt = [System.Drawing.Color]::FromArgb(235, 190, 219, 252) # #BEDBFC
$C_Orange      = [System.Drawing.Color]::FromArgb(255, 242, 114,  28) # #F2721C
$C_OrangeDark  = [System.Drawing.Color]::FromArgb(255, 214,  88,  14) # #D6580E
$C_OrangeSoft  = [System.Drawing.Color]::FromArgb(245, 255, 218, 186) # #FFDABA
$C_White       = [System.Drawing.Color]::FromArgb(255, 255, 255, 255)

function New-RoundPen([System.Drawing.Color]$color, [double]$width, [double]$s) {
    $pen = New-Object System.Drawing.Pen($color, [float]($width * $s))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap   = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    return $pen
}
function New-Brush([System.Drawing.Color]$color) { return New-Object System.Drawing.SolidBrush($color) }
function New-Pt([double]$x, [double]$y, [double]$s) { return New-Object System.Drawing.PointF([float]($x * $s), [float]($y * $s)) }
function New-Pts([object[]]$pairs, [double]$s) {
    $arr = New-Object System.Drawing.PointF[] $pairs.Count
    for ($i = 0; $i -lt $pairs.Count; $i++) { $arr[$i] = New-Pt $pairs[$i][0] $pairs[$i][1] $s }
    return ,$arr
}
function New-RoundRectPath([double]$x, [double]$y, [double]$w, [double]$h, [double]$r, [double]$s) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $fx = [float]($x * $s); $fy = [float]($y * $s)
    $fw = [float]($w * $s); $fh = [float]($h * $s)
    $d  = [float]([Math]::Min($r * 2.0, [Math]::Min($w, $h)) * $s)
    if ($d -le 0.01) {
        $path.AddRectangle((New-Object System.Drawing.RectangleF($fx, $fy, $fw, $fh)))
    } else {
        $path.AddArc($fx, $fy, $d, $d, 180, 90)
        $path.AddArc($fx + $fw - $d, $fy, $d, $d, 270, 90)
        $path.AddArc($fx + $fw - $d, $fy + $fh - $d, $d, $d, 0, 90)
        $path.AddArc($fx, $fy + $fh - $d, $d, $d, 90, 90)
        $path.CloseFigure()
    }
    return $path
}
function Fill-RoundRect($g, $b, $x, $y, $w, $h, $r, $s) { $p = New-RoundRectPath $x $y $w $h $r $s; $g.FillPath($b, $p); $p.Dispose() }
function Draw-RoundRect($g, $pen, $x, $y, $w, $h, $r, $s) { $p = New-RoundRectPath $x $y $w $h $r $s; $g.DrawPath($pen, $p); $p.Dispose() }
function Fill-Circle($g, $b, $cx, $cy, $r, $s) { $g.FillEllipse($b, [float](($cx - $r) * $s), [float](($cy - $r) * $s), [float](2 * $r * $s), [float](2 * $r * $s)) }
function Draw-Circle($g, $pen, $cx, $cy, $r, $s) { $g.DrawEllipse($pen, [float](($cx - $r) * $s), [float](($cy - $r) * $s), [float](2 * $r * $s), [float](2 * $r * $s)) }

function Draw-Card($g, $x, $y, $w, $h, $s, $sw, [bool]$back = $false) {
    $fill = if ($back) { New-Brush $C_BlueFillAlt } else { New-Brush $C_BlueFill }
    $pen  = if ($back) { New-RoundPen $C_BlueLight ($sw * 0.85) $s } else { New-RoundPen $C_BlueStroke $sw $s }
    Fill-RoundRect $g $fill $x $y $w $h 2.6 $s
    Draw-RoundRect $g $pen  $x $y $w $h 2.6 $s
    $fill.Dispose(); $pen.Dispose()
}

function Draw-FolderBase($g, $s, $sw) {
    $fill = New-Brush $C_BlueFill
    $pen  = New-RoundPen $C_BlueStroke $sw $s
    $pts  = New-Pts @(@(3,7.5),@(11.5,7.5),@(14,10.5),@(29,10.5),@(29,26),@(3,26)) $s
    $g.FillPolygon($fill, $pts)
    $g.DrawPolygon($pen, $pts)
    $fill.Dispose(); $pen.Dispose()
}

function Draw-BadgeDot($g, $cx, $cy, $r, $s, [System.Drawing.Color]$bgCol) {
    $bg = New-Brush $bgCol
    $w  = New-RoundPen $C_White 1.0 $s
    Fill-Circle $g $bg $cx $cy $r $s
    Draw-Circle $g $w  $cx $cy $r $s
    $bg.Dispose(); $w.Dispose()
}

function Save-Icon([string]$name, [scriptblock]$drawFn) {
    $ss = 4.0
    $hi = New-Object System.Drawing.Bitmap(128, 128, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($hi)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    & $drawFn $g $ss 1.9
    $g.Dispose()

    foreach ($sz in @(32, 16)) {
        $out = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $go = [System.Drawing.Graphics]::FromImage($out)
        $go.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $go.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $go.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $go.DrawImage($hi, 0, 0, $sz, $sz)
        $go.Dispose()
        $path = Join-Path $outDir ("{0}_{1}.png" -f $name, $sz)
        $out.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        $out.Dispose()
    }
    $hi.Dispose()
}

# ===========================================================================
# Manager / System Ribbon Icons (6)
# ===========================================================================
Save-Icon "STREAM_MANAGER" {
    param($g, $s, $sw)
    $pLine = New-RoundPen $C_BlueStroke $sw $s
    $g.DrawLine($pLine, (New-Pt 8 10 $s), (New-Pt 18 10 $s))
    $g.DrawLine($pLine, (New-Pt 8 22 $s), (New-Pt 18 22 $s))
    $g.DrawLine($pLine, (New-Pt 18 10 $s), (New-Pt 24 16 $s))
    $g.DrawLine($pLine, (New-Pt 18 22 $s), (New-Pt 24 16 $s))
    $pLine.Dispose()

    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    foreach ($pt in @(@(7,10), @(7,22), @(17,10), @(17,22))) {
        Fill-Circle $g $bf $pt[0] $pt[1] 3.6 $s
        Draw-Circle $g $bp $pt[0] $pt[1] 3.6 $s
    }
    $bf.Dispose(); $bp.Dispose()

    $of = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.4 $s
    Fill-Circle $g $of 24.5 16 5.0 $s
    Draw-Circle $g $op 24.5 16 5.0 $s
    $of.Dispose(); $op.Dispose()
    $w = New-Brush $C_White
    $g.FillPolygon($w, (New-Pts @(@(23.2,13.5),@(27.3,16),@(23.2,18.5)) $s))
    $w.Dispose()
}

Save-Icon "STREAM_PROFILE" {
    param($g, $s, $sw)
    Draw-Card $g 3 4 19 16 $s $sw $true
    Draw-Card $g 7 8 19 16 $s $sw $true
    Draw-Card $g 10 12 19 16 $s $sw $false
    $ob = New-Brush $C_Orange
    Fill-RoundRect $g $ob 13 15 13 3.5 1.5 $s
    $ob.Dispose()
    $bp = New-RoundPen $C_BlueMid 1.6 $s
    $g.DrawLine($bp, (New-Pt 13 21.5 $s), (New-Pt 24 21.5 $s))
    $g.DrawLine($bp, (New-Pt 13 25 $s), (New-Pt 20 25 $s))
    $bp.Dispose()
}

Save-Icon "STREAM_RELOAD" {
    param($g, $s, $sw)
    $pb = New-RoundPen $C_BlueStroke ($sw * 1.35) $s
    $g.DrawArc($pb, [float](5*$s), [float](5*$s), [float](22*$s), [float](22*$s), 200, 140)
    $g.DrawLine($pb, (New-Pt 23 5 $s), (New-Pt 27.5 10.5 $s))
    $g.DrawLine($pb, (New-Pt 21.5 11.2 $s), (New-Pt 27.5 10.5 $s))
    $pb.Dispose()

    $po = New-RoundPen $C_Orange ($sw * 1.35) $s
    $g.DrawArc($po, [float](5*$s), [float](5*$s), [float](22*$s), [float](22*$s), 20, 140)
    $g.DrawLine($po, (New-Pt 9 27 $s), (New-Pt 4.5 21.5 $s))
    $g.DrawLine($po, (New-Pt 10.5 20.8 $s), (New-Pt 4.5 21.5 $s))
    $po.Dispose()
}

Save-Icon "STREAM_IMPORT_FOLDER" {
    param($g, $s, $sw)
    Draw-FolderBase $g $s $sw
    $po = New-RoundPen $C_Orange 2.6 $s
    $g.DrawLine($po, (New-Pt 16 14 $s), (New-Pt 16 23 $s))
    $g.DrawLine($po, (New-Pt 12 19 $s), (New-Pt 16 23 $s))
    $g.DrawLine($po, (New-Pt 20 19 $s), (New-Pt 16 23 $s))
    $po.Dispose()
}

Save-Icon "STREAM_DYNAMO_PLAYER" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 5 25 22 $s $sw $false
    $ob = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.3 $s
    $pts = New-Pts @(@(12.5,10.5),@(22.5,16),@(12.5,21.5)) $s
    $g.FillPolygon($ob, $pts); $g.DrawPolygon($op, $pts)
    $ob.Dispose(); $op.Dispose()
}

Save-Icon "STREAM_LOGS" {
    param($g, $s, $sw)
    Draw-Card $g 5 3.5 20 25 $s $sw $false
    $bp = New-RoundPen $C_BlueMid 1.8 $s
    $g.DrawLine($bp, (New-Pt 9 10 $s), (New-Pt 21 10 $s))
    $g.DrawLine($bp, (New-Pt 9 15 $s), (New-Pt 21 15 $s))
    $g.DrawLine($bp, (New-Pt 9 20 $s), (New-Pt 16.5 20 $s))
    $bp.Dispose()
    Draw-BadgeDot $g 23 23 5.2 $s $C_Orange
}

# ===========================================================================
# Built-in Script Icon Gallery (24)
# ===========================================================================
Save-Icon "ICO_PLAY" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-Circle $g $bf 16 16 12.5 $s; Draw-Circle $g $bp 16 16 12.5 $s
    $bf.Dispose(); $bp.Dispose()
    $ob = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.2 $s
    $pts = New-Pts @(@(12.5,9.5),@(23,16),@(12.5,22.5)) $s
    $g.FillPolygon($ob, $pts); $g.DrawPolygon($op, $pts)
    $ob.Dispose(); $op.Dispose()
}

Save-Icon "ICO_DYNAMO" {
    param($g, $s, $sw)
    $bp = New-RoundPen $C_BlueStroke 2.2 $s
    $g.DrawLine($bp, (New-Pt 7 8 $s), (New-Pt 16 16 $s))
    $g.DrawLine($bp, (New-Pt 7 24 $s), (New-Pt 16 16 $s))
    $g.DrawLine($bp, (New-Pt 16 16 $s), (New-Pt 25 16 $s))
    $bp.Dispose()
    $bf = New-Brush $C_BlueFill; $bs = New-RoundPen $C_BlueStroke 1.8 $s
    Fill-Circle $g $bf 7 8 4.0 $s; Draw-Circle $g $bs 7 8 4.0 $s
    Fill-Circle $g $bf 7 24 4.0 $s; Draw-Circle $g $bs 7 24 4.0 $s
    Fill-Circle $g $bf 25 16 4.2 $s; Draw-Circle $g $bs 25 16 4.2 $s
    $bf.Dispose(); $bs.Dispose()
    $of = New-Brush $C_Orange; $os = New-RoundPen $C_OrangeDark 1.4 $s
    Fill-Circle $g $of 16 16 4.5 $s; Draw-Circle $g $os 16 16 4.5 $s
    $of.Dispose(); $os.Dispose()
}

Save-Icon "ICO_BOLT" {
    param($g, $s, $sw)
    $ob = New-Brush $C_OrangeSoft; $op = New-RoundPen $C_OrangeDark 1.9 $s
    $pts = New-Pts @(@(18,3),@(7,17.5),@(15,17.5),@(13.5,29),@(25,13.5),@(17,13.5)) $s
    $g.FillPolygon($ob, $pts); $g.DrawPolygon($op, $pts)
    $ob.Dispose(); $op.Dispose()
    $in = New-Brush $C_Orange
    $g.FillPolygon($in, (New-Pts @(@(17.2,6.5),@(10,16),@(16.2,16),@(15.2,24.5),@(22,15),@(16,15)) $s))
    $in.Dispose()
}

Save-Icon "ICO_ALIGNMENT" {
    param($g, $s, $sw)
    $pb = New-RoundPen $C_BlueStroke 2.6 $s
    $pts = New-Pts @(@(4,25),@(11,8),@(21,23),@(28,6)) $s
    $g.DrawBeziers($pb, $pts)
    $pb.Dispose()
    $of = New-Brush $C_Orange; $w = New-RoundPen $C_White 1.0 $s
    foreach ($pt in @(@(4,25),@(16,15.5),@(28,6))) {
        Fill-Circle $g $of $pt[0] $pt[1] 3.2 $s; Draw-Circle $g $w $pt[0] $pt[1] 3.2 $s
    }
    $of.Dispose(); $w.Dispose()
}

Save-Icon "ICO_PROFILE" {
    param($g, $s, $sw)
    Draw-Card $g 3 4 26 24 $s $sw $false
    $pEg = New-RoundPen $C_BlueLight 1.9 $s
    $g.DrawLines($pEg, (New-Pts @(@(5,20),@(11,15),@(16,18),@(22,11),@(27,13)) $s))
    $pEg.Dispose()
    $pFg = New-RoundPen $C_Orange 2.3 $s
    $g.DrawLines($pFg, (New-Pts @(@(5,23),@(15,17),@(27,9)) $s))
    $pFg.Dispose()
}

Save-Icon "ICO_CORRIDOR" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    $pts = New-Pts @(@(4,26),@(11,7),@(21,7),@(28,26)) $s
    $g.FillPolygon($bf, $pts); $g.DrawPolygon($bp, $pts)
    $bf.Dispose(); $bp.Dispose()
    $op = New-RoundPen $C_Orange 2.4 $s
    $g.DrawLine($op, (New-Pt 16 7 $s), (New-Pt 16 26 $s))
    $op.Dispose()
    $mp = New-RoundPen $C_BlueMid 1.5 $s
    $g.DrawLine($mp, (New-Pt 8.5 14 $s), (New-Pt 23.5 14 $s))
    $g.DrawLine($mp, (New-Pt 6.5 20 $s), (New-Pt 25.5 20 $s))
    $mp.Dispose()
}

Save-Icon "ICO_SURFACE" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    $pts = New-Pts @(@(4,22),@(10,9),@(21,7),@(28,18),@(18,26),@(8,25)) $s
    $g.FillPolygon($bf, $pts); $g.DrawPolygon($bp, $pts)
    $g.DrawLine($bp, (New-Pt 10 9 $s), (New-Pt 18 26 $s))
    $g.DrawLine($bp, (New-Pt 10 9 $s), (New-Pt 28 18 $s))
    $g.DrawLine($bp, (New-Pt 4 22 $s), (New-Pt 21 7 $s))
    $bf.Dispose(); $bp.Dispose()
    $of = New-Brush $C_Orange
    foreach ($pt in @(@(10,9),@(21,7),@(18,26))) { Fill-Circle $g $of $pt[0] $pt[1] 2.5 $s }
    $of.Dispose()
}

Save-Icon "ICO_SECTION" {
    param($g, $s, $sw)
    Draw-Card $g 3 5 26 22 $s $sw $false
    $pEg = New-RoundPen $C_BlueLight 1.9 $s
    $g.DrawLines($pEg, (New-Pts @(@(5,16),@(11,13),@(16,17),@(21,14),@(27,16)) $s))
    $pEg.Dispose()
    $pFg = New-RoundPen $C_Orange 2.2 $s
    $g.DrawLines($pFg, (New-Pts @(@(5,19),@(10,19),@(12,23),@(20,23),@(22,19),@(27,19)) $s))
    $pFg.Dispose()
}

Save-Icon "ICO_PIPE" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-RoundRect $g $bf 3 12 26 8 2.0 $s
    Draw-RoundRect $g $bp 3 12 26 8 2.0 $s
    $bf.Dispose(); $bp.Dispose()
    $ob = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.5 $s
    Fill-RoundRect $g $ob 12.5 5 7 22 1.8 $s
    Draw-RoundRect $g $op 12.5 5 7 22 1.8 $s
    $ob.Dispose(); $op.Dispose()
}

Save-Icon "ICO_POINTS" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueMid; $of = New-Brush $C_Orange
    $pts = @(@(7,9,$true),@(16,6,$false),@(25,11,$false),@(11,17,$false),@(20,18,$true),@(7,25,$false),@(17,26,$false),@(25,24,$true))
    foreach ($pt in $pts) {
        $b = if ($pt[2]) { $of } else { $bf }
        Fill-Circle $g $b $pt[0] $pt[1] 2.8 $s
    }
    $bf.Dispose(); $of.Dispose()
}

Save-Icon "ICO_GRADING" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-RoundRect $g $bf 5 6 22 7 1.5 $s; Draw-RoundRect $g $bp 5 6 22 7 1.5 $s
    $p = New-Pts @(@(5,13),@(27,13),@(29,26),@(3,26)) $s
    $g.FillPolygon($bf, $p); $g.DrawPolygon($bp, $p)
    $bf.Dispose(); $bp.Dispose()
    $op = New-RoundPen $C_Orange 1.9 $s
    foreach ($x in @(8,13,19,24)) { $g.DrawLine($op, (New-Pt $x 15 $s), (New-Pt $x 23 $s)) }
    $op.Dispose()
}

Save-Icon "ICO_BLOCKS" {
    param($g, $s, $sw)
    $f1 = New-Brush $C_BlueFill; $f2 = New-Brush $C_BlueFillAlt; $f3 = New-Brush $C_OrangeSoft
    $bp = New-RoundPen $C_BlueStroke $sw $s
    $top = New-Pts @(@(16,4),@(27,10),@(16,16),@(5,10)) $s
    $left = New-Pts @(@(5,10),@(16,16),@(16,28),@(5,22)) $s
    $right = New-Pts @(@(27,10),@(27,22),@(16,28),@(16,16)) $s
    $g.FillPolygon($f3, $top); $g.FillPolygon($f1, $left); $g.FillPolygon($f2, $right)
    $g.DrawPolygon($bp, $top); $g.DrawPolygon($bp, $left); $g.DrawPolygon($bp, $right)
    $f1.Dispose(); $f2.Dispose(); $f3.Dispose(); $bp.Dispose()
}

Save-Icon "ICO_LAYERS" {
    param($g, $s, $sw)
    $f1 = New-Brush $C_BlueFillAlt; $f2 = New-Brush $C_BlueFill; $fo = New-Brush $C_OrangeSoft
    $bp = New-RoundPen $C_BlueStroke 1.7 $s; $op = New-RoundPen $C_OrangeDark 1.7 $s
    $p3 = New-Pts @(@(16,17),@(28,22),@(16,27),@(4,22)) $s
    $p2 = New-Pts @(@(16,11),@(28,16),@(16,21),@(4,16)) $s
    $p1 = New-Pts @(@(16,5),@(28,10),@(16,15),@(4,10)) $s
    $g.FillPolygon($f1, $p3); $g.DrawPolygon($bp, $p3)
    $g.FillPolygon($f2, $p2); $g.DrawPolygon($bp, $p2)
    $g.FillPolygon($fo, $p1); $g.DrawPolygon($op, $p1)
    $f1.Dispose(); $f2.Dispose(); $fo.Dispose(); $bp.Dispose(); $op.Dispose()
}

Save-Icon "ICO_TABLE" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 5 25 22 $s $sw $false
    $ob = New-Brush $C_Orange
    Fill-RoundRect $g $ob 4.5 6 23 5.5 1.2 $s
    $ob.Dispose()
    $bp = New-RoundPen $C_BlueStroke 1.6 $s
    $g.DrawLine($bp, (New-Pt 3.5 12 $s), (New-Pt 28.5 12 $s))
    $g.DrawLine($bp, (New-Pt 3.5 19 $s), (New-Pt 28.5 19 $s))
    $g.DrawLine($bp, (New-Pt 12 12 $s), (New-Pt 12 27 $s))
    $g.DrawLine($bp, (New-Pt 20.5 12 $s), (New-Pt 20.5 27 $s))
    $bp.Dispose()
}

Save-Icon "ICO_EXPORT" {
    param($g, $s, $sw)
    Draw-Card $g 4 6 19 20 $s $sw $false
    $po = New-RoundPen $C_Orange 2.8 $s
    $g.DrawLine($po, (New-Pt 13 16 $s), (New-Pt 28 16 $s))
    $g.DrawLine($po, (New-Pt 22 10.5 $s), (New-Pt 28 16 $s))
    $g.DrawLine($po, (New-Pt 22 21.5 $s), (New-Pt 28 16 $s))
    $po.Dispose()
}

Save-Icon "ICO_IMPORT" {
    param($g, $s, $sw)
    Draw-Card $g 9 6 19 20 $s $sw $false
    $po = New-RoundPen $C_Orange 2.8 $s
    $g.DrawLine($po, (New-Pt 4 16 $s), (New-Pt 19 16 $s))
    $g.DrawLine($po, (New-Pt 13 10.5 $s), (New-Pt 19 16 $s))
    $g.DrawLine($po, (New-Pt 13 21.5 $s), (New-Pt 19 16 $s))
    $po.Dispose()
}

Save-Icon "ICO_AUDIT" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-Circle $g $bf 13.5 13.5 8.5 $s; Draw-Circle $g $bp 13.5 13.5 8.5 $s
    $g.DrawLine($bp, (New-Pt 19.8 19.8 $s), (New-Pt 27.5 27.5 $s))
    $bf.Dispose(); $bp.Dispose()
    $po = New-RoundPen $C_Orange 2.3 $s
    $g.DrawLine($po, (New-Pt 9.5 13.8 $s), (New-Pt 12.5 16.8 $s))
    $g.DrawLine($po, (New-Pt 12.5 16.8 $s), (New-Pt 18 10.2 $s))
    $po.Dispose()
}

Save-Icon "ICO_CLEAN" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-RoundRect $g $bf 7 10 18 17 2.0 $s; Draw-RoundRect $g $bp 7 10 18 17 2.0 $s
    $g.DrawLine($bp, (New-Pt 4 10 $s), (New-Pt 28 10 $s))
    $g.DrawLine($bp, (New-Pt 12 6 $s), (New-Pt 20 6 $s))
    $bf.Dispose(); $bp.Dispose()
    $po = New-RoundPen $C_Orange 2.0 $s
    $g.DrawLine($po, (New-Pt 12.5 14.5 $s), (New-Pt 12.5 22.5 $s))
    $g.DrawLine($po, (New-Pt 19.5 14.5 $s), (New-Pt 19.5 22.5 $s))
    $po.Dispose()
}

Save-Icon "ICO_GIS" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-Circle $g $bf 16 16 12 $s; Draw-Circle $g $bp 16 16 12 $s
    $g.DrawEllipse($bp, [float](10*$s), [float](4*$s), [float](12*$s), [float](24*$s))
    $g.DrawLine($bp, (New-Pt 4 16 $s), (New-Pt 28 16 $s))
    $bf.Dispose(); $bp.Dispose()
    Draw-BadgeDot $g 23 9 4.5 $s $C_Orange
}

Save-Icon "ICO_LAYOUT" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 5 25 22 $s $sw $false
    $bp = New-RoundPen $C_BlueStroke 1.7 $s
    $g.DrawLine($bp, (New-Pt 3.5 21 $s), (New-Pt 28.5 21 $s))
    $g.DrawLine($bp, (New-Pt 20 21 $s), (New-Pt 20 27 $s))
    $bp.Dispose()
    $ob = New-Brush $C_OrangeSoft; $op = New-RoundPen $C_Orange 1.6 $s
    Fill-RoundRect $g $ob 6.5 8 19 10 1.2 $s; Draw-RoundRect $g $op 6.5 8 19 10 1.2 $s
    $ob.Dispose(); $op.Dispose()
}

Save-Icon "ICO_BATCH" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 4 19 16 $s $sw $true
    Draw-Card $g 7 8 19 16 $s $sw $true
    Draw-Card $g 10.5 12 18 16 $s $sw $false
    $ob = New-Brush $C_Orange
    $g.FillPolygon($ob, (New-Pts @(@(16.5,16),@(24,20),@(16.5,24)) $s))
    $ob.Dispose()
}

Save-Icon "ICO_LISP" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 5 25 22 $s $sw $false
    $bp = New-RoundPen $C_BlueStroke 2.6 $s
    $g.DrawArc($bp, [float](8*$s), [float](9.5*$s), [float](8*$s), [float](13*$s), 110, 140)
    $g.DrawArc($bp, [float](16*$s), [float](9.5*$s), [float](8*$s), [float](13*$s), 290, 140)
    $bp.Dispose()
    $of = New-Brush $C_Orange
    Fill-Circle $g $of 16 16 2.5 $s
    $of.Dispose()
}

Save-Icon "ICO_SCRIPT" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 5 25 22 $s $sw $false
    $bp = New-RoundPen $C_BlueStroke 2.5 $s
    $g.DrawLine($bp, (New-Pt 8.5 11.5 $s), (New-Pt 14 16 $s))
    $g.DrawLine($bp, (New-Pt 8.5 20.5 $s), (New-Pt 14 16 $s))
    $bp.Dispose()
    $po = New-RoundPen $C_Orange 2.6 $s
    $g.DrawLine($po, (New-Pt 16.5 20.5 $s), (New-Pt 23.5 20.5 $s))
    $po.Dispose()
}

Save-Icon "ICO_DLL" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 5 25 22 $s $sw $false
    $bp = New-RoundPen $C_BlueStroke 2.2 $s
    # Left brace {
    $g.DrawLines($bp, (New-Pts @(@(12.2,10),@(9.8,10.5),@(9.8,14.5),@(7.8,16),@(9.8,17.5),@(9.8,21.5),@(12.2,22)) $s))
    # Right brace }
    $g.DrawLines($bp, (New-Pts @(@(19.8,10),@(22.2,10.5),@(22.2,14.5),@(24.2,16),@(22.2,17.5),@(22.2,21.5),@(19.8,22)) $s))
    $bp.Dispose()
    $of = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.2 $s
    Fill-Circle $g $of 16 16 3.0 $s; Draw-Circle $g $op 16 16 3.0 $s
    $of.Dispose(); $op.Dispose()
}

Save-Icon "ICO_STAR" {
    param($g, $s, $sw)
    $pairs = @()
    for ($i = 0; $i -lt 10; $i++) {
        $ang = ($i * 36.0 - 90.0) * [Math]::PI / 180.0
        $r = if ($i % 2 -eq 0) { 12.8 } else { 5.4 }
        $px = 16.0 + ($r * [Math]::Cos($ang))
        $py = 16.0 + ($r * [Math]::Sin($ang))
        $pairs += ,@($px, $py)
    }
    $ob = New-Brush $C_OrangeSoft; $op = New-RoundPen $C_OrangeDark 1.8 $s
    $pts = New-Pts $pairs $s
    $g.FillPolygon($ob, $pts); $g.DrawPolygon($op, $pts)
    $ob.Dispose(); $op.Dispose()
    $cf = New-Brush $C_Orange
    Fill-Circle $g $cf 16 16 3.0 $s
    $cf.Dispose()
}

# ===========================================================================
# Built-in Revit Script Icon Gallery (8)
# ===========================================================================
Save-Icon "ICO_WALL" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-RoundRect $g $bf 4 7 24 18 1.5 $s
    Draw-RoundRect $g $bp 4 7 24 18 1.5 $s
    $g.DrawLine($bp, (New-Pt 4 13 $s), (New-Pt 28 13 $s))
    $g.DrawLine($bp, (New-Pt 4 19 $s), (New-Pt 28 19 $s))
    $g.DrawLine($bp, (New-Pt 12 7 $s), (New-Pt 12 13 $s))
    $g.DrawLine($bp, (New-Pt 20 13 $s), (New-Pt 20 19 $s))
    $g.DrawLine($bp, (New-Pt 12 19 $s), (New-Pt 12 25 $s))
    $bf.Dispose(); $bp.Dispose()
    $ob = New-Brush $C_Orange
    Fill-RoundRect $g $ob 20.5 7.5 7 5 0.8 $s
    $ob.Dispose()
}

Save-Icon "ICO_VIEW" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    $pts = New-Pts @(@(3,16),@(9,9),@(16,7),@(23,9),@(29,16),@(23,23),@(16,25),@(9,23)) $s
    $g.FillClosedCurve($bf, $pts)
    $g.DrawClosedCurve($bp, $pts)
    $bf.Dispose(); $bp.Dispose()
    $of = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.3 $s
    Fill-Circle $g $of 16 16 4.4 $s; Draw-Circle $g $op 16 16 4.4 $s
    $of.Dispose(); $op.Dispose()
    $w = New-Brush $C_White
    Fill-Circle $g $w 17.4 14.6 1.5 $s
    $w.Dispose()
}

Save-Icon "ICO_SHEET" {
    param($g, $s, $sw)
    Draw-Card $g 3.5 5 25 22 $s $sw $false
    $bp = New-RoundPen $C_BlueStroke 1.6 $s
    $g.DrawLine($bp, (New-Pt 22 5 $s), (New-Pt 22 27 $s))
    $g.DrawLine($bp, (New-Pt 22 19 $s), (New-Pt 28.5 19 $s))
    $g.DrawLine($bp, (New-Pt 7 10 $s), (New-Pt 18.5 10 $s))
    $g.DrawLine($bp, (New-Pt 7 14.5 $s), (New-Pt 18.5 14.5 $s))
    $bp.Dispose()
    $ob = New-Brush $C_Orange
    Fill-RoundRect $g $ob 23.2 20.5 4.2 5 0.8 $s
    $ob.Dispose()
}

Save-Icon "ICO_FAMILY" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    $of = New-Brush $C_OrangeSoft; $op = New-RoundPen $C_OrangeDark 1.7 $s
    Fill-RoundRect $g $bf 4 4 11 11 2.0 $s; Draw-RoundRect $g $bp 4 4 11 11 2.0 $s
    Fill-RoundRect $g $bf 4 17 11 11 2.0 $s; Draw-RoundRect $g $bp 4 17 11 11 2.0 $s
    Fill-RoundRect $g $bf 17 17 11 11 2.0 $s; Draw-RoundRect $g $bp 17 17 11 11 2.0 $s
    Fill-RoundRect $g $of 17 4 11 11 2.0 $s; Draw-RoundRect $g $op 17 4 11 11 2.0 $s
    $bf.Dispose(); $bp.Dispose(); $of.Dispose(); $op.Dispose()
}

Save-Icon "ICO_PARAM" {
    param($g, $s, $sw)
    $bp = New-RoundPen $C_BlueStroke 2.2 $s
    $g.DrawLine($bp, (New-Pt 5 9 $s), (New-Pt 27 9 $s))
    $g.DrawLine($bp, (New-Pt 5 16 $s), (New-Pt 27 16 $s))
    $g.DrawLine($bp, (New-Pt 5 23 $s), (New-Pt 27 23 $s))
    $bp.Dispose()
    $bf = New-Brush $C_BlueFill; $bs = New-RoundPen $C_BlueStroke 1.8 $s
    $of = New-Brush $C_Orange; $os = New-RoundPen $C_OrangeDark 1.4 $s
    Fill-Circle $g $of 11 9 3.4 $s; Draw-Circle $g $os 11 9 3.4 $s
    Fill-Circle $g $bf 21 16 3.4 $s; Draw-Circle $g $bs 21 16 3.4 $s
    Fill-Circle $g $of 14 23 3.4 $s; Draw-Circle $g $os 14 23 3.4 $s
    $bf.Dispose(); $bs.Dispose(); $of.Dispose(); $os.Dispose()
}

Save-Icon "ICO_MEP" {
    param($g, $s, $sw)
    $bp = New-RoundPen $C_BlueStroke 4.2 $s
    $g.DrawLines($bp, (New-Pts @(@(5,22),@(13,22),@(13,10),@(26,10)) $s))
    $bp.Dispose()
    $bf = New-RoundPen $C_BlueFill 1.4 $s
    $g.DrawLines($bf, (New-Pts @(@(5,22),@(13,22),@(13,10),@(26,10)) $s))
    $bf.Dispose()
    $of = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.3 $s
    Fill-Circle $g $of 24 22 4.2 $s; Draw-Circle $g $op 24 22 4.2 $s
    $of.Dispose(); $op.Dispose()
}

Save-Icon "ICO_STRUCT" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    $pts = New-Pts @(@(6,5),@(26,5),@(26,10),@(19,10),@(19,22),@(26,22),@(26,27),@(6,27),@(6,22),@(13,22),@(13,10),@(6,10)) $s
    $g.FillPolygon($bf, $pts); $g.DrawPolygon($bp, $pts)
    $bf.Dispose(); $bp.Dispose()
    $ob = New-Brush $C_Orange
    Fill-RoundRect $g $ob 13.8 11 4.4 10 0.8 $s
    $ob.Dispose()
}

Save-Icon "ICO_ROOM" {
    param($g, $s, $sw)
    $bf = New-Brush $C_BlueFill; $bp = New-RoundPen $C_BlueStroke $sw $s
    Fill-RoundRect $g $bf 4 5 24 22 1.8 $s
    Draw-RoundRect $g $bp 4 5 24 22 1.8 $s
    $g.DrawLine($bp, (New-Pt 16 5 $s), (New-Pt 16 14 $s))
    $g.DrawLine($bp, (New-Pt 4 16 $s), (New-Pt 11 16 $s))
    $bf.Dispose(); $bp.Dispose()
    $ob = New-Brush $C_Orange; $op = New-RoundPen $C_OrangeDark 1.3 $s
    Fill-RoundRect $g $ob 18 17 8 7 1.2 $s
    Draw-RoundRect $g $op 18 17 8 7 1.2 $s
    $ob.Dispose(); $op.Dispose()
}

$count = (Get-ChildItem $outDir -Filter "*.png").Count
Write-Output "Generated $count PNG icon files in $outDir"
