[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$content = Join-Path $dist 'SnowBrush'
$metadata = Join-Path $root 'Properties\PublishConfiguration.xml'
[xml]$config = Get-Content -LiteralPath $metadata -Encoding utf8 -Raw
$version = $config.Publish.ModVersion.Value
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version' }
$runtime = @('SnowBrush.dll','SnowBrush_win_x86_64.dll','SnowBrush_linux_x86_64.so','SnowBrush_mac_x86_64.bundle','Icons/SnowBrush.svg')
$extras = @('Properties/PublishConfiguration.xml','Properties/Thumbnail.jpg','docs/Upload.md')
$files = @(Get-ChildItem -LiteralPath $content -Recurse -File)
if ($files.Count -ne $runtime.Count) { throw 'Unexpected runtime content. Check dist/SnowBrush.' }
foreach ($path in $runtime) {
    $file = Get-Item -LiteralPath (Join-Path $content $path)
    if ($file.Length -eq 0) { throw "Empty runtime file $path" }
}
# Burst on Windows records its temporary build directory in the Mac library's install name.
# Change only LC_ID_DYLIB in our unsigned staging copy, keeping every section offset intact.
function Set-SnowBrushInstallName([string] $file) {
    $bytes = [IO.File]::ReadAllBytes($file)
    if ($bytes.Length -lt 32 -or [BitConverter]::ToUInt32($bytes,0) -ne 4277009103 -or
        [BitConverter]::ToUInt32($bytes,12) -ne 6) { throw 'Expected a 64-bit Mach-O dynamic library' }
    $position = 32
    $end = 32L + [BitConverter]::ToUInt32($bytes,20)
    $count = [BitConverter]::ToUInt32($bytes,16)
    if ($end -gt $bytes.Length) { throw 'Invalid Mach-O command table' }
    $start = 0
    for ($i = 0; $i -lt $count; $i++) {
        $cmd = [BitConverter]::ToUInt32($bytes,$position)
        $size = [BitConverter]::ToUInt32($bytes,($position+4))
        if ($size -lt 8 -or $position+$size -gt $end) { throw 'Invalid Mach-O command' }
        if ($cmd -eq 0x1d) { throw 'Cannot change a signed Mac library' }
        if ($cmd -eq 0x0d) {
            $off = [BitConverter]::ToUInt32($bytes,($position+8))
            if ($start -ne 0 -or $off -lt 24 -or $off -ge $size) { throw 'Unexpected Mac library name field' }
            $start = $position + $off
            $room = $size - $off
        }
        $position += $size
    }
    if ($position -ne $end -or $start -eq 0) { throw 'Missing Mac library install name' }
    $name = [IO.Path]::GetFileName($file)
    $old = [Text.Encoding]::UTF8.GetString($bytes,$start,$room).TrimEnd([char]0)
    $new = "@rpath/$name"
    if ($old -eq $new) { return }
    $value = [Text.Encoding]::UTF8.GetBytes($new)
    if (!$old.EndsWith($name) -or $value.Length -ge $room) { throw 'Unexpected Burst install name' }
    [Array]::Clear($bytes,$start,$room)
    [Array]::Copy($value,0,$bytes,$start,$value.Length)
    [IO.File]::WriteAllBytes($file,$bytes)
}
Set-SnowBrushInstallName (Join-Path $content 'SnowBrush_mac_x86_64.bundle')
foreach ($file in $files) {
    $binary = [IO.File]::ReadAllBytes($file.FullName)
    $text = [Text.Encoding]::ASCII.GetString($binary).Replace([string][char]0,'')
    if ($text -match '(?i)[a-z]:[\\/]+Users[\\/]|/Users/|/home/' -or
        $text.Contains($root) -or $text.Contains($root.Replace('\','/'))) {
        throw "Local path detected in $($file.Name). Build Release before packaging."
    }
}
$assembly = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $content 'SnowBrush.dll'))
if ([version]::Parse($assembly.FileVersion).ToString(3) -ne $version) { throw 'Build and manifest versions differ.' }
if ($config.Publish.Thumbnail.Value -ne 'Properties/Thumbnail.jpg') { throw 'Missing cover reference' }

# Produce plain text for web submissions from the same fields as the SDK configuration.
$listing = Join-Path $dist "SnowBrush-$version-Listing.txt"
$publish = $config.Publish
$listingSections = [ordered]@{
    'Name' = $publish.DisplayName.Value
    'Mod version' = $version
    'Game version' = $publish.GameVersion.Value
    'Category' = $publish.Tag.Value
    'Short description' = $publish.ShortDescription.Value
    'Description' = $publish.LongDescription
    'Changelog' = $publish.ChangeLog
    'AI disclosure' = $publish.Disclosure
}
$sections = foreach ($heading in $listingSections.Keys) {
    $body = [string] $listingSections[$heading]
    if ([string]::IsNullOrWhiteSpace($body)) { throw "Missing field $heading" }
    "[$heading]`r`n" + $body.Trim()
}
$listingText = ($sections -join "`r`n`r`n") + "`r`n"
if (!(Test-Path -LiteralPath $listing) -or [IO.File]::ReadAllText($listing) -cne $listingText) {
    [IO.File]::WriteAllText($listing, $listingText, [Text.Encoding]::UTF8)
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
function New-SnowBrushArchive([string] $kind, [bool] $includeMetadata) {
    $archive = Join-Path $dist "SnowBrush-$version-$kind.zip"
    $sources = [ordered]@{}
    foreach ($name in $runtime) {
        $entryName = if ($includeMetadata) { "SnowBrush/$name" } else { $name }
        $sources[$entryName] = Join-Path $content $name
    }
    if ($includeMetadata) {
        $sources['docs/Listing.txt'] = $listing
        foreach ($name in $extras) { $sources[$name] = Join-Path $root $name }
    }
    $stream = [IO.File]::Open($archive, [IO.FileMode]::Create)
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($name in $sources.Keys) {
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $sources[$name], $name) | Out-Null
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }

    $check = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        if ($check.Entries.Count -ne $sources.Count) { throw 'Unexpected ZIP entry count' }
        foreach ($entry in $check.Entries) {
            $inputStream = $entry.Open()
            try {
                $copied = Get-FileHash -InputStream $inputStream -Algorithm SHA256
                $original = Get-FileHash -LiteralPath $sources[$entry.FullName] -Algorithm SHA256
                if ($copied.Hash -ne $original.Hash) { throw "Invalid entry $($entry.FullName)" }
            } finally { $inputStream.Dispose() }
        }
    } finally { $check.Dispose() }
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
    "$hash  $([IO.Path]::GetFileName($archive))"
}

@(
    New-SnowBrushArchive 'Content' $false
    New-SnowBrushArchive 'UploadKit' $true
) | Tee-Object -FilePath (Join-Path $dist 'SHA256SUMS.txt')
