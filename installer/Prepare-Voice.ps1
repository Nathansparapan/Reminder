param(
    [Parameter(Mandatory)] [string] $Cache,
    [Parameter(Mandatory)] [string] $Destination
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Cache,$Destination | Out-Null

function Get-VerifiedFile([string]$Name, [string]$Uri, [string]$Hash) {
    $path = Join-Path $Cache $Name
    if ((Test-Path -LiteralPath $path) -and (Get-FileHash -LiteralPath $path).Hash -eq $Hash) { return $path }
    $temporary = "$path.download"
    & curl.exe -fLsS --retry 2 --max-time 480 -o $temporary $Uri
    if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $temporary).Hash -ne $Hash) {
        throw "Falha no download ou na verificacao de $Name."
    }
    Move-Item -LiteralPath $temporary -Destination $path -Force
    return $path
}

$release = 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.4'
$models = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/0b364b566045a405be7225ee1e415a073e04da77'
$zip = Get-VerifiedFile 'whisper-bin-x64.zip' "$release/whisper-bin-x64.zip" '74F973345CB52EF5BA3EC9E7E7AF8E48CC8C71722D1528603B80588A11F82E3E'
$model = Get-VerifiedFile 'ggml-base-q5_1.bin' "$models/ggml-base-q5_1.bin" '422F1AE452ADE6F30A004D7E5C6A43195E4433BC370BF23FAC9CC591F01A8898'
$cppLicense = Get-VerifiedFile 'WhisperCpp-LICENSE.txt' 'https://raw.githubusercontent.com/ggml-org/whisper.cpp/v1.8.4/LICENSE' '94F29BBED6A22C35B992C5C6EBF0E7C92F13B836B90F36F461C9CF2F0F1D010D'
$modelLicense = Get-VerifiedFile 'Whisper-LICENSE.txt' 'https://raw.githubusercontent.com/openai/whisper/v20250625/LICENSE' 'B5D65A59060E68C4FF940E1EDDFA6F94B2D68FDF58ED7F4DD57721C997E35E9D'

$package = Join-Path $Cache 'package'
Expand-Archive -LiteralPath $zip -DestinationPath $package -Force
foreach ($name in 'whisper-cli.exe','whisper.dll','ggml.dll','ggml-base.dll','ggml-cpu.dll') {
    Copy-Item -LiteralPath (Join-Path $package "Release\$name") -Destination $Destination -Force
}
Copy-Item -LiteralPath $model,$cppLicense,$modelLicense -Destination $Destination -Force
