# Manual smoke test against a running API (dotnet run in src/backend/Northgate.Policies.Api).
# Usage: powershell -ExecutionPolicy Bypass -File smoke-test.ps1
# Results are printed and also written to smoke-output.txt next to this script (ignored by git).
$base = "http://localhost:5080/api"
$agent = @{ "X-Agent-Id" = "agent-001" }
$today = (Get-Date).ToString("yyyy-MM-dd")
$log = Join-Path $PSScriptRoot "smoke-output.txt"
Remove-Item $log -ErrorAction SilentlyContinue
$ProgressPreference = "SilentlyContinue"

function Say($text) { $text; Add-Content -Path $log -Value $text -Encoding UTF8 }

function Call($method, $url, $headers, $body) {
    try {
        $r = Invoke-WebRequest -UseBasicParsing -Method $method -Uri $url -Headers $headers -ContentType "application/json" -Body $body
        return [pscustomobject]@{ Status = [int]$r.StatusCode; Location = $r.Headers["Location"]; Body = $r.Content }
    } catch {
        $response = $_.Exception.Response
        if (-not $response) { return [pscustomobject]@{ Status = 0; Location = $null; Body = $_.Exception.Message } }
        $reader = New-Object System.IO.StreamReader($response.GetResponseStream())
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Location = $null; Body = $reader.ReadToEnd() }
    }
}

function Show($title, $response) {
    Say "--- $title"
    Say "$($response.Status) $($response.Location)"
    Say $response.Body
}

Show "EP-09 business types" (Call GET "$base/reference/business-types" @{} $null)
Show "EP-10 review rule" (Call GET "$base/review-rule" @{} $null)

$q = Call POST "$base/quotes" $agent "{`"businessName`":`"Taller Ruiz SL`",`"businessType`":`"Workshop`",`"insuredValue`":1200000,`"startDate`":`"$today`"}"
Show "EP-01 quote that needs review (Workshop 1,200,000; expect 201 PendingReview)" $q

if ($q.Status -eq 201) {
    $id = ($q.Body | ConvertFrom-Json).id
    Show "EP-03 approve (expect 200 Approved)" (Call POST "$base/quotes/$id/approve" $agent '{"note":"Checked valuation report"}')
    Show "EP-03 approve again (expect 409 QUOTE_NOT_PENDING_REVIEW)" (Call POST "$base/quotes/$id/approve" $agent $null)
    Show "EP-02 read back" (Call GET "$base/quotes/$id" @{} $null)
}

Show "EP-01 without X-Agent-Id (expect 400 AGENT_ID_REQUIRED)" (Call POST "$base/quotes" @{} '{}')
Show "EP-01 with two invalid fields (expect 400 VALIDATION_FAILED)" (Call POST "$base/quotes" $agent "{`"businessName`":`"`",`"businessType`":`"Office`",`"insuredValue`":5000,`"startDate`":`"$today`"}")
