param(
    [Parameter(Mandatory)] [string] $Executable,
    [Parameter(Mandatory)] [string] $VoiceDirectory,
    [Parameter(Mandatory)] [string] $Icon,
    [Parameter(Mandatory)] [string] $Output,
    [Parameter(Mandatory)] [string] $WorkDirectory,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $ProductCode
)

$ErrorActionPreference = 'Stop'
$upgradeCode = '{9C0D4175-AF0C-47FF-9E5C-10181D350E1D}'
$componentCode = '{B249EFA2-3549-4EFC-9B64-F2D949BD2876}'
$stage = New-Item -ItemType Directory -Force -Path (Join-Path $WorkDirectory 'msi')
$cabinet = Join-Path $stage.FullName 'Reminder.cab'
$stagedMsi = Join-Path $stage.FullName 'Reminder.msi'
$voiceComponent = '{D4386B8B-43DF-4022-AB11-EB38E2AB1BE4}'
$files = @(
    @{ Id = 'ReminderExe'; Name = 'Reminder.exe'; Path = $Executable; Component = 'ReminderComponent'; Version = "$version.0" }
    @{ Id = 'VoiceCli'; Name = 'WHISPE~1.EXE|whisper-cli.exe' }
    @{ Id = 'VoiceLib'; Name = 'whisper.dll' }
    @{ Id = 'GgmlLib'; Name = 'ggml.dll' }
    @{ Id = 'GgmlBase'; Name = 'GGMLBA~1.DLL|ggml-base.dll' }
    @{ Id = 'GgmlCpu'; Name = 'ggml-cpu.dll' }
    @{ Id = 'VoiceModel'; Name = 'GGMLMO~1.BIN|ggml-base-q5_1.bin' }
    @{ Id = 'CppLicense'; Name = 'CPPVOC~1.TXT|WhisperCpp-LICENSE.txt' }
    @{ Id = 'VoiceLicense'; Name = 'WHIVOC~1.TXT|Whisper-LICENSE.txt' }
)
foreach ($file in $files | Select-Object -Skip 1) {
    $file.Path = Join-Path $VoiceDirectory ($file.Name -split '\|')[-1]
    $file.Component = 'VoiceComponent'
}
$files += @{ Id = 'SQLiteLicenses'; Name = 'SQLLIC~1.TXT|SQLite-Licenses.txt';
    Path = (Join-Path $PSScriptRoot 'SQLite-Licenses.txt'); Component = 'ReminderComponent' }
if (Test-Path -LiteralPath $cabinet) { Remove-Item -LiteralPath $cabinet }
if (Test-Path -LiteralPath $stagedMsi) { Remove-Item -LiteralPath $stagedMsi }

$ddf = Join-Path $stage.FullName 'Reminder.ddf'
$cabinetDirectives = @(
    '.OPTION EXPLICIT'
    '.Set CabinetNameTemplate=Reminder.cab'
    ".Set DiskDirectoryTemplate=""$($stage.FullName)"""
    ".Set InfFileName=""$(Join-Path $stage.FullName 'cab.inf')"""
    ".Set RptFileName=""$(Join-Path $stage.FullName 'cab.rpt')"""
    '.Set Cabinet=on'
    '.Set Compress=on'
    '.Set MaxDiskSize=0'
    '.Set CompressionType=MSZIP'
)
$cabinetEntries = $files | ForEach-Object { '"' + $_.Path + '" ' + $_.Id }
[IO.File]::WriteAllLines($ddf, [string[]]($cabinetDirectives + $cabinetEntries), [Text.Encoding]::Default)
& makecab.exe /F $ddf | Out-Null
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $cabinet)) { throw 'Falha ao criar o cabinet do MSI.' }

function Invoke-Com($Object, [string]$Name, [string]$Operation, [object[]]$Arguments) {
    $target = $Object.PSObject.BaseObject
    $values = [object[]]::new($Arguments.Length)
    for ($index = 0; $index -lt $Arguments.Length; $index++) {
        $values[$index] = $Arguments[$index].PSObject.BaseObject
    }
    $target.GetType().InvokeMember($Name, [Reflection.BindingFlags]$Operation, $null, $target, $values)
}

$installer = New-Object -ComObject WindowsInstaller.Installer
$database = Invoke-Com $installer OpenDatabase InvokeMethod @($stagedMsi, 3)
$codePage = [Text.Encoding]::GetEncoding(1252)

function Import-Table([string]$Name, [string]$Columns, [string]$Types, [string]$Key, [string[]]$Rows) {
    $lines = @($Columns, $Types, "$Name|$Key") + $Rows
    $content = (($lines -join "`r`n").Replace('|', "`t").Replace('^', '|')) + "`r`n"
    $file = "$Name.idt"
    [IO.File]::WriteAllText((Join-Path $stage.FullName $file), $content, $codePage)
    Invoke-Com $database Import InvokeMethod @($stage.FullName, $file)
}

function Add-BinaryRow([string]$Query, [string]$Name, [string]$Path) {
    $view = Invoke-Com $database OpenView InvokeMethod @($Query)
    $record = Invoke-Com $installer CreateRecord InvokeMethod @(2)
    try {
        Invoke-Com $record StringData SetProperty @(1, $Name)
        Invoke-Com $record SetStream InvokeMethod @(2, $Path)
        Invoke-Com $view Execute InvokeMethod @($record)
    } finally {
        Invoke-Com $view Close InvokeMethod @()
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record)
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
    }
}

try {
    $codePageTable = 'Codepage.idt'
    [IO.File]::WriteAllLines((Join-Path $stage.FullName $codePageTable), @('', '', "1252`t_ForceCodepage"), $codePage)
    Invoke-Com $database Import InvokeMethod @($stage.FullName, $codePageTable)
    Import-Table Property 'Property|Value' 's72|l0' Property @(
        'ProductName|Reminder'
        'Manufacturer|Reminder'
        "ProductCode|$productCode"
        "UpgradeCode|$upgradeCode"
        "ProductVersion|$version"
        'ProductLanguage|1046'
        'ARPPRODUCTICON|Reminder.ico'
        'ARPNOMODIFY|1'
        'LIMITUI|1'
        'SecureCustomProperties|OLDREMINDER;NEWERREMINDER'
    )
    Import-Table Directory 'Directory|Directory_Parent|DefaultDir' 's72|S72|l255' Directory @(
        'TARGETDIR||SourceDir'
        'LocalAppDataFolder|TARGETDIR|.'
        'ProgramsRoot|LocalAppDataFolder|Programs'
        'INSTALLDIR|ProgramsRoot|Reminder'
        'VoiceDirectory|INSTALLDIR|Voz'
        'ProgramMenuFolder|TARGETDIR|.'
        'StartupFolder|TARGETDIR|.'
    )
    Import-Table Component 'Component|ComponentId|Directory_|Attributes|Condition|KeyPath' 's72|S38|s72|i2|S255|S72' Component @(
        "ReminderComponent|$componentCode|INSTALLDIR|4||InstalledReminder"
        "VoiceComponent|$voiceComponent|VoiceDirectory|4||InstalledVoice"
    )
    Import-Table Feature 'Feature|Feature_Parent|Title|Description|Display|Level|Directory_|Attributes' 's38|S38|L64|L255|I2|i2|S72|i2' Feature @(
        'ReminderFeature||Reminder|Assistente de lembretes|1|1|INSTALLDIR|0'
    )
    Import-Table FeatureComponents 'Feature_|Component_' 's38|s72' 'Feature_|Component_' @(
        'ReminderFeature|ReminderComponent'
        'ReminderFeature|VoiceComponent'
    )
    $sequence = 0
    $fileRows = foreach ($file in $files) {
        $sequence++
        $name = $file.Name.Replace('|', '^')
        $length = (Get-Item -LiteralPath $file.Path).Length
        "$($file.Id)|$($file.Component)|$name|$length|$($file.Version)||16384|$sequence"
    }
    Import-Table File 'File|Component_|FileName|FileSize|Version|Language|Attributes|Sequence' 's72|s72|l255|i4|S72|S20|I2|i2' File $fileRows
    Import-Table Media 'DiskId|LastSequence|DiskPrompt|Cabinet|VolumeLabel|Source' 'i2|i4|L64|S255|S32|S72' DiskId @(
        "1|$($files.Count)||#Reminder.cab||"
    )
    Import-Table Registry 'Registry|Root|Key|Name|Value|Component_' 's72|i2|l255|L255|L0|s72' Registry @(
        'InstalledReminder|1|Software\Reminder\Install|App|#1|ReminderComponent'
        'InstalledVoice|1|Software\Reminder\Install|Voice|#1|VoiceComponent'
    )
    Import-Table Shortcut 'Shortcut|Directory_|Name|Component_|Target|Arguments|Description|Hotkey|Icon_|IconIndex|ShowCmd|WkDir|DisplayResourceDLL|DisplayResourceId|DescriptionResourceDLL|DescriptionResourceId' 's72|s72|l128|s72|s72|S255|L255|I2|S72|I2|I2|S72|S255|I2|S255|I2' Shortcut @(
        'ReminderShortcut|ProgramMenuFolder|Reminder|ReminderComponent|[#ReminderExe]||Assistente de lembretes|||0|1|INSTALLDIR||||'
        'ReminderStartup|StartupFolder|Reminder|ReminderComponent|[#ReminderExe]|--background|Iniciar o Reminder na bandeja|||0|1|INSTALLDIR||||'
    )
    Import-Table Upgrade 'UpgradeCode|VersionMin|VersionMax|Language|Attributes|Remove|ActionProperty' 's38|S20|S20|S255|i4|S255|s72' 'UpgradeCode|VersionMin|VersionMax|Language|Attributes' @(
        "$upgradeCode||$version||1||OLDREMINDER"
        "$upgradeCode|$version|||2||NEWERREMINDER"
    )
    Import-Table LaunchCondition 'Condition|Description' 's255|l255' Condition @(
        'Installed OR NOT NEWERREMINDER|Uma versao mais recente do Reminder ja esta instalada.'
    )
    Import-Table Icon 'Name|Data' 's72|v0' Name @()
    Import-Table InstallUISequence 'Action|Condition|Sequence' 's72|S255|I2' Action @(
        'FindRelatedProducts||25'
        'LaunchConditions||100'
        'CostInitialize||800'
        'FileCost||900'
        'CostFinalize||1000'
        'ExecuteAction||1300'
    )
    Import-Table InstallExecuteSequence 'Action|Condition|Sequence' 's72|S255|I2' Action @(
        'FindRelatedProducts||25'
        'LaunchConditions||100'
        'CostInitialize||800'
        'FileCost||900'
        'CostFinalize||1000'
        'MigrateFeatureStates||1200'
        'InstallValidate||1400'
        'InstallInitialize||1500'
        'RemoveExistingProducts|OLDREMINDER|1510'
        'ProcessComponents||1600'
        'UnpublishFeatures||1800'
        'RemoveRegistryValues||2600'
        'RemoveShortcuts||3200'
        'RemoveFiles||3500'
        'RemoveFolders||3600'
        'InstallFiles||4000'
        'CreateShortcuts||4500'
        'WriteRegistryValues||5000'
        'RegisterUser||6000'
        'RegisterProduct||6100'
        'PublishFeatures||6300'
        'PublishProduct||6400'
        'InstallFinalize||6600'
    )
    Import-Table AdminExecuteSequence 'Action|Condition|Sequence' 's72|S255|I2' Action @(
        'CostInitialize||800'
        'FileCost||900'
        'CostFinalize||1000'
        'InstallValidate||1400'
        'InstallInitialize||1500'
        'InstallAdminPackage||3900'
        'InstallFiles||4000'
        'InstallFinalize||6600'
    )
    Add-BinaryRow 'INSERT INTO `_Streams` (`Name`, `Data`) VALUES (?, ?)' 'Reminder.cab' $cabinet
    Add-BinaryRow 'INSERT INTO `Icon` (`Name`, `Data`) VALUES (?, ?)' 'Reminder.ico' $Icon

    $summary = Invoke-Com $database SummaryInformation GetProperty @(20)
    try {
        $summaryValues = @{
            1 = 1252
            2 = 'Reminder'
            3 = 'Instalador do Reminder para Windows'
            4 = 'Reminder'
            7 = 'Intel;1046'
            9 = '{' + [guid]::NewGuid().ToString().ToUpperInvariant() + '}'
            14 = 200
            15 = 2
        }
        foreach ($entry in $summaryValues.GetEnumerator()) {
            Invoke-Com $summary Property SetProperty @([int]$entry.Key, $entry.Value)
        }
        Invoke-Com $summary Persist InvokeMethod @()
    } finally {
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($summary)
    }
    Invoke-Com $database Commit InvokeMethod @()
} finally {
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($database)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($installer)
}
Copy-Item -LiteralPath $stagedMsi -Destination $Output -Force
Write-Output "Instalador criado em $Output"
