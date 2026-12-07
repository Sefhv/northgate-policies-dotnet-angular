# Manual smoke test against a running API.
# Usage:
#   powershell -ExecutionPolicy Bypass -File smoke-test.ps1                         # API directly (:5080)
#   powershell -ExecutionPolicy Bypass -File smoke-test.ps1 -Base http://localhost:4200/api   # through the Angular proxy
# Results are printed and also written to smoke-output.txt next to this script (ignored by git).
param([string]$Base = "http://localhost:5080/api")

$agent = @{ "X-Agent-Id" = "agent-001" }
$today = (Get-Date).ToString("yyyy-MM-dd")
$inAWeek = (Get-Date).AddDays(7).ToString("yyyy-MM-dd")
$log = Join-Path $PSScriptRoot "smoke-output.txt"
Remove-Item $log -ErrorAction SilentlyContinue
$ProgressPreference = "SilentlyContinue"

function Say($text) {
    $text
    # The copy on disk is best effort: an editor holding the file open must not break the run.
    try { Add-Content -Path $log -Value $text -Encoding UTF8 -ErrorAction Stop } catch { }
}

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

Say "Base: $Base"
Show "EP-09 business types" (Call GET "$Base/reference/business-types" @{} $null)
Show "EP-10 review rule" (Call GET "$Base/review-rule" @{} $null)

# Review flow: a quote that needs review, approved, then issued.
$q = Call POST "$Base/quotes" $agent "{`"businessName`":`"Taller Ruiz SL`",`"businessType`":`"Workshop`",`"insuredValue`":1200000,`"startDate`":`"$today`"}"
Show "EP-01 quote needing review (expect 201 PendingReview)" $q
$quoteId = ($q.Body | ConvertFrom-Json).id
Show "EP-04 issue while pending (expect 409 QUOTE_PENDING_REVIEW)" (Call POST "$Base/policies" $agent "{`"quoteId`":`"$quoteId`"}")
Show "EP-03 approve (expect 200 Approved)" (Call POST "$Base/quotes/$quoteId/approve" $agent '{"note":"Checked valuation report"}')

$p = Call POST "$Base/policies" $agent "{`"quoteId`":`"$quoteId`"}"
Show "EP-04 issue (expect 201)" $p
$policyNumber = ($p.Body | ConvertFrom-Json).policyNumber
Show "EP-04 issue again (expect 409 QUOTE_ALREADY_ISSUED)" (Call POST "$Base/policies" $agent "{`"quoteId`":`"$quoteId`"}")

Show "EP-05 endorse to 1,500,000 today (expect 201)" (Call POST "$Base/policies/$policyNumber/endorsements" $agent "{`"insuredValue`":1500000,`"effectiveDate`":`"$today`",`"reason`":`"New machinery`"}")
Show "EP-06 schedule cancellation in 7 days (expect 200, Active + scheduled)" (Call POST "$Base/policies/$policyNumber/cancellation" $agent "{`"effectiveDate`":`"$inAWeek`",`"reason`":`"Business closing`"}")
Show "EP-05 endorse while scheduled (expect 409 CANCELLATION_SCHEDULED)" (Call POST "$Base/policies/$policyNumber/endorsements" $agent "{`"insuredValue`":1000000,`"effectiveDate`":`"$today`",`"reason`":`"x`"}")
Show "EP-07 history" (Call GET "$Base/policies/$policyNumber" @{} $null)
Show "EP-08 search 'ruiz'" (Call GET "$Base/policies?query=ruiz&status=Active" @{} $null)
Show "EP-08 invalid paging (expect 400 VALIDATION_FAILED keyed page/pageSize)" (Call GET "$Base/policies?page=0&pageSize=abc" @{} $null)

Show "EP-01 without X-Agent-Id (expect 400 AGENT_ID_REQUIRED)" (Call POST "$Base/quotes" @{} '{}')
Show "EP-01 with two invalid fields (expect 400 VALIDATION_FAILED)" (Call POST "$Base/quotes" $agent "{`"businessName`":`"`",`"businessType`":`"Office`",`"insuredValue`":5000,`"startDate`":`"$today`"}")
