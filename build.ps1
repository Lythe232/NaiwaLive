param([string]$OutputPath = (Join-Path $PSScriptRoot 'dist\NaiwaPet.exe'))
$ErrorActionPreference = 'Stop'
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Install .NET Framework 4.8 or newer to build NaiwaPet.' }
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($OutputPath)) | Out-Null
$sourceFolder = Join-Path $PSScriptRoot 'source'
$references = 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms', 'System.Xml', 'System.Xaml'
$options = @('/nologo', '/unsafe+', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', "/out:$OutputPath")
$options += $references | ForEach-Object { "/reference:$_.dll" }
$options += 'WindowsBase', 'PresentationCore', 'PresentationFramework' | ForEach-Object { '/reference:' + (Join-Path $framework "WPF\$_.dll") }
$options += '/win32manifest:' + (Join-Path $sourceFolder 'app.manifest')
$options += '/win32icon:' + (Join-Path $sourceFolder 'pet.ico')
$resources = [ordered]@{
    'naiwa-front.png' = 'Naiwa.Front.png'
    'naiwa-front-body-plate.png' = 'Naiwa.FrontPlate.png'
    'naiwa-front-mouse.png' = 'Naiwa.FrontMouse.png'
    'naiwa-front-sleep.png' = 'Naiwa.FrontSleep.png'
    'christmas.svg' = 'Naiwa.Christmas.svg'
    'sleep-cap.svg' = 'Naiwa.SleepCap.svg'
    'wardrobe.svg' = 'Naiwa.Wardrobe.svg'
    'naiwa-devil-generated.png' = 'Naiwa.DevilGenerated.png'
    'naiwa-hold-generated.png' = 'Naiwa.HoldGenerated.png'
    'naiwa-think.png' = 'Naiwa.Think.png'
    'naiwa-think-rise.png' = 'Naiwa.ThinkRise.png'
    'naiwa-early.png' = 'Naiwa.Early.png'
    'naiwa-oops.png' = 'Naiwa.Oops.png'
    'naiwa-oops-rise.png' = 'Naiwa.OopsRise.png'
    'naiwa-pink.png' = 'Naiwa.Pink.png'
    'naiwa-sigma.png' = 'Naiwa.Sigma.png'
    'naiwa-sigma-face.png' = 'Naiwa.SigmaFace.png'
    'naiwa-sigma-body-plate.png' = 'Naiwa.SigmaPlate.png'
    'naiwa-white-angel.png' = 'Naiwa.WhiteAngel.png'
    'naiwa-white-wings.png' = 'Naiwa.WhiteWings.png'
    'naiwa-pink-laugh.png' = 'Naiwa.SharedLaugh.png'
    'character-forms.svg' = 'Naiwa.CharacterForms.svg'
    'naiwa-laugh.wav' = 'Naiwa.Laugh.wav'
    'keyboard.svg' = 'Naiwa.Keyboard.svg'
    'pet-menu.xaml' = 'Naiwa.PetMenu.xaml'
}
foreach ($name in $resources.Keys) {
    $file = Join-Path $sourceFolder (Join-Path 'assets' $name)
    $options += "/resource:$file,$($resources[$name])"
}
$inputs = (Get-ChildItem -LiteralPath $sourceFolder -File -Filter '*.cs' | Sort-Object Name).FullName
& $csc @options @inputs
if ($LASTEXITCODE -ne 0) { throw "NaiwaPet compilation failed (exit $LASTEXITCODE)." }
Get-Item -LiteralPath $OutputPath | Select-Object -ExpandProperty FullName
