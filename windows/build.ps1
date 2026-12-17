param([switch]$LocalFiles)
$ErrorActionPreference = 'Stop'
$project=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stage=Join-Path $project 'dist/build-windows'
if($LocalFiles){$stage+='-local'}
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item -LiteralPath "$project/app","$project/locales","$PSScriptRoot/lib" -Destination $stage -Recurse -Force
Copy-Item -Path "$PSScriptRoot/*.dll" -Destination $stage -Force
Push-Location -LiteralPath $stage
try {
$fx = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$winmd = Join-Path $env:WINDIR 'System32/WinMetadata'
$refs = @('System.dll','System.Core.dll','System.Net.Http.dll','Microsoft.CSharp.dll','System.Web.Extensions.dll','System.Drawing.dll','System.Windows.Forms.dll',
    "$fx/System.Runtime.WindowsRuntime.dll","$fx/WPF/UIAutomationClient.dll","$fx/WPF/UIAutomationTypes.dll","$fx/WPF/WindowsBase.dll",
    "$winmd/Windows.Foundation.winmd","$winmd/Windows.Media.winmd","$winmd/Windows.Storage.winmd","$winmd/Windows.System.winmd",'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')
foreach ($assembly in @('System.Runtime','System.Runtime.InteropServices.WindowsRuntime')) {
    $refs += (Get-ChildItem "$env:WINDIR/Microsoft.NET/assembly/GAC_MSIL/$assembly" -Recurse -Filter "$assembly.dll" | Select-Object -First 1).FullName
}
Copy-Item 'lib/Shelf.UIAutomation.dll' $stage -Force
$compilerArgs = @('/nologo','/target:winexe','/platform:x64','/reference:Shelf.UIAutomation.dll','/utf8output','/optimize+','/win32icon:app/record.ico')
$compilerArgs+="/win32manifest:$PSScriptRoot/src/Shelf.manifest"
if($LocalFiles){
    $pkg=Join-Path $project 'dist/dependencies/taglibsharp.2.3.0.nupkg'
    New-Item -ItemType Directory -Force -Path (Split-Path $pkg) | Out-Null
    if(!(Test-Path -LiteralPath $pkg)){Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/taglibsharp/2.3.0/taglibsharp.2.3.0.nupkg' -OutFile $pkg}
    if((Get-FileHash $pkg).Hash -ne '3C3F5B55988F69E0BC84DC760FEB8351FEF4D5C09A322D88462E683D334DFBFC'){throw 'TagLibSharp package hash mismatch'}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=[IO.Compression.ZipFile]::OpenRead($pkg)
    try{[IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('lib/net462/TagLibSharp.dll'),(Join-Path $stage 'TagLibSharp.dll'),$true)}finally{$zip.Dispose()}
    $compilerArgs+='/define:LOCAL_FILES'
    $refs+='TagLibSharp.dll'
    Copy-Item "$project/local/TagLibSharp-*.txt" "$stage/lib" -Force
}
$compilerArgs += $refs | ForEach-Object { "/reference:$_" }
# Compile only current source files, never stale copies left by a previous build.
$sources = (Get-ChildItem -LiteralPath "$PSScriptRoot/src" -Filter '*.cs' -File).FullName
# Keep Explorer's product and file versions in sync with the selected installer.
$recipe=if($LocalFiles){'local-files'}else{'shelf'}
$product=if($LocalFiles){'Self Coverflow Local Files'}else{'Self Coverflow'}
$setupText=[IO.File]::ReadAllText("$PSScriptRoot/setup/$recipe.iss")
$productVersion=[regex]::Match($setupText,'(?m)^AppVersion=([0-9A-Za-z.-]+)\r?$').Groups[1].Value
$fileVersion=[regex]::Match($setupText,'(?m)^VersionInfoVersion=(\d+\.\d+\.\d+\.\d+)\r?$').Groups[1].Value
if(!$fileVersion -or !$productVersion){throw "Missing version in $recipe.iss"}
$versionSource=Join-Path $stage 'Shelf.Version.cs'
[IO.File]::WriteAllText($versionSource,@"
using System.Reflection;
[assembly: AssemblyTitle("$product")]
[assembly: AssemblyProduct("$product")]
[assembly: AssemblyFileVersion("$fileVersion")]
[assembly: AssemblyInformationalVersion("$productVersion")]
"@)
$sources += $versionSource
& "$fx/csc.exe" @compilerArgs '/out:Self Coverflow.exe' @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$edition = Join-Path $stage 'English'
New-Item -ItemType Directory -Force -Path "$edition/app","$edition/lib" | Out-Null
& "$fx/csc.exe" @compilerArgs '/define:ENGLISH' "/out:$edition/Self Coverflow.exe" @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Copy-Item 'app/record.ico','app/shelf.css','app/shelf.js','app/compact.js','app/drive-sound.js','app/disc-drive.wav','locales/en/index.html','locales/en/strings.js' "$edition/app" -Force
Copy-Item -Path 'lib/*.txt' -Destination "$edition/lib" -Force
Copy-Item 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','Shelf.UIAutomation.dll' $edition -Force
if($LocalFiles){
    Copy-Item 'TagLibSharp.dll' $edition -Force
    foreach($dir in $stage,$edition){
        Copy-Item "$project/local/player.js" "$dir/app" -Force
        $page=Join-Path $dir 'app/index.html'
        $html=[IO.File]::ReadAllText($page).Replace('src="compact.js"></script>','src="compact.js"></script><script defer src="player.js"></script>')
        [IO.File]::WriteAllText($page,$html)
    }
}
if(!$LocalFiles){
    foreach($dir in $stage,$edition){
        Copy-Item "$PSScriptRoot/scroll-renderer.js","$PSScriptRoot/netease.js","$PSScriptRoot/bottom.js","$PSScriptRoot/bottom.css" "$dir/app" -Force
        $page=Join-Path $dir 'app/index.html'
        $html=[IO.File]::ReadAllText($page).Replace('src="shelf.js"></script>','src="shelf.js"></script><script defer src="scroll-renderer.js"></script><script defer src="netease.js"></script>')
        $html=$html.Replace('https://art.local data:;', 'https://art.local https://*.mzstatic.com https://*.music.126.net https://y.gtimg.cn https://imge.kugou.com https://imge.kgimg.com data:; media-src https://*.music.126.net https://aqqmusic.tc.qq.com https://sjy6.stream.qqmusic.qq.com https://isure.stream.qqmusic.qq.com https://sharefs.kugou.com;')
        $html=$html.Replace('</head>','<link rel="stylesheet" href="bottom.css"><script defer src="bottom.js"></script></head>')
        [IO.File]::WriteAllText($page,$html)
    }
}
} finally {
    Pop-Location
}
exit 0
