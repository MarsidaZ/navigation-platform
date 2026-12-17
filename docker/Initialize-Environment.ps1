$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $root '.env'
$template = Get-Content -LiteralPath (Join-Path $root '.env.example')
$generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $lines = foreach ($line in $template) {
        if ($line -match '_PASSWORD=$') {
            $bytes = New-Object byte[] 32
            $generator.GetBytes($bytes)
            $line + [Convert]::ToBase64String($bytes)
        }
        elseif ($line -notmatch '^#') {
            $line
        }
    }

    $stream = [System.IO.File]::Open($target, [System.IO.FileMode]::CreateNew)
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
