param([string]$exe=(Join-Path $PSScriptRoot '../../dist/build-windows/English/Self Coverflow.exe'))
$ErrorActionPreference='Stop'
# Synthetic library and metadata only. No account, application or network access.
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $exe).Path))
$album=$assembly.GetType('Album',$true)
$catalog=$assembly.GetType('MusicCatalog',$true)
$lookup=$catalog.GetMethod('LibraryArtwork',[Reflection.BindingFlags]'NonPublic,Static')
$store=$album.GetField('storeAlbum',[Reflection.BindingFlags]'NonPublic,Instance')
$rows=[Activator]::CreateInstance([Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($album))
foreach($id in 0,101,102,102,103,104,105,106,107,108,109,110,111,112,113,114,115,116){
    $item=[Activator]::CreateInstance($album)
    $item.id='private-id'
    $item.title='Private album'
    $item.artist='Private artist'
    $store.SetValue($item,[uint64]$id)
    $rows.Add($item)
}
$matches=$lookup.Invoke($null,@($rows,'0,private-id,101,102,102,900,000103,-1,https://invalid.test/'))
if($matches.Count -ne 2 -or !$matches.ContainsKey('101') -or !$matches.ContainsKey('102')){throw 'Library ID whitelist failed'}
foreach($disc in $matches.Values){
    if($disc.artist -or $disc.title -or $disc.id -ne ('library-'+$disc.storeId)){throw 'Private metadata in library request'}
}
if($lookup.Invoke($null,@($rows,((101..116) -join ','))).Count -ne 15){throw 'Visible window limit failed'}
$parse=$catalog.GetMethod('AppleImageLink',[Reflection.BindingFlags]'NonPublic,Static')
$url='https://is1-ssl.mzstatic.com/image/thumb/Music122/v4/a/example/600x600bf-60.jpg'
$html='<meta name="apple:content_id" content="101"><meta name="twitter:image" content="'+$url+'">'
if($parse.Invoke($null,@($html,'101')) -ne $url){throw 'Valid album rejected'}
if($parse.Invoke($null,@($html,'102'))){throw 'Other release accepted'}
foreach($invalid in $url.Replace('mzstatic.com','invalid.test'),$url.Replace('600x600','600x400'),$url.Replace('https:','http:')){
    if($parse.Invoke($null,@($html.Replace($url,$invalid),'101'))){throw 'Invalid image accepted'}
}
Write-Output 'PASS exact library IDs only, no private metadata, bounded window, verified Apple image URLs'