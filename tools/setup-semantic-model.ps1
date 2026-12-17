$ErrorActionPreference = 'Stop'

$revision = '00fc3aeb3dbb95842de2ac1961d33c6319acf57b'
$modelUrl = "https://huggingface.co/Xenova/multilingual-e5-large/resolve/$revision/onnx/model_quantized.onnx"
$tokenizerUrl = "https://huggingface.co/Xenova/multilingual-e5-large/resolve/$revision/sentencepiece.bpe.model"
$modelHash = '0a8d65db9a36f810ba5da15249f13145fcdc7890e6656f1fd38cd8b7c4db1fca'
$tokenizerHash = 'cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865'
$modelsPath = Join-Path (Split-Path $PSScriptRoot -Parent) 'models'
$null = New-Item -ItemType Directory -Force -Path $modelsPath

function Get-VerifiedModelFile([string]$Url, [string]$FileName, [string]$ExpectedHash) {
    $destination = Join-Path $modelsPath $FileName
    if (Test-Path -LiteralPath $destination) {
        $existingHash = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($existingHash -eq $ExpectedHash) {
            Write-Host "$FileName is already installed and verified."
            return
        }
        throw "Existing file '$destination' has an unexpected SHA-256 hash. Move it aside before replacing it."
    }

    $temporaryPath = "$destination.download"
    try {
        Write-Host "Downloading $FileName..."
        Invoke-WebRequest -Uri $Url -OutFile $temporaryPath
        $downloadHash = (Get-FileHash -LiteralPath $temporaryPath -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($downloadHash -ne $ExpectedHash) {
            throw "SHA-256 verification failed for $FileName."
        }
        Move-Item -LiteralPath $temporaryPath -Destination $destination
        Write-Host "$FileName downloaded and verified."
    }
    finally {
        if (Test-Path -LiteralPath $temporaryPath) {
            Remove-Item -LiteralPath $temporaryPath
        }
    }
}

Get-VerifiedModelFile $modelUrl 'multilingual-e5-large-quantized.onnx' $modelHash
Get-VerifiedModelFile $tokenizerUrl 'sentencepiece.bpe.model' $tokenizerHash
Write-Host 'Semantic search model files are ready. Restart the API, then rebuild the product embedding index from /admin.'
