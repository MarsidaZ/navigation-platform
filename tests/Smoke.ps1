param([int]$Port = 8080)

$ErrorActionPreference = 'Stop'
$base = "http://127.0.0.1:$Port"
$trace = [Guid]::NewGuid().ToString('N')

function New-SmokeUser {
    $inputJson = ConvertTo-Json @{
        email = "$([Guid]::NewGuid().ToString('N'))@tests.invalid"
        password = [Guid]::NewGuid().ToString('N') + 'Aa1!'
    }
    $request = @{ Method = 'Post'; ContentType = 'application/json'; Body = $inputJson; TimeoutSec = 15 }
    $account = Invoke-RestMethod @request -Uri "$base/api/auth/register"
    $login = Invoke-RestMethod @request -Uri "$base/api/auth/login"
    if (-not $account.userId -or -not $login.accessToken) { throw 'Authentication failed.' }
    return @{
        id = $account.userId
        headers = @{ Authorization = "Bearer $($login.accessToken)"; 'X-Correlation-ID' = $trace }
    }
}

function Assert-SmokeStatus([string]$Uri, [int]$Expected, [hashtable]$Headers = @{}) {
    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri $Uri -Headers $Headers -TimeoutSec 10
        $status = [int]$response.StatusCode
    }
    catch {
        $status = [int]$_.Exception.Response.StatusCode
    }
    if ($status -ne $Expected) { throw "Expected HTTP $Expected and received $status." }
}

foreach ($probe in @('healthz', 'readyz')) {
    Assert-SmokeStatus "$base/$probe" 200
}
foreach ($service in @('identity', 'journeys')) {
    Assert-SmokeStatus "$base/swagger/$service/index.html" 200
    $document = Invoke-RestMethod -Uri "$base/swagger/$service/v1/swagger.json" -TimeoutSec 10
    if (-not $document.openapi -or $document.paths.PSObject.Properties.Name -match '^/internal') {
        throw 'Invalid public API specification.'
    }
}
Assert-SmokeStatus "$base/internal/sessions/validate" 404
$owner = New-SmokeUser
$recipient = New-SmokeUser
$body = ConvertTo-Json @{
    startLocation = 'Tirana'
    arrivalLocation = 'Durres'
    startTime = '2025-01-02T09:00:00Z'
    arrivalTime = '2025-01-02T10:00:00Z'
    transportationType = 'Train'
    distanceKm = 20.01
}
$write = @{ Method = 'Post'; Headers = $owner.headers; TimeoutSec = 15 }
$journey = Invoke-RestMethod @write -Uri "$base/api/journeys" -Body $body -ContentType 'application/json'
if (-not $journey.id -or $journey.userId -ne $owner.id) { throw 'Journey owner mismatch.' }
$path = "$base/api/journeys/$($journey.id)"
$deadline = [DateTime]::UtcNow.AddSeconds(45)
do {
    $read = Invoke-WebRequest -UseBasicParsing -Uri $path -Headers $owner.headers -TimeoutSec 10
    if ($read.Headers['X-Correlation-ID'] -notcontains $trace) { throw 'Missing request correlation.' }
    $current = ConvertFrom-Json $read.Content
    if ($current.isDailyGoalAchieved) { break }
    Start-Sleep -Milliseconds 400
} while ([DateTime]::UtcNow -lt $deadline)
if (-not $current.isDailyGoalAchieved) { throw 'No badge was received before the deadline.' }

Assert-SmokeStatus $path 404 $recipient.headers
$ids = ConvertTo-Json -InputObject @($recipient.id)
Invoke-RestMethod @write -Uri "$path/share" -ContentType 'application/json' -Body $ids | Out-Null
Assert-SmokeStatus $path 200 $recipient.headers
$public = Invoke-RestMethod @write -Uri "$path/public-link"
if (-not $public.url.StartsWith("$base/api/public/journeys/")) { throw 'Unexpected public link base.' }
Assert-SmokeStatus $public.url 200
Invoke-RestMethod -Uri "$path/public-link" -Headers $owner.headers -Method Delete -TimeoutSec 15 | Out-Null
Assert-SmokeStatus $public.url 410
Invoke-RestMethod -Uri $path -Headers $owner.headers -Method Delete -TimeoutSec 15 | Out-Null
Assert-SmokeStatus $path 404 $recipient.headers
Invoke-RestMethod @write -Uri "$base/api/auth/logout" | Out-Null
Assert-SmokeStatus "$base/api/journeys" 401 $owner.headers
Write-Output 'Gateway, Swagger, sessions, sharing, revocation, deletion and asynchronous rewards passed.'
