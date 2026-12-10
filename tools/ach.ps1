param([int]$port = 49517, [string]$mode = 'list')
$ErrorActionPreference = 'Stop'
$c = New-Object System.Net.Sockets.TcpClient('127.0.0.1', $port)
$s = $c.GetStream()
$enc = New-Object System.Text.UTF8Encoding($false)
$w = New-Object System.IO.StreamWriter($s, $enc)
$w.AutoFlush = $true
$r = New-Object System.IO.StreamReader($s, $enc)
$script:n = 0

function Cmd($cmd, $argsJson) {
    $script:n++
    $w.WriteLine('{"id":' + $script:n + ',"cmd":"' + $cmd + '","args":' + $argsJson + '}')
    $line = $r.ReadLine()
    if (-not $line) { throw 'no response' }
    return ($line | ConvertFrom-Json)
}
function R4($addr) { $x = Cmd 'readaddr' ('{"addr":' + [int64]$addr + ',"type":"i4"}'); if (-not $x.ok) { return 0 }; return [int64]$x.data }
function R8($addr) { $x = Cmd 'readaddr' ('{"addr":' + [int64]$addr + ',"type":"i8"}'); if (-not $x.ok) { return 0 }; return [int64]$x.data }
function RStr($p) {
    if ($p -lt 4096) { return '<null>' }
    $len = R4 ($p + 16)
    if ($len -le 0) { return '' }
    if ($len -gt 300) { return ('<bad:' + $len + '>') }
    $sb = New-Object System.Text.StringBuilder
    $k = 0
    while ($k * 2 -lt $len) {
        $v = R4 ($p + 20 + 4 * $k)
        $lo = [int]($v -band 0xFFFF)
        [void]$sb.Append([char]$lo)
        if ($k * 2 + 1 -lt $len) { [void]$sb.Append([char]([int](($v -shr 16) -band 0xFFFF))) }
        $k++
    }
    return $sb.ToString()
}

$sv = (Cmd 'staticsvalues' '{"cls":"AchievementSingleton"}').data
$arr = [int64]$sv.'AllAchievements  [Achievement[]]'
$inst = [int64]$sv.'_instance  [AchievementSingleton]'
Write-Output ("arr=" + $arr + " instance=" + $inst)
$n2 = R4 ($arr + 24)
Write-Output ("count=" + $n2)
for ($i = 0; $i -lt $n2; $i++) {
    $e = R8 ($arr + 32 + 8 * $i)
    $id = RStr (R8 ($e + 16))
    $type = R4 ($e + 24)
    $en = RStr (R8 ($e + 32))
    Write-Output ("$i`t$id`t$en`ttype=$type")
}
$c.Close()