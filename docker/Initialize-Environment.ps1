param([switch]$AddIdentity, [switch]$AddJourneys)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $root '.env'
$template = Get-Content -LiteralPath (Join-Path $root '.env.example')
if ($AddIdentity -and $AddJourneys) {
    throw 'Choose one upgrade mode at a time.'
}

function Get-IdentityPublicKey([string]$encoded) {
    $bytes = [Convert]::FromBase64String($encoded)
    if ($PSVersionTable.PSEdition -eq 'Core') {
        $rsa = [System.Security.Cryptography.RSA]::Create()
        $read = 0
        $rsa.ImportPkcs8PrivateKey($bytes, [ref]$read)
    }
    else {
        $key = [System.Security.Cryptography.CngKey]::Import($bytes, [System.Security.Cryptography.CngKeyBlobFormat]::Pkcs8PrivateBlob)
        $rsa = [System.Security.Cryptography.RSACng]::new($key)
        $key.Dispose()
    }
    try {
        $public = $rsa.ExportParameters($false)
        $modulus = [Convert]::ToBase64String($public.Modulus).TrimEnd('=').Replace('+','-').Replace('/','_')
        $exponent = [Convert]::ToBase64String($public.Exponent).TrimEnd('=').Replace('+','-').Replace('/','_')
        return (ConvertTo-Json -Compress -InputObject @{ kty = 'RSA'; n = $modulus; e = $exponent })
    }
    finally { $rsa.Dispose() }
}

if ($AddJourneys) {
    $existing = Get-Content -LiteralPath $target
    if ($existing -match '^\s*IDENTITY_PUBLIC_KEY\s*=') {
        throw 'Identity public key already configured. Existing settings were left untouched.'
    }
    $signingKey = (($existing -match '^IDENTITY_SIGNING_KEY=') -split '=', 2)[1]
    $template = @('IDENTITY_PUBLIC_KEY=')
}
if ($AddIdentity) {
    $existing = Get-Content -LiteralPath $target
    if ($existing -match '^\s*IDENTITY_(ADMIN_EMAIL|ADMIN_PASSWORD|SIGNING_KEY|SERVICE_KEY)\s*=') {
        throw 'Identity settings already present. Existing credentials were left untouched.'
    }
    $template = $template | Where-Object { $_ -match '^IDENTITY_(ADMIN_EMAIL|ADMIN_PASSWORD|SIGNING_KEY|SERVICE_KEY|PUBLIC_KEY)=' }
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
    # Pass a true null string to CNG. Windows PowerShell coerces $null to an empty key name.
    $noName = [System.Management.Automation.Language.NullString]::Value
    $key = [System.Security.Cryptography.CngKey]::Create([System.Security.Cryptography.CngAlgorithm]::Rsa, $noName, $options)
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
            $signingKey = New-IdentitySigningKey
            $line + $signingKey
        }
        elseif ($line -eq 'IDENTITY_PUBLIC_KEY=') {
            $line + "'" + (Get-IdentityPublicKey $signingKey) + "'"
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
    if ($AddIdentity -or $AddJourneys) {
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
