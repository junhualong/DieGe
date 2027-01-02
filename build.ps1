param([switch]$Test,[switch]$Stage)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
  $fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
  $compiler=Join-Path $fw 'csc.exe'
  $dest=if ($Test){'tests\DieGe.Tests.exe'}elseif($Stage){'tests\DieGe.Next.exe'}else{'叠格.exe'}
  if (!(Test-Path -LiteralPath 'src\app.ico')) {
    Add-Type -AssemblyName System.Drawing
    $stream=[IO.File]::Create((Join-Path $PSScriptRoot 'src\app.ico'))
    $binary=[IO.BinaryWriter]::new($stream)
    try {
      $sizes=@(16,20,24,32,40,48,64,128,256)
      $binary.Write([uint16]0);$binary.Write([uint16]1);$binary.Write([uint16]$sizes.Length)
      $offset=6+16*$sizes.Length
      $images=@()
      foreach($size in $sizes){
        $im=[Drawing.Bitmap]::new($size,$size)
        $g=[Drawing.Graphics]::FromImage($im)
        $g.SmoothingMode='AntiAlias';$g.ScaleTransform($size/32,$size/32)
        foreach($layer in @(@(12,'#175D49'),@(6,'#49B789'),@(0,'#A5F4D3'))){
          $y=$layer[0]
          $points=[Drawing.PointF[]]@([Drawing.PointF]::new(1,8+$y),[Drawing.PointF]::new(16,1+$y),[Drawing.PointF]::new(31,8+$y),[Drawing.PointF]::new(31,11+$y),[Drawing.PointF]::new(16,18+$y),[Drawing.PointF]::new(1,11+$y))
          $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($layer[1]))
          $g.FillPolygon($brush,$points);$brush.Dispose()
        }
        $mem=[IO.MemoryStream]::new();$im.Save($mem,[Drawing.Imaging.ImageFormat]::Png)
        $g.Dispose();$im.Dispose()
        $bytes=$mem.ToArray();$mem.Dispose();$images+=,$bytes
        $binary.Write([byte]($size%256));$binary.Write([byte]($size%256));$binary.Write([uint16]0)
        $binary.Write([uint16]1);$binary.Write([uint16]32);$binary.Write([uint32]$bytes.Length);$binary.Write([uint32]$offset)
        $offset+=$bytes.Length
      }
      foreach($bytes in $images){$binary.Write([byte[]]$bytes)}
    }finally{$binary.Dispose()}
  }
  $flags=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/utf8output',"/out:$dest",'/win32manifest:src\DieGe.exe.manifest','/win32icon:src\app.ico')
  foreach($name in 'WindowsBase','PresentationCore','PresentationFramework'){
    $flags+="/reference:$fw\WPF\$name.dll"
  }
  foreach($name in 'System','System.Core','System.Drawing','System.Xml','System.Xaml','System.Windows.Forms','Microsoft.CSharp'){
    $flags+="/reference:$fw\$name.dll"
  }
  if ($Test){
    $flags+='/target:exe','/define:TEST','tests\Diagnostics.cs','tests\GridChecks.cs','tests\SessionChecks.cs','tests\UpgradeChecks.cs','tests\TransitionChecks.cs','tests\SampleUi.cs','tests\ShortcutChecks.cs','tests\SyncChecks.cs','tests\TrayChecks.cs','tests\InputChecks.cs','tests\DailyChecks.cs'
  }else{$flags+='/target:winexe'}
  & $compiler @flags 'src\*.cs'
  if($LASTEXITCODE -ne 0){throw "C# compilation failed ($LASTEXITCODE)"}
  if($Test){
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /utf8output /target:winexe /out:tests\LaunchProbe.exe 'tests\LaunchProbe.cs'
    if($LASTEXITCODE -ne 0){throw "Launch probe compilation failed ($LASTEXITCODE)"}
  }else{
    $recovery=if($Stage){'tests\叠格恢复.exe'}else{'叠格恢复.exe'}
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /utf8output /target:winexe /win32icon:src\app.ico "/out:$recovery" 'src\Recovery\Wait.cs'
    if($LASTEXITCODE -ne 0){throw "Recovery compilation failed ($LASTEXITCODE)"}
  }
  Get-Item -LiteralPath $dest | Select-Object Name,Length,LastWriteTime
}finally{Pop-Location}
