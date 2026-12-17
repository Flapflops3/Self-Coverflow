param([string]$exe=(Join-Path $PSScriptRoot '../../dist/build-windows/English/Self Coverflow.exe'))
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $exe).Path))
$type=$assembly.GetType('AppleStart',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
$method=$type.GetMethod('Observe',$flags)
function New-StartCheck([bool]$newQueue=$true){
  $script:watch=$type.GetConstructors($flags)[0].Invoke(@($newQueue))
}
function Test-Progress([long]$ms,[double]$pos,[string]$expected,[bool]$match=$true,[bool]$playing=$true,[bool]$first=$true){
  $actual=$method.Invoke($script:watch,@($ms,$match,$playing,(!$playing),$first,$pos)).ToString()
  if($actual -ne $expected){throw "At $ms ms expected $expected, got $actual"}
}
New-StartCheck
Test-Progress 0 0 Wait
Test-Progress 8950 0 Wait
Test-Progress 9010 0 Retry
Test-Progress 18100 0 Wait
Test-Progress 18850 1 Started
New-StartCheck
Test-Progress 100 0 Wait
Test-Progress 250 0 Stopped $true $false
New-StartCheck
Test-Progress 100 0 Wait
Test-Progress 9600 0 Stopped $false
New-StartCheck $false
Test-Progress 0 0 Wait
Test-Progress 12000 0 Wait
Test-Progress 24000 0 Timeout
New-StartCheck
Test-Progress 100 23 Wait
Test-Progress 900 23 Wait
Test-Progress 1800 24 Started
New-StartCheck
Test-Progress 0 0 Wait $true $true $false
Test-Progress 10000 0 Wait $true $true $false
New-StartCheck
Test-Progress 0 -1 Wait
Test-Progress 14000 -1 Wait
Test-Progress 15000 0 Wait
Test-Progress 15600 1 Started
New-StartCheck
Test-Progress 0 0 Wait
Test-Progress 300 -1 Wait
Test-Progress 800 8 Wait
Test-Progress 1400 9 Started
New-StartCheck
Test-Progress 0 -1 Wait $true $true $false
Test-Progress 400 0 Wait
Test-Progress 10400 0 Wait
Write-Output 'PASS zero-progress retry, progress gate, pause, superseded track, resume, missing position, timeout'
# Exercise the real matching code without opening any player or reading a library.
$albumType=$assembly.GetType('Album',$true)
$trackType=$assembly.GetType('AlbumTrack',$true)
$stateType=$assembly.GetType('MediaState',$true)
$static=[Reflection.BindingFlags]'NonPublic,Static'
$match=$assembly.GetType('Playback',$true).GetMethod('MatchAlbum',$static)
$target=$type.GetMethod('Matches',$static)
$library=[Activator]::CreateInstance([Collections.Generic.List[object]].GetGenericTypeDefinition().MakeGenericType($albumType))
function New-ExampleAlbum([string]$id,[string]$song){
  $a=[Activator]::CreateInstance($albumType)
  $a.id=$id;$a.title='Collection';$a.artist='Artist'
  $tracks=$albumType.GetField('tracks',$flags).GetValue($a)
  $songs=$albumType.GetField('songs',$flags).GetValue($a)
  foreach($title in 'Intro',$song){
    $tracks.Add($trackType.GetConstructors($flags)[0].Invoke(@($title,'Artist',$tracks.Count)))
    $null=$songs.Add("$title`nArtist")
  }
  $library.Add($a)
  return $a
}
$state=[Activator]::CreateInstance($stateType)
$state.album='Collection';$state.title='Unrelated';$state.artist='Another Artist'
$one=New-ExampleAlbum 'A' 'Original'
if($match.Invoke($null,@($library,$state))){throw 'Unrelated artist matched by album title'}
$two=New-ExampleAlbum 'B' 'Bonus'
$state.artist='Artist';$state.title='Bonus';$state.albumId='B'
if($match.Invoke($null,@($library,$state)).id -ne 'B'){throw 'Exclusive bonus track matched the wrong edition'}
if(!$target.Invoke($null,@($two,1,$state)) -or $target.Invoke($null,@($two,0,$state)) -or $target.Invoke($null,@($one,1,$state))){throw 'Wrong track confirmed'}
$state.title='Intro'
if($match.Invoke($null,@($library,$state))){throw 'Ambiguous edition was silently selected'}
if(!$target.Invoke($null,@($two,-1,$state))){throw 'Whole album selection did not accept the intro'}
Write-Output 'PASS album identities, track selection and ambiguous editions'
