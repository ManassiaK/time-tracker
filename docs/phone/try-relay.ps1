# Asks a relay the way the exe does: the exe's own code sends, with its own User-Agent. Run it before the relay's address
# goes into anything (PLAN-COMPANION.md, step 7, item 1). It makes a throw-away feed under a fresh key, reads it back and
# deletes it. Nothing of the user's is touched or sent.
#   .\docs\phone\try-relay.ps1 https://<the relay> [path of a TimeTracker.exe, else source\dist\TimeTracker.exe]
param([Parameter(Mandatory = $true)][string]$relay, [string]$exe)
$ErrorActionPreference = "Stop"
if (-not $exe) { $exe = Join-Path $PSScriptRoot "..\..\source\dist\TimeTracker.exe" }
[void][Reflection.Assembly]::LoadFrom((Resolve-Path $exe).Path)
$c = [TimeTracker.PhoneCrypto]
$key = $c::Derive($c::Random(32)); $token = $c::B64Url($c::Random(32)); $feed = "/v1/f/" + $c::Hex($key.Id)
$blob = $c::Seal($key, "names", $c::Gzip([Text.Encoding]::UTF8.GetBytes('{"v":1}')))
$bad = 0
function Ask-Relay([string]$what, [string]$method, [string]$path, $body, [bool]$signed, [int]$want) {
    $q = New-Object TimeTracker.PhoneRequest
    $q.Method = $method; $q.Path = $path; $q.Body = $body
    if ($signed) { $q.Token = $token }
    $a = [TimeTracker.PhoneLink]::Http($relay, $q)
    $ok = $a.Status -eq $want -and $a.FromRelay
    if (-not $ok) { $script:bad++ }
    "{0}  {1}: {2}{3}" -f $(if ($ok) { "ok    " } else { "WRONG " }), $what, $a.Status, $(if ($a.Status -and -not $a.FromRelay) { ", not the relay's own answer: something in between turns the exe away" } else { "" })
    $script:last = $a
}
Ask-Relay "is it there" "GET" "/v1/" $null $false 200
Ask-Relay "a new feed" "PUT" "$feed/names" $blob $true 201
if ($last.Body) { "        it says: " + [Text.Encoding]::UTF8.GetString($last.Body) }
Ask-Relay "the same again" "PUT" "$feed/names" $blob $true 200
Ask-Relay "read it" "GET" "$feed/names" $null $false 200
if (-not $last.Body -or $c::Hex($last.Body) -ne $c::Hex($blob)) { $bad++; "WRONG   it isn't what was sent" }
Ask-Relay "delete it" "DELETE" $feed $null $true 204
Ask-Relay "it is gone" "GET" "$feed/names" $null $false 410
if ($bad) { "$bad WRONG: don't put this address into anything yet."; exit 1 }
"This relay takes the exe's requests."
