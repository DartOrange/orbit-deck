param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$exe=(Resolve-Path "$PSScriptRoot/../OrbitDeck.exe").Path
$hash=(Get-FileHash $exe).Hash
if ($hash -ne (Get-FileHash "$PSScriptRoot/../demo/OrbitDeck.exe").Hash -or
    "$hash  OrbitDeck.exe" -ne (Get-Content "$PSScriptRoot/../demo/SHA256SUMS" -Raw).Trim()) {throw 'Packaged executables or checksum differ'}
$assembly=[Reflection.Assembly]::LoadFrom($exe)
$profile=[OrbitDeck.Profile]::Sample()
$profile.Items[4].Tint='#FFFFFF'
$profile.Items[4].Background='#E52845'
$profile.Items[1].Key=[OrbitDeck.Binding]::new(73,4)
$profile.Items[1].Key.Extra.Add(49)
$profile.Items[3].Key=[OrbitDeck.Binding]::new(74)
$profile.Items[3].Key.Extra.Add(71)
$profile.Items[3].Key.Extra.Add(72)
$profile=$profile.Clone()
$profile.Validate()
if ($profile.Items[1].Caption -ne 'Shift+I+1' -or $profile.Items[3].Caption -ne 'J+G+H') {throw 'Chord serialization'}
$order=$assembly.GetType('OrbitDeck.Native').GetMethod('PressOrder',[Reflection.BindingFlags]'Static,NonPublic')
if (($order.Invoke($null,@($profile.Items[1].Key)) -join ',') -ne '16,73,49') {throw 'Wrong Shift+I+1 order'}
if (($order.Invoke($null,@($profile.Items[3].Key)) -join ',') -ne '74,71,72') {throw 'Wrong J+G+H order'}
Write-Output 'Shift+I+1 and J+G+H round trip and press order passed'

# Run the same press / hold / release logic with a local sink instead of the user's desktop.
Add-Type @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
public static class ChordProbe {
    public static string Perform(Assembly app, object command, string mode) {
        var events = new List<int>();
        int checks=0;
        Func<int[],bool,int> sink = (keys,up) => {
            foreach (int k in keys) events.Add(up ? -k : k);
            return keys.Length;
        };
        Func<bool> cancel=()=>++checks>100 || (mode=="Hold" && events.Count>=2 && checks>5)
            || (mode=="Repeat" && events.Count>=8) || (mode=="Cancel" && events.Count>=4);
        Func<bool> held=()=>false;
        var method=app.GetType("OrbitDeck.Native").GetMethod("Perform",BindingFlags.Static|BindingFlags.NonPublic);
        var task=(Task<bool>)method.Invoke(null,new object[]{command,sink,10,5,cancel,held});
        if (!task.Wait(2000)) throw new Exception("Action did not stop");
        return string.Join(",",events);
    }
    public static string Play(Assembly app, object chord, int accepted) {
        var events = new List<int>();
        Func<int[],bool,int> sink = (keys,up) => {
            int count = up ? keys.Length : Math.Min(keys.Length,accepted);
            for (int i=0;i<count;i++) events.Add(up ? -keys[i] : keys[i]);
            return count;
        };
        var method = app.GetType("OrbitDeck.Native").GetMethod("Play",BindingFlags.Static|BindingFlags.NonPublic);
        var ok = ((Task<bool>)method.Invoke(null,new object[]{chord,sink,60,35})).GetAwaiter().GetResult();
        return ok + ":" + string.Join(",",events);
    }
}
'@
if ([ChordProbe]::Play($assembly,$profile.Items[1].Key,3) -ne 'True:16,73,49,-49,-73,-16') {throw 'Shift+I+1 release'}
if ([ChordProbe]::Play($assembly,$profile.Items[3].Key,3) -ne 'True:74,71,72,-72,-71,-74') {throw 'J+G+H release'}
if ([ChordProbe]::Play($assembly,$profile.Items[3].Key,2) -ne 'False:74,71,-71,-74') {throw 'Partial release'}
Write-Output 'Both chords held and released in reverse order; partial-send cleanup passed (local sink)'
if ([OrbitDeck.Binding]::new(27).Valid($false) -or [OrbitDeck.Binding]::new(27).Valid($true)) {throw 'Escape is bindable'}
$alt=[OrbitDeck.Binding]::new(18)
if (!$alt.Valid($false) -or !$alt.Valid($true) -or $alt.ToString() -ne 'Alt' -or
    [ChordProbe]::Play($assembly,$alt,1) -ne 'True:18,-18') {throw 'Bare Alt failed'}
if ([ChordProbe]::Play($assembly,[OrbitDeck.Binding]::new(49,1),2) -ne 'True:18,49,-49,-18') {throw 'Alt+1 failed'}
$legacy=[OrbitDeck.DeckLibrary]::new()
$legacy.Current.Menu.Items[0].Key.Code=27
$temporary=Join-Path $Output ("legacy-"+[guid]::NewGuid()+".json")
try {
    $stream=[IO.File]::Create($temporary)
    try { [Runtime.Serialization.Json.DataContractJsonSerializer]::new([OrbitDeck.DeckLibrary]).WriteObject($stream,$legacy) }
    finally { $stream.Dispose() }
    $fixed=[OrbitDeck.DeckLibrary]::Load($temporary)
    if ($fixed.Current.Menu.Items[0].Key.Code -ne 0 -or $fixed.Current.Menu.Items[1].Key.Code -ne 73) {throw 'Unsafe Escape migration'}
} finally { if (Test-Path $temporary) {[IO.File]::Delete($temporary)} }
Write-Output 'Bare Alt, Alt+1, Escape reservation and safe legacy loading passed'
$legacy.Current.Menu.Items[0].Key.Code=77
$legacy.Decks.Add([OrbitDeck.NamedMenu]::new())
$legacy.Active=1
$legacy.Current.Name='Older menu'
try {
    $legacy.Save($temporary)
    $json=[IO.File]::ReadAllText($temporary) -replace '"Enabled":(true|false|null),','' -replace '"Grid(Columns|Gap)":\d+,','' -replace '"OnRelease":false,',''
    if ($json.Contains('"Enabled"')) {throw 'Invalid legacy fixture'}
    [IO.File]::WriteAllText($temporary,$json)
    $fixed=[OrbitDeck.DeckLibrary]::Load($temporary)
    if ($fixed.Decks[0].Enabled -or !$fixed.Current.Enabled -or $fixed.Current.Menu.OnRelease -or
        $fixed.Current.Menu.GridColumns -ne 0 -or $fixed.Current.Menu.GridGap -ne 8) {throw 'Legacy menu migration failed'}
} finally { if (Test-Path $temporary) {[IO.File]::Delete($temporary)} }
Write-Output 'Legacy library enables only the formerly selected menu'
function Save-Layout($element,$width,$height,$name) {
    $element.Measure([Windows.Size]::new($width,$height))
    $element.Arrange([Windows.Rect]::new(0,0,$width,$height))
    $element.UpdateLayout()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($element)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream=[IO.File]::Create((Join-Path $Output "$name.png"))
    try { $png.Save($stream) } finally { $stream.Dispose() }
}
$face=[Activator]::CreateInstance($assembly.GetType('OrbitDeck.DeckFace'))
$face.StyleSet=$profile
$face.Items=$profile.Items
foreach ($shape in 'Wheel','Grid','Stack') {
    $profile.Shape=$shape
    $face.Selected=1
    $face.InvalidateVisual()
    Save-Layout $face 500 500 "layout-$shape"
    $hits=@{}
    for ($x=0;$x -lt 500;$x+=12) {
        for ($y=0;$y -lt 500;$y+=12) {
            $i=$face.Hit([Windows.Point]::new($x,$y))
            if ($i -ge 0) { $hits[$i]=1 }
        }
    }
    if ($hits.Count -ne $profile.Items.Count) {throw "Unreachable item on $shape"}
    Write-Output "$shape all $($hits.Count) reachable"
}
$profile.Shape='Wheel'
$ring=$profile.Wheel
$ring.Radius=140
$ring.Size=84
$ring.Gap=20
$face.Selected=-1
$face.InvalidateVisual()
Save-Layout $face 500 500 'custom-ring'
if ($face.Hit([Windows.Point]::new(250,110)) -ne 0 -or
    $face.Hit([Windows.Point]::new(250,180)) -ne -1 -or
    $face.Hit([Windows.Point]::new(250,40)) -ne -1 -or
    $face.Hit([Windows.Point]::new(304,121)) -ne -1) {throw 'Wheel ignores the gap or radius'}
function Read-Alpha([string]$name,$x,$y) {
    $bitmap=[Windows.Media.Imaging.BitmapFrame]::Create([uri](Join-Path $Output "$name.png"))
    $pixel=[byte[]]::new(4)
    $bitmap.CopyPixels([Windows.Int32Rect]::new($x,$y,1,1),$pixel,4,0)
    return $pixel[3]
}
if ((Read-Alpha 'custom-ring' 282 110) -ne 0 -or (Read-Alpha 'custom-ring' 282 390) -lt 120) {throw 'Incorrect sector alpha'}
$profile.Wheel=[OrbitDeck.WheelSettings]::new()
Write-Output 'Sector opacity, radius, size and non-selectable gaps passed'
$ring=$profile.Wheel
$additional=1..4 | ForEach-Object { [OrbitDeck.Entry]::new() }
foreach ($extra in $additional) { $profile.Items.Add($extra) }
foreach ($r in 80,160,640) {
    foreach ($s in 32,124,400) {
        foreach ($gap in 0,240) {
            $ring.SetRadius($r)
            $ring.SetSize($s)
            $ring.Gap=$gap
            $profile.Validate()
            $face.Resize()
            $mid=$face.Center.X
            if ($ring.Inner -lt 30 -or $mid -lt $ring.Outer+8) {throw 'Wheel geometry clipped'}
            foreach ($index in 0..11) {
                $a=$index*[Math]::PI/6
                $x=$mid+$ring.Radius*[Math]::Sin($a)
                $y=$mid-$ring.Radius*[Math]::Cos($a)
                if ($face.Hit([Windows.Point]::new($x,$y)) -ne $index) {throw "Unreachable $index at $r/$s/$gap"}
                if ($gap) {
                    $b=$a+[Math]::PI/12
                    $x=$mid+$ring.Radius*[Math]::Sin($b)
                    $y=$mid-$ring.Radius*[Math]::Cos($b)
                    if ($face.Hit([Windows.Point]::new($x,$y)) -ne -1) {throw 'Wide gap selected a command'}
                }
            }
        }
    }
}
$ring.SetRadius(80)
if ($ring.Size -ne 100) {throw 'Radius must preserve center clearance'}
foreach ($extra in $additional) { [void]$profile.Items.Remove($extra) }
$profile.Wheel=[OrbitDeck.WheelSettings]::new()
Write-Output '18 geometry combinations with 12 sectors, wide gaps and center clearance passed'
$library=[OrbitDeck.DeckLibrary]::new()
$library.Current.Menu=$profile
$editor=[Activator]::CreateInstance($assembly.GetType('OrbitDeck.Editor'),@($library,$null,$null))
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
function Show-Page($name) {
    Save-Layout $editor.Content 1088 750 "layout-$name"
}
Show-Page 'menu'
# Exercise the same import path as the file picker with a wide, transparent image.
$imageLibrary=[OrbitDeck.DeckLibrary]::new()
$imageMenu=$imageLibrary.Current.Menu
$imageMenu.Display='Key only'
$imageEditor=[Activator]::CreateInstance($assembly.GetType('OrbitDeck.Editor'),@($imageLibrary,$null,$null))
$editImage=$imageEditor.GetType().GetMethod('Edit',$flags)
$import=$imageEditor.GetType().GetMethod('ImportImage',$flags)
$pictureName='wide-'+[guid]::NewGuid()
$picturePath=[string](Join-Path $Output "$pictureName.png")
$imageDeck=Join-Path $Output "$pictureName.json"
$fixture=[Windows.Controls.Canvas]::new()
$oval=[Windows.Shapes.Ellipse]::new()
$oval.Width=360
$oval.Height=180
$oval.Fill=[Windows.Media.Brushes]::Lime
[void]$fixture.Children.Add($oval)
Save-Layout $fixture 360 180 $pictureName
try {
    $item=$imageMenu.Items[0]
    $item.Key=[OrbitDeck.Binding]::new(49,1)
    $item.Display='Key only'
    $editImage.Invoke($imageEditor,@($item))
    Save-Layout $imageEditor.Content 1088 750 'key-only-editor'
    $import.Invoke($imageEditor,@($item,$picturePath))
    if (!$item.IconPng -or $item.Display -ne 'Icon + key') {throw 'Image did not become visible'}
    $folder=$imageMenu.Items[2]
    if ($folder.DisplayMode($imageMenu) -ne 'Icon + name') {throw 'Folder lost its label'}
    $editImage.Invoke($imageEditor,@($folder))
    $import.Invoke($imageEditor,@($folder,$picturePath))
    [IO.File]::Delete($picturePath)
    $previous=$folder.IconPng
    [IO.File]::WriteAllText($picturePath,'bad image')
    $import.Invoke($imageEditor,@($folder,$picturePath))
    if ($previous -ne $folder.IconPng) {throw 'Bad image replaced a working icon'}
    [IO.File]::Delete($picturePath)
    $imageLibrary.Save($imageDeck)
    if ([IO.File]::ReadAllText($imageDeck).Contains($pictureName)) {throw 'Stored source path'}
    $loadedImages=[OrbitDeck.DeckLibrary]::Load($imageDeck)
    $copy=$loadedImages.Current.Menu.Clone()
    $customFace=[Activator]::CreateInstance($assembly.GetType('OrbitDeck.DeckFace'))
    $customFace.Items=$copy.Items
    $customFace.StyleSet=$copy
    $customFace.Resize()
    $copy.Items[1].Display='Key only'
    $copy.Items[1].Key=$profile.Items[1].Key
    foreach ($shape in 'Wheel','Stack','Grid') {
        $copy.Shape=$shape
        $customFace.InvalidateVisual()
        Save-Layout $customFace 500 500 "pictures-$shape"
    }
    $png=[Windows.Media.Imaging.BitmapFrame]::Create([uri](Join-Path $Output 'pictures-Wheel.png'))
    foreach ($xy in @(@(250,77),@(410,237))) {
        $pixel=[byte[]]::new(4)
        $png.CopyPixels([Windows.Int32Rect]::new($xy[0],$xy[1],1,1),$pixel,4,0)
        if ($pixel[1] -lt 240 -or $pixel[2] -gt 20) {throw 'Custom icon missing after save and copy'}
    }
    if ((Read-Alpha 'pictures-Wheel' 250 64) -ne 0) {throw 'Wide icon was stretched'}
    $copy.Items[0].Display='Key only'
    $customFace.InvalidateVisual()
    Save-Layout $customFace 500 500 'picture-hidden'
    $copy.Items[0].IconPng=$null
    $copy.Items[0].Name='Another name'
    $customFace.InvalidateVisual()
    Save-Layout $customFace 500 500 'key-without-image'
    if ((Get-FileHash "$Output/picture-hidden.png").Hash -ne (Get-FileHash "$Output/key-without-image.png").Hash) {
        throw 'Key only included an icon or name'
    }
    $copy.Items[0].Key=$profile.Items[3].Key
    $customFace.InvalidateVisual()
    Save-Layout $customFace 500 500 'key-changed'
    if ((Get-FileHash "$Output/key-changed.png").Hash -eq (Get-FileHash "$Output/key-without-image.png").Hash) {
        throw 'Key only did not render the new shortcut'
    }
    $savedEditor=[Activator]::CreateInstance($assembly.GetType('OrbitDeck.Editor'),@($loadedImages,$null,$null))
    Save-Layout $savedEditor.Content 1088 750 'picture-list'
    $editImage.Invoke($savedEditor,@($loadedImages.Current.Menu.Items[0]))
    Save-Layout $savedEditor.Content 1088 750 'picture-editor'
    $removeButton=$savedEditor.FindName('Panel').Children | Where-Object {$_ -is [Windows.Controls.DockPanel]} |
        ForEach-Object {$_.Children} | Where-Object {$_.Content -eq 'Remove'}
    $removeButton.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($loadedImages.Current.Menu.Items[0].IconPng) {throw 'Remove left the image in place'}
    $savedEditor.GetType().GetMethod('CancelEdit',$flags).Invoke($savedEditor,$null)
    if (!$loadedImages.Current.Menu.Items[0].IconPng) {throw 'Cancel did not restore the image'}
    Write-Output 'Key only, custom icons, aspect ratio, file independence and invalid replacement passed'
} finally {
    foreach ($path in $picturePath,$imageDeck) {if (Test-Path $path) {[IO.File]::Delete($path)}}
}
$editor.GetType().GetMethod('Edit',$flags).Invoke($editor,@($profile.Items[4]))
Show-Page 'entry'
$picker=[Windows.Controls.StackPanel]::new()
$picker.Background=[Windows.Media.Brushes]::MidnightBlue
$editor.GetType().GetMethod('BuildPicker',$flags).Invoke($editor,@($picker,'#FF8000',[Action[string]]{param($s) $script:picked=$s}))
Save-Layout $picker 400 150 'hue'
$picker.Children[0].Children[2].Children[1].Value=120
$picker.Children[3].Children[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
if ($script:picked -ne '#00FF00' -or !$library.Palette.Contains('#00FF00')) {throw 'Hue picker failed'}
Write-Output 'Hue selection and custom swatch passed'
$editor.GetType().GetField('recorder',$flags).SetValue($editor,[Windows.Controls.Button]::new())
$extend=$editor.GetType().GetMethod('ExtendChord',$flags)
foreach ($vk in 74,71,71,72) { [void]$extend.Invoke($editor,@($vk,0)) }
if ($editor.GetType().GetField('chord',$flags).GetValue($editor).ToString() -ne 'J+G+H') {throw 'Recording failed'}
$editor.GetType().GetField('chord',$flags).SetValue($editor,$null)
foreach ($vk in 73,49) { [void]$extend.Invoke($editor,@($vk,4)) }
if ($editor.GetType().GetField('chord',$flags).GetValue($editor).ToString() -ne 'Shift+I+1') {throw 'Modifier recording failed'}
Write-Output 'Editor chord assembly and repeated-key filtering passed'
$editor.GetType().GetMethod('CancelEdit',$flags).Invoke($editor,$null)
if ($editor.GetType().GetField('chord',$flags).GetValue($editor)) {throw 'Escape left pending keys'}
$oldName=$profile.Items[4].Name
$profile.Items[4].Name='Unsaved'
$editor.GetType().GetMethod('CancelEdit',$flags).Invoke($editor,$null)
if ($profile.Items[4].Name -ne $oldName) {throw 'Escape did not restore previous command'}
Write-Output 'Recording cancellation and edit rollback passed'
foreach ($tab in 1,2,3) {
    $editor.GetType().GetField('tab',$flags).SetValue($editor,$tab)
    $editor.GetType().GetMethod('Refresh',$flags).Invoke($editor,$null)
    Show-Page "tab$tab"
}
Write-Output 'Settings views rendered'
$profile.ShowHeading=$true
$profile.ShowGuide=$true
$profile.Wheel.SetRadius(640)
$profile.Wheel.SetSize(400)
$profile.Wheel.Gap=240
$editor.GetType().GetMethod('AddMenu',$flags).Invoke($editor,@($true))
$library.Current.Menu.ShowHint=$true
$library.Current.Name='Work'
$library.Current.Menu.Items[0].Name='Search'
$library.Current.Menu.Shape='Grid'
$library.Current.Menu.Open.Code=120
if ($library.Current.Enabled -or !$library.Decks[0].Enabled) {throw 'Duplicate changed active bindings'}
$editor.GetType().GetMethod('Refresh',$flags).Invoke($editor,$null)
$panel=$editor.FindName('Panel')
$row=$panel.Children | Where-Object {$_ -is [Windows.Controls.DockPanel] -and $_.Children[0].Content -eq 'Inactive'}
$row.Children[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
if (!$library.Current.Enabled) {throw 'Enable menu button'}
$library.Current.Menu.Open.Code=119
try { $library.Validate(); throw 'Duplicate active opener accepted' } catch [IO.InvalidDataException] {}
$library.Current.Menu.Open.Code=120
foreach ($tab in 1,2) {
    $editor.GetType().GetField('tab',$flags).SetValue($editor,$tab)
    $editor.GetType().GetMethod('Refresh',$flags).Invoke($editor,$null)
    $option=if ($tab -eq 1) {'4'} else {'Hold & release'}
    $button=$panel.Children | Where-Object {$_ -is [Windows.Controls.WrapPanel]} |
        ForEach-Object {$_.Children} | Where-Object {$_.Content -eq $option}
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($tab -eq 1) {
        $gap=$panel.Children | Where-Object {$_ -is [Windows.Controls.Slider] -and $_.Maximum -eq 32}
        $gap.Value=16
    }
    Show-Page "release-tab$tab"
}
$editor.GetType().GetField('tab',$flags).SetValue($editor,3)
$savePath=Join-Path $Output ("menus-"+[guid]::NewGuid()+".json")
try {
    $library.Save($savePath)
    $loaded=[OrbitDeck.DeckLibrary]::Load($savePath)
    if (@($loaded.EnabledMenus).Count -ne 2 -or !$loaded.Current.Menu.OnRelease -or
        $loaded.Current.Menu.GridGap -ne 16 -or $loaded.Current.Menu.GridColumns -ne 4) {throw 'Menu options lost'}
    if (!$loaded.Palette.Contains('#00FF00')) {throw 'Lost custom palette'}
    if (!$loaded.Current.Menu.ShowHeading -or !$loaded.Current.Menu.ShowHint -or !$loaded.Current.Menu.ShowGuide -or
        $loaded.Decks[0].Menu.ShowHint -or $loaded.Current.Menu.Wheel.Outer -ne 840 -or
        $loaded.Current.Menu.Wheel.Gap -ne 240) {throw 'Menu labels or extended sizes did not persist'}
    if ($loaded.Current.Name -ne 'Work' -or $loaded.Current.Menu.Open.Code -ne 120 -or
        $loaded.Decks[0].Menu.Items[0].Name -ne 'Map' -or $loaded.Decks[0].Menu.Shape -ne 'Wheel') {throw 'Menu data leaked'}
    $editor.GetType().GetMethod('SelectMenu',$flags).Invoke($editor,@(0))
    $profile.ShowHeading=$profile.ShowGuide=$false
    $profile.Wheel=[OrbitDeck.WheelSettings]::new()
    $editor.GetType().GetMethod('Refresh',$flags).Invoke($editor,$null)
    Show-Page 'menus'
    if ($editor.DeckName -ne 'Default') {throw 'Switch failed'}
    Write-Output 'Duplicate, edit, switch, save, reload and menu independence passed'
} finally {
    if (Test-Path $savePath) {[IO.File]::Delete($savePath)}
}

$overlayType=$assembly.GetType('OrbitDeck.Overlay')
$result=[Action[OrbitDeck.Entry,bool]]{param($item,$restore) $script:selected=$item}
function New-Overlay {
    $window=[Activator]::CreateInstance($overlayType,@($profile,$true,$result))
    $window.Width=900
    $window.Height=800
    [void]$overlayType.GetMethod('Fit',$flags).Invoke($window,@(900.0,800.0))
    $window.Measure([Windows.Size]::new(900,800))
    $window.Arrange([Windows.Rect]::new(0,0,900,800))
    $window.Content.Measure([Windows.Size]::new(900,800))
    $window.Content.Arrange([Windows.Rect]::new(0,0,900,800))
    $window.Content.UpdateLayout()
    $overlayType.GetField('ready',$flags).SetValue($window,$true)
    [void]$overlayType.GetMethod('Level',$flags).Invoke($window,$null)
    return $window
}
function Assert-Centered($window) {
    $pointer=$window.FindName('Pointer')
    $face=$window.FindName('Face')
    $transform=$pointer.RenderTransform
    if ([math]::Abs($transform.X-450) -gt 1 -or [math]::Abs($transform.Y-400) -gt 1) {
        throw "Uncentered pointer: $($transform.X), $($transform.Y)"
    }
    if ($face.Selected -ne -1 -or $overlayType.GetField('hover',$flags).GetValue($window).IsRunning) {throw 'Accidental initial hover'}
}
foreach ($shape in 'Wheel','Grid','Stack') {
    $profile.Shape=$shape
    $profile.Execute='Hover'
    $window=New-Overlay
    Assert-Centered $window
    if ($window.FindName('Face').Center.X -ne 250) {throw 'Unexpected default center'}
    if ($window.FindName('Pointer').Visibility -ne 'Visible' -or $window.FindName('HeaderPanel').Visibility -ne 'Collapsed' -or
        $window.FindName('FooterPanel').Visibility -ne 'Collapsed') {throw 'Expected menu-only defaults and dot pointer'}
    $epoch=$overlayType.GetField('levelStarted',$flags).GetValue($window)
    $window.MousePacket(500,300,$epoch-1)
    $window.MousePacket(2,-3,$epoch+1)
    $overlayType.GetMethod('ProcessMotion',$flags).Invoke($window,$null)
    Assert-Centered $window
    if ($shape -eq 'Wheel') {Save-Layout $window.Content 900 800 'overlay-only'}
    $window.Finish($null,$false)
}
$profile.Execute='Click'
$originalProfile=$profile
$profile=$loaded.Current.Menu.Clone()
$profile.Execute='Hover'
$profile.StayOpen=$true
$profile.Items[0].Action='Repeat'
foreach ($cols in 1..12) {
    $profile.GridColumns=$cols
    $window=New-Overlay
    $grid=$window.FindName('Face')
    $cell=$grid.GetType().GetMethod('Cell',$flags)
    for ($i=0;$i -lt $profile.Items.Count;$i++) {
        $rect=$cell.Invoke($grid,@($i))
        if ($rect.Right -gt $grid.Width -or $rect.Bottom -gt $grid.Height -or
            $grid.Hit([Windows.Point]::new($rect.Left+5,$rect.Top+5)) -ne $i) {throw "Grid hit $cols / $i"}
        if ($i -eq 0) {$first=$rect}
        if ($i -eq $cols -and ($rect.Left -ne $first.Left -or $rect.Top-$first.Bottom -ne 16)) {throw 'Wrong row break or gap'}
    }
    $window.ReleaseOpener()
    if ($script:selected) {throw 'Neutral release should cancel'}
}
$profile.GridColumns=4
$window=New-Overlay
$window.Step(1)
$window.ControlPressed(1,0)
$window.MouseReleased(1,0)
if (!$window.Capturing -or $profile.Items[1].OnHover($profile)) {throw 'Early command activation'}
$window.ReleaseOpener()
if ($script:selected.Action -ne 'Tap' -or $profile.Items[0].Action -ne 'Repeat') {throw 'Unsafe continuous release action'}
$window=New-Overlay
1..3 | ForEach-Object { $window.Step(1) }
$window.ReleaseOpener()
if ($script:selected) {throw 'Folder executed on release'}
$window=New-Overlay
$window.Motion(-177,-64)
$window.ReleaseOpener()
if ($script:selected.Name -ne 'Search') {throw 'Last motion was not processed before release'}
$window=New-Overlay
$window.Step(1)
$window.Finish($null,$false)
$window.ReleaseOpener()
if ($script:selected) {throw 'Cancelled selection fired on key up'}
$window=New-Overlay
$window.Step(1)
$window.Step(1)
$window.Motion(60,0)
$window.ReleaseOpener()
if ($script:selected) {throw 'Moving into the grid gap did not cancel'}
$profile=$originalProfile
Write-Output 'Grid columns, hit testing, spacing, neutral/folder cancellation and release behavior passed'
$profile.Shape='Wheel'
$profile.Wheel.SetRadius(640)
$profile.Wheel.SetSize(400)
$profile.Wheel.Gap=240
foreach ($options in 0,1,2,4,7) {
    $profile.ShowHeading=($options -band 1) -ne 0
    $profile.ShowHint=($options -band 2) -ne 0
    $profile.ShowGuide=($options -band 4) -ne 0
    $window=New-Overlay
    Assert-Centered $window
    foreach ($label in 'HeaderPanel','Hint','Guide') {
        $expected=@{HeaderPanel=$profile.ShowHeading; Hint=$profile.ShowHint; Guide=$profile.ShowGuide}
        if (($window.FindName($label).Visibility -eq 'Visible') -ne $expected[$label]) {throw "Wrong visibility: $label"}
    }
    $box=$window.FindName('Box')
    if ($box.Height -gt 800 -or $box.Width -gt 900) {throw 'Max wheel larger than viewport'}
    $window.Motion(360,0)
    $overlayType.GetMethod('ProcessMotion',$flags).Invoke($window,$null)
    if ($window.FindName('Face').Selected -ne 2) {throw 'Scaled wheel pointer mismatch'}
    if ($options -eq 7) {Save-Layout $window.Content 900 800 'overlay-full'}
    $window.MouseReleased(1,0)
    Assert-Centered $window
    $window.Finish($null,$false)
}
$profile.ShowHeading=$profile.ShowHint=$profile.ShowGuide=$false
$profile.Wheel=[OrbitDeck.WheelSettings]::new()
Write-Output 'Menu-only defaults, label options, stale motion, jitter and centered folder entry passed'
$overlay=New-Overlay
1..3 | ForEach-Object { $overlay.Step(1) }
$overlay.MouseReleased(1,0)
if ($overlay.FindName('Face').Level -ne 'Squad') {throw 'Expected Squad'}
$overlay.MouseReleased(2,0)
if ($overlay.FindName('Face').Level -ne 'Main menu') {throw 'Expected parent'}
$overlay.Step(1)
$overlay.Step(1)
$overlay.MouseReleased(1,0)
if ($script:selected.Caption -ne 'Shift+I+1') {throw 'Wrong selection'}
$profile.OpenFolder='Hover'
$profile.Items[2].Dwell=175
$profile.Items[2].Children[0].Trigger='Hover'
$profile.Items[2].Children[0].Dwell=1850
$profile.Items[2].Children[2].Trigger='Click'
$profile.Validate()
if ($profile.Items[2].Children[2].OnHover($profile) -or $profile.Items[2].Children[0].Delay($profile) -ne 1850) {throw 'Local timing ignored'}
$overlay=New-Overlay
$overlay.Motion(160,0)
$overlayType.GetMethod('ProcessMotion',$flags).Invoke($overlay,$null)
if (!$overlayType.GetField('hover',$flags).GetValue($overlay).IsRunning) {throw 'Expected hover timer'}
if ($overlayType.GetField('dwell',$flags).GetValue($overlay) -ne 175) {throw 'Wrong folder dwell'}
$overlay.Step(1)
if ($overlayType.GetField('hover',$flags).GetValue($overlay).IsRunning) {throw 'Stale hover timer'}
$overlay.Finish($null,$false)
if ($script:selected) {throw 'Expected no command'}
Write-Output 'Nested navigation, back, selection, hover arming and cancellation passed'

$baseline=$profile
$profile=[OrbitDeck.Profile]::Sample()
$profile.Shape='Canvas'
$profile.StayOpen=$true
$profile.Validate()
$profile.Items[0].Key=[OrbitDeck.Binding]::new(71,2)
$profile.Items[0].Interval=40
$profile.Items[0].Trigger='Hover'
foreach ($mode in 'Double tap','Hold','Repeat','Cancel') {
    $item=$profile.Items[0]
    $item.Action=if ($mode -eq 'Cancel') {'Double tap'} else {$mode}
    $events=[ChordProbe]::Perform($assembly,$item,$mode)
    $expected=if ($mode -in 'Hold','Cancel') {'17,71,-71,-17'} else {'17,71,-71,-17,17,71,-71,-17'}
    if ($events -ne $expected) {throw "Invalid $mode order: $events"}
    if ($item.Continuous -and $item.OnHover($profile)) {throw 'Continuous command armed on hover'}
}
Write-Output 'Double tap, cancellation between taps, Hold and Repeat cleanup passed'
$profile.Items[0].Action='Hold'
$window=New-Overlay
Assert-Centered $window
$board=$window.FindName('Face')
if ($board.Width -ne 960 -or $board.Height -ne 560) {throw 'Canvas dimensions'}
$window.Step(1)
$window.ControlPressed(1,0)
$window.Step(1)
if (!$board.Pressed -or $board.Selected -ne 0) {throw 'Hold did not lock selection'}
$window.MouseReleased(2,0)
if (!$board.Pressed) {throw 'Wrong release ended hold'}
$window.MouseReleased(1,0)
if ($board.Pressed -or !$window.Capturing) {throw 'Hold release in pinned menu'}
$window.Step(1)
$window.MouseReleased(1,0)
if (!$window.Capturing -or $board.Selected -ne 1) {throw 'Tap closed pinned menu'}
$window.Step(1)
$window.MouseReleased(1,0)
$window.Step(1)
$window.MouseReleased(1,0)
if ($board.Level -ne 'Squad') {throw 'Pinned action reset folder'}
$window.MouseReleased(2,0)
$window.MouseReleased(2,0)
$window.MouseReleased(1,0)
if (!$window.Capturing -or $board.Level -ne 'Main menu') {throw 'Back closed pinned root'}
$window.Finish($null,$true)
$profile.StayOpen=$false
$window=New-Overlay
$window.Step(1)
$window.ControlPressed(13,0)
$window.MouseReleased(13,0)
if ($window.Capturing) {throw 'Single-use hold did not close on release'}
Write-Output 'Pinned navigation, hold capture, release matching and single-use behavior passed'
$canvasLibrary=[OrbitDeck.DeckLibrary]::new()
$canvasLibrary.Current.Menu=$profile
$canvasEditor=[Activator]::CreateInstance($editor.GetType(),@($canvasLibrary,$null,$null))
$canvasFace=$canvasEditor.FindName('Preview')
for ($i=0;$i -lt 5;$i++) {
    $tile=$profile.Items[$i].Tile
    $tile.Shape=[OrbitDeck.CanvasTile]::Shapes[$i]
    $center=[Windows.Point]::new(($tile.X+$tile.Width/2),($tile.Y+$tile.Height/2))
    $corner=[Windows.Point]::new(($tile.X+1),($tile.Y+1))
    if ($canvasFace.Hit($center) -ne $i -or (($canvasFace.Hit($corner) -eq $i) -ne ($i -eq 1))) {throw "Hit mask: $($tile.Shape)"}
}
$edit=$editor.GetType().GetMethod('Edit',$flags)
$edit.Invoke($canvasEditor,@($profile.Items[0]))
Save-Layout $canvasEditor.Content 1088 750 'canvas-editor'
$profile.Items[0].Tile.Move(-999,999)
$profile.Items[0].Tile.Resize(10000,10)
if (!$profile.Items[0].Tile.Valid -or $profile.Items[0].Tile.Width -ne 960 -or $profile.Items[0].Tile.Height -ne 32) {throw 'Bounds'}
$editor.GetType().GetMethod('CancelEdit',$flags).Invoke($canvasEditor,$null)
if ($profile.Items[0].Tile.Width -ne 144) {throw 'Canvas edit rollback'}
$editor.GetType().GetMethod('AddKeyboard',$flags).Invoke($canvasEditor,$null)
$keysMenu=$canvasLibrary.Current.Menu
$canvasLibrary.Validate()
if ($keysMenu.Items.Count -ne 56 -or !$keysMenu.StayOpen -or !$keysMenu.RequiresCanvas) {throw 'Keyboard preset'}
for ($i=0;$i -lt $keysMenu.Items.Count;$i++) {
    $tile=$keysMenu.Items[$i].Tile
    if ($canvasFace.Hit([Windows.Point]::new(($tile.X+$tile.Width/2),($tile.Y+$tile.Height/2))) -ne $i) {throw "Unreachable preset key $i"}
}
Save-Layout $canvasEditor.Content 1088 750 'canvas-keyboard'
$edit.Invoke($canvasEditor,@($keysMenu.Items[0]))
$keysMenu.Items[0].Action='Double tap'
$editor.GetType().GetMethod('Refresh',$flags).Invoke($canvasEditor,$null)
Save-Layout $canvasEditor.Content 1088 750 'canvas-key'
$editor.GetType().GetField('tab',$flags).SetValue($canvasEditor,2)
$editor.GetType().GetMethod('Refresh',$flags).Invoke($canvasEditor,$null)
Save-Layout $canvasEditor.Content 1088 750 'canvas-controls'
try {
    $canvasLibrary.Save($savePath)
    $saved=[OrbitDeck.DeckLibrary]::Load($savePath)
    $copy=$saved.Current.Menu.Clone()
    $copy.Items[0].Tile.Move(0,0)
    if ($saved.Current.Menu.Items[0].Tile.X -ne 34 -or !$saved.Current.Menu.StayOpen -or
        $saved.Decks[0].Menu.Items[0].Interval -ne 40 -or $saved.Decks[0].Menu.Items[0].Action -ne 'Hold') {throw 'Canvas persistence'}
    $copy.Shape='Grid'
    try { $copy.Validate(); throw 'Oversized grid accepted' } catch [IO.InvalidDataException] {}
    $copy.Shape='Canvas'
    $copy.Items[0].Tile.Width=-1
    try { $copy.Validate(); throw 'Invalid tile accepted' } catch [IO.InvalidDataException] {}
} finally { if (Test-Path $savePath) {[IO.File]::Delete($savePath)} }
Write-Output 'Five canvas masks, bounds, rollback, 56 keyboard keys, persistence and validation passed'
$profile=[OrbitDeck.Profile]::Sample()
$profile.StayOpen=$true
$folderMenus=[OrbitDeck.DeckLibrary]::new()
$folderMenus.Current.Menu=$profile
$folderEditor=[Activator]::CreateInstance($editor.GetType(),@($folderMenus,$null,$null))
$editor.GetType().GetMethod('AddKeyboardFolder',$flags).Invoke($folderEditor,$null)
$folderMenus.Validate()
if ($folderEditor.FindName('Preview').Layout -ne 'Canvas' -or $profile.RequiresCanvas) {throw 'Unexpected folder layout'}
$window=New-Overlay
$window.Step(-1)
$window.MouseReleased(1,0)
$board=$window.FindName('Face')
if ($window.FindName('Box').Width -lt 880 -or $board.Layout -ne 'Canvas' -or $board.Items.Count -ne 56) {throw 'Wheel to keyboard transition'}
Assert-Centered $window
Save-Layout $window.Content 900 800 'canvas-folder'
$window.MouseReleased(2,0)
if ($board.Layout -ne 'Wheel' -or $board.Items.Count -ne 9) {throw 'Keyboard to wheel transition'}
Assert-Centered $window
$window.Finish($null,$false)
Write-Output 'Keyboard folder, transition from wheel and return to parent passed'
$profile=$baseline

# Exercise the actual tray item callbacks without displaying a window or sending input.
$env:ORBITDECK_TEST_ID=[guid]::NewGuid().ToString()
$tempFile=Join-Path ([IO.Path]::GetTempPath()) "OrbitDeck-$env:ORBITDECK_TEST_ID/deck.json"
$appType=$assembly.GetType('OrbitDeck.App')
$app=[Activator]::CreateInstance($appType,$true)
try {
    $library.Decks[0].Menu.Open=[OrbitDeck.Binding]::new(134,6)
    $library.Decks[1].Menu.Open=[OrbitDeck.Binding]::new(135,6)
    $appType.GetField('library',$flags).SetValue($app,$library)
    $appType.GetMethod('TrayText',$flags).Invoke($app,$null)
    $switcher=$appType.GetField('switcher',$flags).GetValue($app)
    foreach ($index in 1,0,1,0) {
        $enabled=!$switcher.DropDownItems[$index].Checked
        $switcher.DropDownItems[$index].PerformClick()
        $read=[OrbitDeck.DeckLibrary]::Load($tempFile)
        if ($read.Active -ne 0 -or $switcher.DropDownItems[$index].Checked -ne $enabled -or
            $read.Decks[$index].Enabled -ne $enabled) {throw 'Tray activation failed'}
        if ($appType.GetField('registered',$flags).GetValue($app).Count -ne @($read.EnabledMenus).Count) {throw 'Wrong hotkey count'}
    }
    Write-Output 'Tray selection, shortcut registration and persistence passed'
    $appType.GetMethod('Disarm',$flags).Invoke($app,$null)
    $baseline=$profile
    $profile=$loaded.Current.Menu.Clone()
    $opener=$appType.GetMethod('OpenerEvent',$flags)
    foreach ($control in 120,4,5,6) {
        $profile.Open=[OrbitDeck.Binding]::new($control)
        $window=New-Overlay
        $window.Motion(-177,-64)
        $appType.GetField('overlay',$flags).SetValue($app,$window)
        $appType.GetField('releaseOpener',$flags).SetValue($app,$control)
        if (!$opener.Invoke($app,@($control,$control,$true))) {throw 'Repeated down escaped'}
        if ($opener.Invoke($app,@(121,121,$false))) {throw 'Wrong release captured'}
        if (!$opener.Invoke($app,@($control,$control,$false))) {throw 'Matching release missed'}
        $app.Dispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::Background)
        if ($window.Capturing -or $script:selected.Name -ne 'Search') {throw "Release routing failed for $control"}
        if ($opener.Invoke($app,@($control,$control,$false))) {throw 'Duplicate release captured'}
        $appType.GetField('overlay',$flags).SetValue($app,$null)
    }
    $profile=$baseline
    Write-Output 'Keyboard, middle and side button release routing, repeats and mismatched up events passed'
    $source=$appType.GetField('sink',$flags).GetValue($app)
    $leftAlt=[Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,$source,0,[Windows.Input.Key]::LeftAlt)
    $escape=[Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,$source,0,[Windows.Input.Key]::Escape)
    $leftAlt.RoutedEvent=[Windows.Input.Keyboard]::PreviewKeyDownEvent
    $escape.RoutedEvent=[Windows.Input.Keyboard]::PreviewKeyDownEvent
    $editType=$editor.GetType()
    $editType.GetMethod('Edit',$flags).Invoke($editor,@($profile.Items[0]))
    function Invoke-RecordButton {
        $buttons=$editor.FindName('Panel').Children | Where-Object {$_ -is [Windows.Controls.DockPanel]}
        $buttons[0].Children[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    }
    Invoke-RecordButton
    $editType.GetMethod('RecordKey',$flags).Invoke($editor,@($editor,$leftAlt))
    $editType.GetMethod('ReleaseKey',$flags).Invoke($editor,@($editor,$leftAlt))
    if ($profile.Items[0].Caption -ne 'Alt') {throw 'Alt recording through editor failed'}
    Invoke-RecordButton
    $editType.GetMethod('RecordKey',$flags).Invoke($editor,@($editor,$escape))
    if ($profile.Items[0].Caption -ne 'Alt' -or $editType.GetField('recorder',$flags).GetValue($editor)) {throw 'Escape recording failed'}
    $editType.GetField('tab',$flags).SetValue($editor,2)
    $editType.GetMethod('Refresh',$flags).Invoke($editor,$null)
    Invoke-RecordButton
    $editType.GetMethod('RecordKey',$flags).Invoke($editor,@($editor,$leftAlt))
    $editType.GetMethod('ReleaseKey',$flags).Invoke($editor,@($editor,$leftAlt))
    if ($profile.Open.Code -ne 18) {throw 'Alt opener recording failed'}
    Write-Output 'Editor key handlers: bare Alt for output and opener, Escape preserves old binding'
    $send=$assembly.GetType('OrbitDeck.Native').GetMethod('SendChord')
    $result=$send.Invoke($null,@([IntPtr]::Zero,$alt,$profile.Delivery,[Func[bool]]{return $false})).Result
    if ($result -notmatch 'unavailable') {throw 'Should not dispatch to a missing window'}
    $foreground=$assembly.GetType('OrbitDeck.Native').GetMethod('GetForegroundWindow',[Reflection.BindingFlags]'Static,NonPublic')
    if ($foreground.Invoke($null,$null) -ne [IntPtr]::Zero) {
        $result=$send.Invoke($null,@([IntPtr]::new(-1),$alt,$profile.Delivery,[Func[bool]]{return $false}))
        if (!$result.IsCompleted -or $result.Result -notmatch 'lost focus|Cancelled') {throw 'Should not dispatch to a different window'}
    }
    Write-Output 'Wrong foreground window rejected before dispatch'
} finally {
    $appType.GetMethod('Disarm',$flags).Invoke($app,$null)
    $appType.GetField('tray',$flags).GetValue($app).Dispose()
    $appType.GetField('sink',$flags).GetValue($app).Dispose()
    foreach ($file in $tempFile,"$tempFile.bak") { if (Test-Path $file) {[IO.File]::Delete($file)} }
    [Environment]::SetEnvironmentVariable('ORBITDECK_TEST_ID',$null,'Process')
}
