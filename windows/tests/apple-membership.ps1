param([string]$exe=(Join-Path $PSScriptRoot '../../dist/build-windows/English/Self Coverflow.exe'))
$ErrorActionPreference='Stop'
# Pure synthetic rows. Never open Music, read the user's library or issue requests.
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $exe).Path))
$albumType=$assembly.GetType('Album',$true)
$catalog=$assembly.GetType('MusicCatalog',$true)
$static=[Reflection.BindingFlags]'NonPublic,Static'
$resolve=$catalog.GetMethod('TryResolveAppleMembership',$static)
$credit=$catalog.GetMethod('AppleAlbumCredit',$static)
$storeField=$albumType.GetField('storeAlbum',[Reflection.BindingFlags]'NonPublic,Instance')
$rows=[Activator]::CreateInstance([Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($albumType))

function New-SampleDisc([string]$key,[uint64]$store,[string]$title='Record',[string]$artist='Example'){
    $row=[Activator]::CreateInstance($albumType)
    $row.id=$key
    $row.title=$title
    $row.artist=$artist
    $storeField.SetValue($row,$store)
    return $row
}
function Assert-Membership($disc,[bool]$safe,[string]$id,[string]$label){
    $params=[object[]]::new(3)
    $params[0]=$rows
    $params[1]=$disc
    $actual=$resolve.Invoke($null,$params)
    if($actual -ne $safe -or [string]$params[2].id -cne $id){throw "Wrong membership for $label"}
}

$disc=New-SampleDisc 'am-101' 101
$first=New-SampleDisc 'A' 101
Assert-Membership $disc $true '' 'catalog only'
$rows.Add($first)
Assert-Membership $disc $true 'A' 'in library without star'
$first.favorite=$true
Assert-Membership $disc $true 'A' 'in library with star'
$first.favorite=$false
Assert-Membership $disc $true 'A' 'star removed without removing album'
$rows.Clear()
Assert-Membership $first $true '' 'confirmed removal'
$rows.Add((New-SampleDisc 'B' 101 'Localized record'))
Assert-Membership $disc $true 'B' 'localized edition with stable store ID'
$rows.Add((New-SampleDisc 'C' 303 'Localized record'))
Assert-Membership $disc $false '' 'ambiguous localized header'
$rows.Clear()
$rows.Add((New-SampleDisc 'B' 0 'RE CORD' 'example'))
Assert-Membership $disc $true 'B' 'unique match before store ID is populated'
$rows.Add($first)
Assert-Membership $first $false '' 'indistinguishable local headers'
$rows.Clear()
$rows.Add((New-SampleDisc 'B' 202))
Assert-Membership $disc $false '' 'different store ID with identical credit'
$rows.Clear()
$rows.Add((New-SampleDisc 'B' 202 'Record' 'Guest'))
Assert-Membership $disc $true '' 'unrelated artist'
$rows.Add($first)
Assert-Membership $disc $true 'A' 'same album title by another artist'
$rows.Add((New-SampleDisc 'C' 101 'Different title'))
Assert-Membership $disc $false '' 'split album'
Assert-Membership $first $false '' 'split album via local ID'
$rows.Clear()
Assert-Membership (New-SampleDisc 'am-client-label' 0) $false '' 'unverified client label'
Assert-Membership (New-SampleDisc 'am-404' 404 'Record' '') $false '' 'unattributed album'
$row=[Collections.Generic.Dictionary[string,object]]::new()
$row['artistName']='Guest'
$row['collectionArtistName']='Example'
if($credit.Invoke($null,@($row)) -ne 'Example'){throw 'Track artist replaced album credit'}
$row['collectionArtistName']='  '
if($credit.Invoke($null,@($row)) -ne 'Guest'){throw 'Missing fallback credit'}
Write-Output 'PASS Apple membership, confirmed removal, edition conflicts and song-only album credits'
