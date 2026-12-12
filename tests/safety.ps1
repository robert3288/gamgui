param(
    [string] $AssemblyPath = (Join-Path $PSScriptRoot '..\GAM4\bin\Release\GAM4.exe')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Assert-Equal($Expected, $Actual, [string] $Label) {
    if (-not [object]::Equals($Expected, $Actual)) {
        throw "${Label}: expected [$Expected], got [$Actual]."
    }
}

function Assert-Rejected([scriptblock] $Action, [string] $Label) {
    $failure = $null
    try {
        $null = & $Action
    }
    catch {
        $failure = $_.Exception.GetBaseException().Message
    }
    if ($null -eq $failure) { throw "${Label}: expected failure." }
    return $failure
}

$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $AssemblyPath).Path)
$flags = [Reflection.BindingFlags] 'Static,Public,NonPublic'
$runner = $assembly.GetType('GAM4.GamRunner', $true).GetMethod('RunAsync', $flags)
$targeting = $assembly.GetType('GAM4.ChromeTargeting', $true).GetMethod('ParseExact', $flags)
$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('gam-gui-safety-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $fixtureRoot
$fakeGam = Join-Path $fixtureRoot 'gam.exe'

function Invoke-FakeGam([string[]] $ArgumentList, [string] $OutputPath) {
    $parameters = [object[]]::new($runner.GetParameters().Length)
    $parameters[0] = [System.Management.Automation.PSObject]::AsPSObject($ArgumentList).BaseObject
    if ($PSBoundParameters.ContainsKey('OutputPath')) { $parameters[1] = [string]::Concat($OutputPath, "") }
    $parameters[2] = [string]::Concat($fakeGam, "")
    for ($i = 3; $i -lt $parameters.Length; $i++) {
        $parameters[$i] = [Type]::Missing
    }
    $task = $runner.Invoke($null, $parameters)
    return $task.GetAwaiter().GetResult()
}

function Find-ExactDevice([string] $Csv, [string] $Kind, [string] $Value) {
    return $targeting.Invoke($null, [object[]] @([string]::Concat($Csv, ""), [string]::Concat($Kind, ""), [string]::Concat($Value, "")))
}

try {
    $source = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'FakeGam.cs') -Raw
    Add-Type -TypeDefinition $source -OutputAssembly $fakeGam -OutputType ConsoleApplication

    # Arguments arrive intact, even with spaces, quotes, punctuation, or trailing backslashes.
    $in = [string[]] @('plain', 'a b', '', 'A&B', 'literal "quote"', 'C:\folder with spaces\')
    $expected = ($in | ForEach-Object {
        'arg:' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($_))
    }) -join "`n"
    $actual = Invoke-FakeGam -ArgumentList (@('echo-arguments') + $in)
    Assert-Equal $expected (($actual -replace "`r`n", "`n").TrimEnd("`n")) 'Round-trip GAM arguments'

    $destination = Join-Path $fixtureRoot 'report.csv'
    $failure = Assert-Rejected { Invoke-FakeGam -ArgumentList 'failed-export' -OutputPath $destination } 'Nonzero GAM exit'
    if ($failure -notmatch '23' -or $failure -notmatch 'Simulated GAM failure') {
        throw "Failed process did not report both its exit code and stderr: $failure"
    }
    Assert-Equal $false (Test-Path -LiteralPath $destination) 'Failed export never publishes CSV'

    $null = Invoke-FakeGam -ArgumentList 'successful-export' -OutputPath $destination
    $expectedCsv = "id,value`nsample,17"
    $actualCsv = [IO.File]::ReadAllText($destination) -replace "`r`n", "`n"
    Assert-Equal $expectedCsv ($actualCsv.TrimEnd("`n")) 'Successful CSV has stdout only'
    $null = Assert-Rejected { Invoke-FakeGam -ArgumentList 'successful-export' -OutputPath $destination } 'Existing export is not overwritten'
    Assert-Equal $actualCsv ([IO.File]::ReadAllText($destination) -replace "`r`n", "`n") 'Previous report preserved'
    Assert-Equal 2 @(Get-ChildItem -LiteralPath $fixtureRoot -File -Force).Count 'No incomplete export files left behind'

    $columns = 'deviceId,serialNumber,annotatedAssetId,macAddress'
    $exactId = '890ece81-c5cb-4e74-8293-82da73c30728'
    $otherId = 'cd192837-703d-42d6-af55-230887a340e2'
    $exact = "$exactId,ABC123," + '"Asset, West"' + ',001122334455'
    $partial = "$otherId,ABC1234,Asset East,001122334466"
    $csv = @($columns, $partial, $exact) -join "`r`n"
    Assert-Equal $exactId (Find-ExactDevice $csv 'Serial Number' 'ABC123').DeviceId 'Partial serial does not select another device'
    Assert-Equal 'Asset, West' (Find-ExactDevice $csv 'Serial Number' 'ABC123').AssetId 'Quoted CSV asset ID parsed intact'
    Assert-Equal $exactId (Find-ExactDevice $csv 'Asset ID' 'Asset, West').DeviceId 'Exact asset ID selected'
    Assert-Equal $exactId (Find-ExactDevice $csv 'MAC Address' '00:11:22:33:44:55').DeviceId 'MAC separator normalization'
    $null = Assert-Rejected { Find-ExactDevice $csv 'Serial Number' 'ABC12' } 'No exact match'
    $ambiguous = @($columns, $exact, "$otherId,ABC123,Asset East,001122334466") -join "`r`n"
    $null = Assert-Rejected { Find-ExactDevice $ambiguous 'Serial Number' 'ABC123' } 'Multiple exact matches'
    $null = Assert-Rejected { Find-ExactDevice "serialNumber`r`nABC123" 'Serial Number' 'ABC123' } 'Missing expected lookup column'
    $invalidDeviceId = $csv.Replace($exactId, 'not a stable ID')
    $null = Assert-Rejected { Find-ExactDevice $invalidDeviceId 'Serial Number' 'ABC123' } 'Invalid returned device identifier'

    # Inspect the actual command plan used by the form without showing it or firing Load.
    $formType = $assembly.GetType('GAM4.Form1', $true)
    $form = [Activator]::CreateInstance($formType)
    try {
        $scope = $form.Controls.Find('ComboBoxCoursesScope', $true)[0]
        $action = $form.Controls.Find('ComboBoxCoursesAction', $true)[0]
        $course = $form.Controls.Find('TextBoxCoursesCourseID', $true)[0]
        $user = $form.Controls.Find('TextBoxCoursesUser', $true)[0]
        $scope.SelectedItem = 'Multiple'
        $course.Text = $destination
        $user.Text = 'sample@example.org'
        $form.Controls.Find('TabControl1', $true)[0].SelectedTab = $form.Controls.Find('TabPageCourses', $true)[0]
        $buildPlan = $formType.GetMethod('BuildPlan', [Reflection.BindingFlags] 'Instance,NonPublic')
        $preview = $formType.GetMethod('Preview', $flags)
        foreach ($case in @(
            @{ Action = 'Remove Student'; Expected = 'remove student sample@example.org' },
            @{ Action = 'Assign Owner'; Expected = 'owner sample@example.org' }
        )) {
            $action.SelectedItem = $case.Action
            $plan = $buildPlan.Invoke($form, $null)
            $steps = $plan.GetType().GetField('Steps').GetValue($plan)
            $actual = $steps[0] -join ' '
            if (-not $actual.EndsWith($case.Expected)) { throw "Incorrect $($case.Action) plan: $actual" }
            $rendered = $preview.Invoke($null, [object[]] @([System.Management.Automation.PSObject]::AsPSObject($plan).BaseObject))
            $expectedTail = ($case.Expected.Split(' ') | ForEach-Object { "'$_'" }) -join ' '
            if (-not $rendered.EndsWith($expectedTail)) { throw "Preview differs from $($case.Action) plan: $rendered" }
        }
    }
    finally {
        $form.Dispose()
    }

    Write-Host 'GAM GUI safety tests passed. No live GAM commands were used.'
}
finally {
    Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
}
