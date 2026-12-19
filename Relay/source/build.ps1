$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not [Environment]::Is64BitOperatingSystem) { throw 'Relay requires 64-bit Windows' }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
Add-Type -AssemblyName System.Drawing
function Write-RelayIcon {
    $iconFile = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'Relay.ico')))
    $sizes = @(16,24,32,48,64,128,256)
    $images = [System.Collections.Generic.List[byte[]]]::new()
    try {
        $iconFile.Write([uint16]0)
        $iconFile.Write([uint16]1)
        $iconFile.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        foreach ($size in $sizes) {
            $bitmap = [Drawing.Bitmap]::new($size,$size)
            $g = [Drawing.Graphics]::FromImage($bitmap)
            $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $g.ScaleTransform([single]($size/64),[single]($size/64))
            $rect = [Drawing.Drawing2D.GraphicsPath]::new()
            $rect.AddArc(1,1,34,34,180,90)
            $rect.AddArc(29,1,34,34,270,90)
            $rect.AddArc(29,29,34,34,0,90)
            $rect.AddArc(1,29,34,34,90,90)
            $rect.CloseFigure()
            $bg = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(16,60,60))
            $g.FillPath($bg,$rect)
            foreach ($x in @(16,34)) {
                $color = if ($x -eq 16) { [Drawing.Color]::FromArgb(120,235,192) } else { [Drawing.Color]::White }
                $stroke = [Drawing.Pen]::new($color,7)
                $stroke.StartCap = $stroke.EndCap = [Drawing.Drawing2D.LineCap]::Round
                $stroke.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
                $g.DrawLines($stroke,[Drawing.Point[]]@([Drawing.Point]::new($x,17),[Drawing.Point]::new(($x+14),32),[Drawing.Point]::new($x,47)))
                $stroke.Dispose()
            }
            $buffer = [IO.MemoryStream]::new()
            $bitmap.Save($buffer,[Drawing.Imaging.ImageFormat]::Png)
            $images.Add($buffer.ToArray())
            $iconFile.Write([byte]($size % 256))
            $iconFile.Write([byte]($size % 256))
            $iconFile.Write([uint16]0)
            $iconFile.Write([uint16]1)
            $iconFile.Write([uint16]32)
            $iconFile.Write([int]$buffer.Length)
            $iconFile.Write([int]$offset)
            $offset += $buffer.Length
            $buffer.Dispose()
            $g.Dispose()
            $bitmap.Dispose()
            $bg.Dispose()
            $rect.Dispose()
        }
        foreach ($imageBytes in $images) { $iconFile.Write($imageBytes) }
    } finally { $iconFile.Dispose() }
}
Write-RelayIcon
$refs = @('System.Core','System.Web.Extensions','System.Drawing','System.Windows.Forms','System.Xaml','System.Xml','System')
$wpf = @('PresentationCore','PresentationFramework','WindowsBase')
$opts = @('/nologo','/optimize+','/platform:x64','/codepage:65001','/win32icon:Relay.ico','/resource:Panel.xaml,Panel.xaml','/resource:Desk.xaml,Desk.xaml','/win32manifest:Relay.manifest')
foreach ($r in $refs) { $opts += "/reference:$framework\$r.dll" }
foreach ($r in $wpf) { $opts += "/reference:$framework\WPF\$r.dll" }
& $compiler @opts /define:BRIDGE /target:exe /out:..\RelayBridge.exe Bridge.cs Rules.cs
if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed' }
& $compiler @opts /target:winexe /out:..\Relay.exe *.cs
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
& $compiler @opts /define:TEST /target:exe /out:RelayTests.exe *.cs
if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
& .\RelayTests.exe --self-test
if ($LASTEXITCODE -ne 0) { throw 'Self-test failed' }
& .\RelayTests.exe --check-panel
if ($LASTEXITCODE -ne 0) { throw 'Panel checks failed' }
& .\RelayTests.exe --preview ..\Monitor.png
if ($LASTEXITCODE -ne 0) { throw 'Monitor render failed' }
& .\RelayTests.exe --stats ..\Insights.png
if ($LASTEXITCODE -ne 0) { throw 'Insights render failed' }
$list = '{"jsonrpc":"2.0","id":1,"method":"tools/list"}' | & ..\RelayBridge.exe | ConvertFrom-Json
if ($list.result.tools.Count -ne 3) { throw 'Plugin handshake failed' }
Write-Output "PASS: packaged MCP tool discovery"
$exe = (Get-Item -LiteralPath ..\Relay.exe).FullName
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$exe.sha256", "$hash  Relay.exe", [Text.Encoding]::ASCII)
Write-Output "Relay 2.3  /  SHA256 $hash"
