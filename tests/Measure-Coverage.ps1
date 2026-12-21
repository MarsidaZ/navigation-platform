$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    # Use a new input directory so a previous run can never raise the measured coverage.
    $results = "artifacts/test-runs/$([Guid]::NewGuid().ToString('N'))"
    $report = 'artifacts/coverage'
    dotnet test NavigationPlatform.slnx -c Release --no-build --settings tests/coverage.runsettings --collect 'XPlat Code Coverage' --logger trx --results-directory $results
    if ($LASTEXITCODE -ne 0) { throw 'Test execution failed.' }

    # TRX also copies some attachments into nested deployment folders.
    $files = @(Get-ChildItem -Path "$results/*/coverage.cobertura.xml" -File)
    $runs = @(Get-ChildItem -LiteralPath $results -Filter *.trx -Recurse)
    $expected = @(Get-ChildItem -LiteralPath tests -Filter *.csproj -Recurse).Count
    if ($files.Count -ne $expected -or $runs.Count -ne $expected) {
        throw "Expected $expected test reports and coverage inputs. Found $($runs.Count) and $($files.Count)."
    }

    $inputs = $files.FullName -join ';'
    dotnet reportgenerator "-reports:$inputs" "-targetdir:$report" '-reporttypes:Html;Cobertura;TextSummary;Badges'
    if ($LASTEXITCODE -ne 0) { throw 'Coverage report generation failed.' }

    [xml]$data = Get-Content -Raw -LiteralPath "$report/Cobertura.xml"
    $covered = [long]$data.coverage.'lines-covered'
    $valid = [long]$data.coverage.'lines-valid'
    if ($valid -le 0) { throw 'No executable lines were measured.' }

    $assemblies = @($data.coverage.packages.package | ForEach-Object { $_.name })
    foreach ($project in Get-ChildItem -LiteralPath src -Filter *.csproj -Recurse) {
        if ($project.BaseName -notin $assemblies) { throw "Missing coverage for $($project.BaseName)." }
    }

    $percent = (100.0 * $covered / $valid).ToString('F2', [Globalization.CultureInfo]::InvariantCulture)
    $rows = foreach ($run in $runs) {
        [xml]$trx = Get-Content -Raw -LiteralPath $run.FullName
        $counts = $trx.TestRun.ResultSummary.Counters
        $assembly = [IO.Path]::GetFileNameWithoutExtension($trx.TestRun.TestDefinitions.UnitTest[0].TestMethod.codeBase)
        "| $assembly | $($counts.passed) | $($counts.failed) | $($counts.notExecuted) |"
    }
    $summary = @(
        '# Backend test report'
        ''
        "**Line coverage $percent%** ($covered of $valid executable lines)."
        ''
        '| Test assembly | Passed | Failed | Skipped |'
        '| --- | ---: | ---: | ---: |'
        ($rows | Sort-Object)
        ''
        'The Release run includes all production assemblies. Coverlet excludes test assemblies and generated EF Core migration files. ReportGenerator merges the four test runs before evaluating the strict 70% threshold.'
        ''
        'Run tests/Measure-Coverage.ps1 after building Release to regenerate the detailed HTML report under artifacts/coverage.'
    )
    $summary
    [IO.File]::WriteAllLines((Join-Path (Get-Location) "$report/results.md"), [string[]]$summary)
    if ($covered * 100 -le $valid * 70) { throw "Backend line coverage must exceed 70%. Measured $percent%." }
}
finally {
    Pop-Location
}
