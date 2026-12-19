[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'out'))
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$included=@('叠格.exe','叠格恢复.exe','使用说明.txt','LICENSE','NOTICE')
function Get-ArchiveName([string]$leaf) {
    if($leaf -in 'LICENSE','NOTICE') { return "$leaf.txt" }
    return $leaf
}
& (Join-Path $root 'build.ps1') | Out-Host
$versions=@($included[0..1] | ForEach-Object {
    $f=Get-Item -LiteralPath (Join-Path $root $_)
    if (!$f.Length) {throw "Empty program $_"}
    $f.VersionInfo.FileVersion
} | Select-Object -Unique)
if ($versions.Count -ne 1) {throw 'Mismatched file versions'}
$version=([Version]$versions[0]).ToString(3)
$manual=[IO.File]::ReadAllText((Join-Path $root $included[2]))
if (!$manual.StartsWith("叠格 $version ")) {throw 'Update the version in 使用说明.txt'}
$dest=[IO.Directory]::CreateDirectory($OutputDirectory).FullName
$filename="DieGe-v$version-windows-x64.zip"
$target=Join-Path $dest $filename
$temp=Join-Path $dest ($filename+'.'+[Guid]::NewGuid().ToString('N')+'.tmp')
$utf8=[Text.UTF8Encoding]::new($false)
try {
    $archive=[IO.Compression.ZipFile]::Open($temp,[IO.Compression.ZipArchiveMode]::Create,$utf8)
    try {
        foreach($leaf in $included) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $root $leaf),
                (Get-ArchiveName $leaf),[IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally { $archive.Dispose() }
    $archive=[IO.Compression.ZipFile]::OpenRead($temp)
    try {
        if($archive.Entries.Count -ne $included.Count) {throw 'Unexpected zip contents'}
        foreach($leaf in $included) {
            $entry=$archive.GetEntry((Get-ArchiveName $leaf))
            if(!$entry) {throw "Missing $leaf"}
            $stream=$entry.Open()
            try { $actual=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($actual -ne (Get-FileHash -LiteralPath (Join-Path $root $leaf) -Algorithm SHA256).Hash) {
                throw "Checksum mismatch for $leaf"
            }
        }
    } finally { $archive.Dispose() }
    if([IO.File]::Exists($target)) { [IO.File]::Replace($temp,$target,$null) }
    else { [IO.File]::Move($temp,$target) }
    $sum=(Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $dest 'SHA256SUMS.txt'),"$sum  $filename"+[Environment]::NewLine,$utf8)
    Get-Item -LiteralPath $target,(Join-Path $dest 'SHA256SUMS.txt')
} finally {
    if([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
}
