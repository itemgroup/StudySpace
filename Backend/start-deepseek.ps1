$ErrorActionPreference = 'Stop'

$secureKey = Read-Host 'Enter the DeepSeek API Key (input is hidden)' -AsSecureString
$keyPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureKey)

try {
    $env:LLM_API_KEY = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($keyPointer)
    $env:LLM_API_URL = 'https://api.deepseek.com/chat/completions'
    $env:LLM_MODEL = 'deepseek-flash'
    $env:PORT = '3001'

    if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
        throw 'Node.js 18 or later is required for backend proxy mode.'
    }
    Write-Host 'Starting StudySpace DeepSeek backend at http://127.0.0.1:3001'
    node (Join-Path $PSScriptRoot 'server.mjs')
}
finally {
    if ($keyPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($keyPointer)
    }
    Remove-Item Env:LLM_API_KEY -ErrorAction SilentlyContinue
}
