param([int]$loops = 30, [int]$port = 49517)

$PSDefaultParameterValues['*:Encoding'] = 'utf8'
$ErrorActionPreference = 'Stop'

function New-Conn {
    $t = New-Object System.Net.Sockets.TcpClient
    $t.Connect("127.0.0.1", $port)
    $t.NoDelay = $true
    $s = $t.GetStream()
    $w = New-Object System.IO.StreamWriter($s, (New-Object System.Text.UTF8Encoding($false)))
    $w.AutoFlush = $true
    $r = New-Object System.IO.StreamReader($s, (New-Object System.Text.UTF8Encoding($false)))
    return @{ t = $t; w = $w; r = $r }
}

$conn = New-Conn
$id = 0
$fails = @()
$times = New-Object System.Collections.Generic.List[double]
$softFail = 0

function Send($cmd, $argsJson, [switch]$MustOk) {
    $script:id++
    $line = '{"id":' + $script:id + ',"cmd":"' + $cmd + '","args":' + $argsJson + '}'
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $script:conn.w.WriteLine($line)
    $resp = $script:conn.r.ReadLine()
    $sw.Stop()
    $script:times.Add($sw.Elapsed.TotalMilliseconds)
    if ($null -eq $resp) { $script:fails += "NULL|$cmd"; return $null }
    $o = $null
    try { $o = $resp | ConvertFrom-Json } catch { $script:fails += "BADJSON|$cmd|$resp"; return $null }
    if ($MustOk -and -not $o.ok) { $script:fails += ($cmd + '|' + $o.error) }
    if (-not $o.ok) { $script:softFail++ }
    return $o
}

$gv = (Send 'gv' '{}' -MustOk).data.ptr
if (-not $gv -or $gv -le 4096) { Write-Output "GV_NOT_READY ($gv)"; exit 2 }
Write-Output "GV=$gv"

for ($i = 0; $i -lt $loops; $i++) {
    [void](Send 'ping' '{}' -MustOk)
    [void](Send 'gv' '{}' -MustOk)
    [void](Send 'snapshot' ('{"cls":"GameVariables","obj":' + $gv + '}') -MustOk)
    [void](Send 'fields' '{"cls":"GameVariables"}' -MustOk)
    [void](Send 'read' ('{"cls":"GameVariables","field":"money","obj":' + $gv + '}'))
    [void](Send 'read' ('{"cls":"GameVariables","field":"time","obj":' + $gv + '}'))
    [void](Send 'read' ('{"cls":"GameVariables","field":"_stamina","obj":' + $gv + '}'))
    [void](Send 'read' ('{"cls":"GameVariables","field":"_satiation","obj":' + $gv + '}'))
    [void](Send 'readaddr' ('{"addr":' + $gv + ',"len":64}') -MustOk)
    [void](Send 'hex' ('{"addr":' + $gv + ',"len":256}') -MustOk)
    [void](Send 'info' '{"cls":"GameVariables"}' -MustOk)
    [void](Send 'lookup' '{"cls":"Item"}')
    # 边界 / 恶意输入：只要求“不崩、不死锁”，返回错误是正确行为
    [void](Send 'read' '{"addr":0,"len":4}')
    [void](Send 'readaddr' '{"addr":4096,"len":64}')
    [void](Send 'readaddr' '{"addr":18446744073709551615,"len":8}')
    [void](Send 'hex' '{"addr":1,"len":99999999}')
    [void](Send 'collection' '{"obj":0}')
    [void](Send 'collection' '{"obj":1234567890123}')
    [void](Send 'writeaddr' '{"addr":4194304,"type":"i4","value":1}')
    [void](Send 'write' '{"cls":"GameVariables","field":"statusText","value":"x"}')
    [void](Send 'write' ('{"cls":"GameVariables","field":"_stamina","obj":' + $gv + ',"value":"notanumber"}'))
    [void](Send 'find' '{"cls":"GameVariables","field":"_stamina","max":50}')
    [void](Send 'staticsvalues' '{"cls":"GameVariables","max":20}')
    [void](Send 'unknowncmd' '{}')
}

$conn.t.Close()
$sorted = $times | Sort-Object
$n = $sorted.Count
Write-Output ("REQ={0} HARD_FAIL={1} soft_error_replies={2}" -f $n, $fails.Count, $softFail)
if ($fails.Count -gt 0) { Write-Output ($fails | Group-Object | ForEach-Object { $_.Count.ToString() + 'x ' + $_.Name }) }
Write-Output ("LAT ms  p50={0:N1} p95={1:N1} max={2:N1}" -f $sorted[[int]($n*0.5)], $sorted[[int]($n*0.95)], $sorted[$n-1])