param([switch]$Test)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$release = Import-PowerShellDataFile (Join-Path $root 'release.psd1')
$version = $release.Version
if ($version -notmatch '^(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,2})\.(0|[1-9][0-9]{0,4})$') {
    throw 'Use uma versao de release no formato X.Y.Z.'
}
$numbers = [Version]$version
if ($numbers.Major -gt 255 -or $numbers.Minor -gt 255 -or $numbers.Build -gt 65534) {
    throw 'A versao de release excede os limites do Windows Installer ou do .NET Framework.'
}
$productCode = ([Guid]$release.ProductCode).ToString('B').ToUpperInvariant()
$appVersion = "$version.0"
$work = New-Item -ItemType Directory -Force -Path (Join-Path $root 'build')
$dist = New-Item -ItemType Directory -Force -Path (Join-Path $root 'dist')
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$versionSource = Join-Path $work.FullName 'ReleaseVersion.cs'
[IO.File]::WriteAllText($versionSource, ('[assembly: System.Reflection.AssemblyVersion("' + $appVersion + '")]'))

Add-Type -AssemblyName System.Drawing
$icon = Join-Path $work.FullName 'Reminder.ico'
$art = [Drawing.Bitmap]::new(64, 64)
try {
    $graphics = [Drawing.Graphics]::FromImage($art)
    try {
        $graphics.SmoothingMode = 'AntiAlias'
        $background = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(14, 104, 88))
        $face = [Drawing.Pen]::new([Drawing.Color]::White, 4)
        try {
            $face.StartCap = $face.EndCap = 'Round'
            $graphics.FillEllipse($background, 1, 1, 62, 62)
            $graphics.DrawEllipse($face, 14, 14, 36, 36)
            $graphics.DrawLines($face, [Drawing.Point[]]@(
                [Drawing.Point]::new(32, 22), [Drawing.Point]::new(32, 32), [Drawing.Point]::new(40, 36)))
        } finally {
            $face.Dispose()
            $background.Dispose()
        }
    } finally { $graphics.Dispose() }

    $png = [IO.MemoryStream]::new()
    try {
        $art.Save($png, [Drawing.Imaging.ImageFormat]::Png)
        $writer = [IO.BinaryWriter]::new([IO.File]::Create($icon))
        try {
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]1)
            $writer.Write([byte]64)
            $writer.Write([byte]64)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([uint32]$png.Length)
            $writer.Write([uint32]22)
            $writer.Write($png.ToArray())
        } finally { $writer.Dispose() }
    } finally { $png.Dispose() }
} finally { $art.Dispose() }

$payload = New-Item -ItemType Directory -Force -Path (Join-Path $work.FullName 'payload')
$app = Join-Path $payload.FullName 'Reminder.exe'
$manifest = Join-Path $work.FullName 'Reminder.manifest'
$manifestTemplate = [IO.File]::ReadAllText((Join-Path $root 'src\Reminder.manifest'))
[IO.File]::WriteAllText($manifest, $manifestTemplate.Replace('version="0.0.0.0"', ('version="' + $appVersion + '"')))
$env:DOTNET_CLI_HOME = Join-Path $work.FullName 'dotnet-home'
$env:NUGET_PACKAGES = Join-Path $work.FullName 'nuget'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$project = Join-Path $root 'src\Reminder.csproj'
$assemblyProperties = @("-p:Version=$version", "-p:AssemblyVersion=$appVersion", "-p:FileVersion=$appVersion",
    "-p:ApplicationIcon=$icon", "-p:ApplicationManifest=$manifest")

& dotnet restore $project -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true -p:NuGetAudit=false --ignore-failed-sources
if ($LASTEXITCODE -ne 0) { throw 'Falha ao restaurar o runtime do .NET 10.' }

& dotnet publish $project --no-restore -c Release -r win-x64 --self-contained true -o $payload.FullName @assemblyProperties -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar o Reminder.' }

$voice = Join-Path $payload.FullName 'Voz'
& (Join-Path $root 'installer\Prepare-Voice.ps1') -Cache (Join-Path $work.FullName 'voice-download') -Destination $voice

if ($Test) {
    $testDir = Join-Path $work.FullName 'tests-dotnet'
    $testExe = Join-Path $testDir 'Reminder.exe'
    & dotnet build $project --no-restore -c Release -o $testDir @assemblyProperties -p:ReminderTests=true
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar os testes.' }
    & $testExe $work.FullName
    if ($LASTEXITCODE -ne 0) { throw 'Os testes do Reminder falharam.' }
    & $testExe --layout $work.FullName
    if ($LASTEXITCODE -ne 0) { throw 'Os testes de layout do Reminder falharam.' }
}

$package = Join-Path $dist.FullName "Reminder-$version.msi"
& (Join-Path $root 'installer\Build-Msi.ps1') -Executable $app -VoiceDirectory $voice -Icon $icon -Output $package -WorkDirectory $work.FullName -Version $version -ProductCode $productCode

$setup = Join-Path $dist.FullName "Instalar-Reminder-$version.exe"
$setupSource = Join-Path $root 'installer\Setup.cs'
$setupManifest = Join-Path $root 'installer\Setup.manifest'
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 "/out:$setup" "/win32icon:$icon" "/win32manifest:$setupManifest" "/resource:$package,Reminder.msi" /reference:System.Windows.Forms.dll $setupSource $versionSource
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o instalador do Reminder.' }
if ($Test) {
    $assembly = [Reflection.Assembly]::LoadFile($setup)
    $resource = $assembly.GetManifestResourceStream('Reminder.msi')
    if ($null -eq $resource) { throw 'O instalador nao contem o pacote MSI.' }
    try {
        if ((Get-FileHash -InputStream $resource).Hash -ne (Get-FileHash -LiteralPath $package).Hash) {
            throw 'O pacote MSI incorporado diverge do arquivo de release.'
        }
    } finally {
        $resource.Dispose()
    }
}
Write-Output "Instalador criado em $setup"
