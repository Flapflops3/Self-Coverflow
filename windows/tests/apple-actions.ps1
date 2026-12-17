param([string]$exe=(Join-Path $PSScriptRoot '../../dist/build-windows/English/Self Coverflow.exe'))
# Exercise the shipped label/identity gates only. Never start Apple Music or
# execute any UI Automation command against a real account.
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $exe).Path))
$type=$assembly.GetType('MusicClient',$true)
$albumType=$assembly.GetType('Album',$true)
$static=[Reflection.BindingFlags]'NonPublic,Static'
$policy=$assembly.GetType('Shelf',$true).GetMethod('AllowedSaveOperation',$static)
foreach($op in 'remove','delete','toggle','removeFromFavorites'){
    if($policy.Invoke($null,@('apple',$op))){throw "Unsafe Apple operation: $op"}
}
foreach($op in 'add','removeConfirmed'){
    if(!$policy.Invoke($null,@('apple',$op))){throw "Apple library operation rejected: $op"}
}
if($policy.Invoke($null,@('netease','removeConfirmed')) -or !$policy.Invoke($null,@('netease','remove'))){throw 'Provider operation mix-up'}
$instance=[Reflection.BindingFlags]'NonPublic,Instance'
$can=$type.GetMethod('CanChangeLibrary',$static)
$choose=$type.GetMethod('LibraryMenuIndex',$static)
$label=$type.GetMethod('LibraryLabel',$static)
$album=[Activator]::CreateInstance($albumType)
$album.title='Fixture'
$album.artist='Band'
$tile=$type.GetMethod('RemovalTileMatches',$static)
foreach($case in @(
    @('Fixture Band','Fixture','Band',$true),
    @("Fixture`nBand",'Fixture','Band',$true),
    @('Fixture Band','Fixture','',$true),
    @('Fixture','Fixture','',$false),
    @('Fixture Band','Fixture Deluxe','Band',$false),
    @('Fixture Band','Fixture','Band II',$false),
    @('Fixture Band','','Band',$false),
    @('Fixture Band','Band','Fixture',$false)
)){
    $caption,$title,$artist,$expected=$case
    if($tile.Invoke($null,@($album,$caption,$title,$artist)) -ne $expected){throw "Incorrect removal tile match: $caption / $title / $artist"}
}
if('PendingDialog' -notin $type.GetNestedType('LibraryAction',[Reflection.BindingFlags]::NonPublic).GetEnumNames()){
    throw 'A pre-existing confirmation must not count as a requested removal'
}
function Assert-AlbumChoice([bool]$add,[string[]]$names,[int]$expected){
    $argsForMethod=[object[]]::new(3)
    $argsForMethod[0]=$names
    $argsForMethod[1]='Fixture'
    $argsForMethod[2]=$add
    if($choose.Invoke($null,$argsForMethod) -ne $expected){throw "Unexpected choice for $names"}
}
foreach($case in @(
    @('Pin Album','Play “Fixture”','Add to Library','Delete from Library'),
    @('取消置顶专辑','播放“Fixture”','添加到资料库','从资料库删除'),
    @('釘選專輯','播放「Fixture」','加入資料庫','從資料庫中刪除'),
    @('取消釘選專輯','播放「Fixture」','加至資料庫','從資料庫刪除')
)){
    $pin,$play,$add,$remove=$case
    Assert-AlbumChoice $true @($pin,$play,$add) 2
    Assert-AlbumChoice $false @($remove,$play,$pin) 0
    Assert-AlbumChoice $true @($pin,$play,$remove) -1
    Assert-AlbumChoice $false @($pin,$play,$add) -1
    Assert-AlbumChoice $false @($pin,$play,$add,$remove) -1
    Assert-AlbumChoice $false @($pin,$play,$remove,$remove) -1
    Assert-AlbumChoice $false @($pin,'Play “Fixture Deluxe”',$remove) -1
    Assert-AlbumChoice $false @($play,$remove) -1
    Assert-AlbumChoice $false @($pin,$remove) -1
}
foreach($name in 'Delete','删除','移除下载','从设备删除','从云端移除','移到废纸篓','添加到喜爱','取消喜爱','Download','Remove Download','Delete Files','Add to Favorites','Remove from Favorites','Delete from Library (Song)'){
    if($label.Invoke($null,@($name,$true)) -or $label.Invoke($null,@($name,$false))){throw "Unsafe label $name"}
}
if(!$can.Invoke($null,@($album,$true,$true,$false))){throw 'Missing catalog add'}
if($can.Invoke($null,@($album,$true,$false,$true))){throw 'Local-only removal accepted'}
foreach($prop in 'storeAlbum','firstSong','cloudId'){
    $field=$albumType.GetField($prop,$instance)
    if($prop -eq 'cloudId'){$field.SetValue($album,'cloud')}else{$field.SetValue($album,[uint64]1)}
    if(!$can.Invoke($null,@($album,$true,$false,$true))){throw "Rejected $prop"}
    if($can.Invoke($null,@($album,$false,$false,$true))){throw 'Ambiguous album accepted'}
    if($can.Invoke($null,@($album,$true,$false,$false))){throw 'Missing library record accepted'}
    if($can.Invoke($null,@($album,$true,$true,$true))){throw 'Duplicate add accepted'}
    $field.SetValue($album,$null)
}
$album.artist=''
if($can.Invoke($null,@($album,$true,$true,$false))){throw 'Blank artist accepted'}
Write-Output 'PASS Apple album identity, four locales, add/remove direction and unsafe menu rejection'
