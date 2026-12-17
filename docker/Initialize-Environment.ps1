param([switch]$AddIdentity)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $root '.env'
$template = Get-Content -LiteralPath (Join-Path $root '.env.example')
if ($AddIdentity) {
    $existing = Get-Content -LiteralPath $target
    if ($existing -match '^\s*IDENTITY_(ADMIN_EMAIL|ADMIN_PASSWORD|SIGNING_KEY|SERVICE_KEY)\s*=') {
        throw 'Identity settings already present. Existing credentials were left untouched.'
    }
    $template = $template | Where-Object { $_ -match '^IDENTITY_(ADMIN_EMAIL|ADMIN_PASSWORD|SIGNING_KEY|SERVICE_KEY)=' }
}

function New-IdentitySigningKey {
    if ($PSVersionTable.PSEdition -eq 'Core') {
        $rsa = [System.Security.Cryptography.RSA]::Create(3072)
        try { return [Convert]::ToBase64String($rsa.ExportPkcs8PrivateKey()) }
        finally { $rsa.Dispose() }
    }

    # Windows PowerShell 5.1 exposes PKCS#8 through CNG.
    $options = New-Object System.Security.Cryptography.CngKeyCreationParameters
    $options.ExportPolicy = [System.Security.Cryptography.CngExportPolicies]::AllowPlaintextExport
    $options.Parameters.Add([System.Security.Cryptography.CngProperty]::new('Length', [BitConverter]::GetBytes(3072), 0))
    $key = [System.Security.Cryptography.CngKey]::Create([System.Security.Cryptography.CngAlgorithm]::Rsa, $null, $options)
    try { return [Convert]::ToBase64String($key.Export([System.Security.Cryptography.CngKeyBlobFormat]::Pkcs8PrivateBlob)) }
    finally { $key.Dispose() }
}

$generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $lines = foreach ($line in $template) {
        if ($line -eq 'IDENTITY_ADMIN_EMAIL=') {
            $line + 'admin@navigation.invalid'
        }
        elseif ($line -eq 'IDENTITY_SIGNING_KEY=') {
            $line + (New-IdentitySigningKey)
        }
        elseif ($line -match '(_PASSWORD|_SERVICE_KEY)=$') {
            $bytes = New-Object byte[] 32
            do {
                $generator.GetBytes($bytes)
                $value = [Convert]::ToBase64String($bytes)
            } until ($value -cmatch '[a-z]' -and $value -cmatch '[A-Z]' -and $value -match '[0-9]')
            $line + $value
        }
        elseif ($line -notmatch '^#') {
            $line
        }
    }

    $mode = [System.IO.FileMode]::CreateNew
    if ($AddIdentity) {
        $mode = [System.IO.FileMode]::Append
        $lines = @('') + $lines
    }
    $stream = [System.IO.File]::Open($target, $mode)
    try {
        $content = [System.Text.Encoding]::UTF8.GetBytes(($lines -join "`n") + "`n")
        $stream.Write($content, 0, $content.Length)
    }
    finally {
        $stream.Dispose()
    }
}
finally {
    $generator.Dispose()
}
