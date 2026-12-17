param([string]$exe=(Join-Path $PSScriptRoot '../../dist/build-windows/English/Self Coverflow.exe'))
$ErrorActionPreference='Stop'
# Synthetic provider payloads. No account, playback, UI, or HTTP access.
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $exe).Path))
$catalog=$assembly.GetType('MusicCatalog',$true)
$shelf=$assembly.GetType('Shelf',$true)
$static=[Reflection.BindingFlags]'NonPublic,Static'
$valid=$catalog.GetMethod('ValidCoverId',$static)
$net=$catalog.GetMethod('NetAlbumPicture',$static)
$kg=$catalog.GetMethod('KuGouPicture',$static)
$picture=$catalog.GetMethod('ProviderPicture',$static)
$hash='0123456789ABCDEF0123456789ABCDEF'
foreach($entry in @(
    @('netease','ne-42',$true),@('netease','ne-0',$false),@('netease','ne-52&x=1',$false),
    @('qqweb','qq-abc123',$true),@('qqweb','qq-single-abc123',$true),@('qqweb','qq-abc/def',$false),
    @('kgweb','kg-12345',$true),@('kgweb',('kg-single-'+$hash),$true),@('kgweb','kg-single-012',$false),
    @('kgweb','ne-42',$false),@('qqweb','kg-42',$false),@('spotify','ne-42',$false)
)){
    $provider,$id,$expected=$entry
    if($valid.Invoke($null,@($provider,$id)) -ne $expected){throw "Unexpected $provider art key $id"}
}
$collection=[Collections.Generic.Dictionary[string,string]]::new()
$results=[Collections.Generic.Dictionary[string,string]]::new()
$legacy=[Collections.Generic.Dictionary[string,string]]::new()
$results['kg-42']=$hash
$collection['ne-11']=$null
$legacy['qq-abc123']='track1'
$contains=$shelf.GetMethod('HasProviderArt',$static)
foreach($id in 'kg-42','ne-11','qq-abc123','kg-99'){
    $values=[object[]]@($id,$collection,$results,$legacy,$null)
    if($contains.Invoke($null,$values) -ne ($id -ne 'kg-99')){throw "Unexpected authorization for $id"}
    if($id -eq 'kg-42' -and $values[4] -ne $hash){throw 'KuGou lost the authorized track hash'}
}
$results.Clear()
if($contains.Invoke($null,@('kg-42',$collection,$results,$legacy,$null))){throw 'Retired result still authorized'}
$reply=[Activator]::CreateInstance($assembly.GetType('NetEase+Response',$true))
$album=[Activator]::CreateInstance($assembly.GetType('NetEase+Item',$true))
$album.id=11
$album.picUrl='http://p1.music.126.net/a.jpg?param=360y360'
$reply.album=$album
if($net.Invoke($null,@($reply,[long]11)) -ne 'https://p1.music.126.net/a.jpg?param=500y500'){throw 'Incorrect NetEase cover'}
if($net.Invoke($null,@($reply,[long]12))){throw 'NetEase wrong edition accepted'}
$album.picUrl='https://p1.music.126.net.invalid/a.jpg'
if($net.Invoke($null,@($reply,[long]11))){throw 'Untrusted NetEase host'}
$row=[Collections.Generic.Dictionary[string,object]]::new()
$row['albumid']='42'
$row['imgurl']='http://imge.kugou.com/music/{size}/a.jpg'
if($kg.Invoke($null,@($row,'42')) -ne 'https://imge.kugou.com/music/500/a.jpg'){throw 'Incorrect KuGou cover'}
if($kg.Invoke($null,@($row,'43'))){throw 'KuGou wrong edition accepted'}
$row['imgurl']='https://imge.kugou.com.invalid/a.jpg'
if($kg.Invoke($null,@($row,'42'))){throw 'Untrusted KuGou host'}
$qq=$picture.Invoke($null,@('qqweb','qq-abc123',$null,[Threading.CancellationToken]::None)).GetAwaiter().GetResult()
if($qq -ne 'https://y.gtimg.cn/music/photo_new/T002R500x500M000abc123.jpg'){throw 'Incorrect QQ art URL'}
$cancelled=$picture.Invoke($null,@('qqweb','qq-abc123',$null,[Threading.CancellationToken]::new($true)))
if(!$cancelled.IsCanceled){throw 'Cancellation ignored'}
Write-Output 'PASS provider art IDs, request scope, exact editions, trusted hosts, dimensions and cancellation'

$mime=$assembly.GetType("Playback",$true).GetMethod("ThumbnailMime",$static)
foreach($pair in @(
    @([byte[]](255,216,255,224,0,0,0,0,0,0,0,0),'image/jpeg'),
    @([byte[]](137,80,78,71,13,10,26,10,0,0,0,0),'image/png'),
    @([Text.Encoding]::ASCII.GetBytes('GIF89a123456'),'image/gif'),
    @([Text.Encoding]::ASCII.GetBytes('RIFF1234WEBP'),'image/webp'),
    @([Text.Encoding]::ASCII.GetBytes('RIFF1234WAVE'),$null),
    @([byte[]](137,80),$null)
)){
    $parameters=[object[]]::new(1)
    $parameters[0]=$pair[0]
    if($mime.Invoke($null,$parameters) -ne $pair[1]){throw 'Unexpected session thumbnail signature'}
}
Write-Output 'PASS session thumbnail JPEG, PNG, GIF, WebP, truncated and non-image headers'
