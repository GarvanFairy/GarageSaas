$ErrorActionPreference = 'Stop'
# Offline fixtures exercise the unchanged gate and exporter with the reviewed inventory.
$inventory = Get-Content (Join-Path $PSScriptRoot '../test-inventory.json') -Raw | ConvertFrom-Json
$gate = Join-Path $PSScriptRoot 'Assert-TestResults.ps1'
$exporter = Join-Path $PSScriptRoot 'Export-SafeTestResults.ps1'
$root = Join-Path (Get-Location) ('artifacts/workquote-inventory-tests/' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null
$required = @{
    'GarageSaas.UnitTests.Services.WorkItemSearchTests.SearchScopesRelationshipsAndLimitsResults' = 1
    'GarageSaas.UnitTests.Services.WorkItemSearchTests.ShortSearchDoesNotAccessDatabase' = 4
    'GarageSaas.UnitTests.Controllers.WorkItemTenantHttpTests.SearchUsesAuthenticatedGarageScope' = 3
}
foreach ($key in $required.Keys) {
    $entry = @($inventory.suites.unit | Where-Object { ($_.className + '.' + $_.methodName) -ceq $key })
    if ($entry.Count -ne 1 -or $entry[0].cases -ne $required[$key]) { throw 'Work Quote search inventory is incomplete.' }
}

function New-InventoryFixture([string]$Mutation) {
    $definitions = [Text.StringBuilder]::new()
    $results = [Text.StringBuilder]::new()
    $total = 0
    foreach ($entry in $inventory.suites.unit) {
        $key = $entry.className + '.' + $entry.methodName
        if ($Mutation -eq 'missing-method' -and $key -ceq 'GarageSaas.UnitTests.Services.WorkItemSearchTests.ShortSearchDoesNotAccessDatabase') { continue }
        $cases = [int]$entry.cases
        if ($Mutation -eq 'missing-case' -and $key -ceq 'GarageSaas.UnitTests.Controllers.WorkItemTenantHttpTests.SearchUsesAuthenticatedGarageScope') { $cases-- }
        $id = [guid]::NewGuid().ToString()
        [void]$definitions.Append("<UnitTest id='$id'><TestMethod className='$($entry.className)' name='$($entry.methodName)'/></UnitTest>")
        for ($case = 0; $case -lt $cases; $case++) {
            [void]$results.Append("<UnitTestResult testId='$id' outcome='Passed'/>")
            $total++
        }
    }
    if ($Mutation -eq 'extra-method') {
        [void]$definitions.Append("<UnitTest id='extra'><TestMethod className='Synthetic.Unreviewed' name='Extra'/></UnitTest>")
        [void]$results.Append("<UnitTestResult testId='extra' outcome='Passed'/>")
        $total++
    }
    $path = Join-Path $root "$Mutation.trx"
    # Even negative fixtures report all cases passed: the inventory must still reject them.
    "<TestRun xmlns='http://microsoft.com/schemas/VisualStudio/TeamTest/2010'><TestDefinitions>$definitions</TestDefinitions><Results>$results</Results><ResultSummary outcome='Completed'><Counters total='$total' executed='$total' passed='$total' failed='0' notExecuted='0'/></ResultSummary></TestRun>" |
        Set-Content -LiteralPath $path
    return $path
}

$complete = New-InventoryFixture 'complete'
& $gate -Path $complete -Suite unit -InventorySuite unit | Out-Null
$safe = Join-Path $root 'complete-safe.trx'
& $exporter -InputPath $complete -OutputPath $safe -Suite unit
& $gate -Path $safe -Suite unit -InventorySuite unit | Out-Null
foreach ($mutation in @('missing-method', 'missing-case', 'extra-method')) {
    $path = New-InventoryFixture $mutation
    $rejected = $false
    try { & $gate -Path $path -Suite unit -InventorySuite unit | Out-Null }
    catch { $rejected = $true }
    if (!$rejected) { throw "Inventory gate accepted $mutation despite passing counters." }
}
Write-Output 'PASS: 5 Work Quote inventory regressions; complete raw/sanitized evidence accepted, missing methods/cases and extra methods rejected.'
